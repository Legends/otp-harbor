using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NSec.Cryptography;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TOTP.Core.Common;
using TOTP.Core.Models;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Services.Interfaces;
using TOTP.DAL.Services;
using TOTP.DAL.Storage;
using TOTP.Infrastructure.Security;
using TOTP.Tests.Common;

namespace TOTP.Tests.Integration;

[Collection(NonParallelCollectionDefinition.NonParallel)]
public sealed class AccountDalIntegrationTests
{
    [Fact]
    public async Task SyncWitness_RecoversInterruptedWritesButRejectsRestoredGenerations()
    {
        using var temp = new TempDir();
        using var security = new SecurityContext();
        security.SetDek(new byte[32]);
        var path = Path.Combine(temp.Path, "master.vault");
        var vault = new VaultService(security);
        var identity = new Mock<ISyncIdentity>();
        SyncWitness? saved = null;
        identity.Setup(x => x.ReadWitnessAsync(It.IsAny<Guid>())).ReturnsAsync(() => saved);
        identity.Setup(x => x.WriteWitnessAsync(It.IsAny<Guid>(), It.IsAny<SyncWitness>()))
            .Callback<Guid, SyncWitness>((_, witness) => saved = witness).Returns(Task.CompletedTask);
        using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance, vault, path, NoOpPlatformFileSecurity.Instance,
            identity: identity.Object);
        var token = TestContext.Current.CancellationToken;
        var account = new Account(Guid.NewGuid(), "Example", "AAAA");
        Assert.True((await sut.AddNewAsync(account)).IsSuccess);
        var original = (await sut.ReadSnapshotAsync()).Value;
        var history = VaultSyncHistory.Enroll(Guid.NewGuid(), new string('A', 64), true, original.Accounts);
        Assert.True((await sut.CommitSyncAsync(original, original.Accounts, history, token)).Value);
        var older = await File.ReadAllBytesAsync(path, token);
        var previous = saved!.Current;
        saved = new(previous, Guid.NewGuid());
        Assert.False((await sut.ReadSnapshotAsync()).Value.RequiresReview);
        Assert.Equal(new SyncWitness(previous, null), saved);

        Assert.True((await sut.DeleteAsync(account)).IsSuccess);
        var current = saved!.Current;
        Assert.NotEqual(previous, current);
        saved = new(previous, current);
        Assert.False((await sut.ReadSnapshotAsync()).Value.RequiresReview);
        Assert.Equal(new SyncWitness(current, null), saved);

        await File.WriteAllBytesAsync(path, older, token);
        var restored = (await sut.ReadSnapshotAsync()).Value;
        Assert.True(restored.RequiresReview);
        Assert.Single(restored.Accounts);
        Assert.True((await sut.CommitSyncAsync(restored, restored.Accounts, restored.History!, token)).IsFailed);
        Assert.True((await sut.UpdateAsync(account.WithFavorite(true))).IsSuccess);
        var edited = (await sut.ReadSnapshotAsync()).Value;
        Assert.True(edited.RequiresReview);
        Assert.Equal(current, saved!.Current);
        Assert.True((await sut.CommitSyncAsync(edited, edited.Accounts, edited.History! with { Revoked = true }, token)).Value);
        Assert.False((await sut.ReadSnapshotAsync()).Value.RequiresReview);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SyncHistory_TracksEveryLocalMutationAndRejectsStalePreview(bool desktop)
    {
        using var temp = new TempDir();
        using var security = new SecurityContext();
        security.SetDek(new byte[32]);
        var path = Path.Combine(temp.Path, "master.vault");
        var vault = new VaultService(security);
        using var sut = CreateSut(path, vault);
        var original = new Account(Guid.NewGuid(), "Original", "AAAA");
        Assert.True((await sut.AddNewAsync(original)).IsSuccess);
        var before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var initial = (await sut.ReadSnapshotAsync()).Value;
        var history = VaultSyncHistory.Enroll(Guid.NewGuid(), new string('A', 64), desktop, initial.Accounts);
        Assert.True((await sut.CommitSyncAsync(initial, initial.Accounts, history, TestContext.Current.CancellationToken)).Value);
        Assert.Equal(before, await File.ReadAllBytesAsync(path + ".bak1", TestContext.Current.CancellationToken));
        var stored = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        Assert.StartsWith("TVL3", Encoding.ASCII.GetString(stored, 0, 4));
        Assert.DoesNotContain(history.PeerPin, Encoding.UTF8.GetString(stored));
        stored[3] = (byte)'2';
        Assert.Throws<CryptographicException>(() => vault.ReadVault(stored));

        var reviewed = (await sut.ReadSnapshotAsync()).Value;
        var second = new Account(Guid.NewGuid(), "Second", "AAAA");
        Assert.True((await sut.AddNewAsync(second)).IsSuccess);
        Assert.False((await sut.CommitSyncAsync(reviewed, reviewed.Accounts, history, TestContext.Current.CancellationToken)).Value);
        Assert.True((await sut.UpdateAsync(new Account(original.ID, "Edited", "AAAA"))).IsSuccess);
        Assert.True((await sut.SaveFavoritesAsync([original.ID])).IsSuccess);
        var group = new AccountGroup(Guid.NewGuid(), "Group", "#4C956C");
        Assert.True((await sut.SaveGroupAsync(group, [original.ID])).IsSuccess);
        Assert.True((await sut.DeleteGroupAsync(group.Id)).IsSuccess);
        Assert.True((await sut.DeleteAsync(second)).IsSuccess);
        Assert.True((await sut.ReEncryptStorageAsync()).IsSuccess);
        using var reopened = CreateSut(path, vault);
        var updated = (await reopened.ReadSnapshotAsync()).Value;
        var records = updated.History!.Records.ToDictionary(record => record.Id);
        Assert.Equal(desktop ? new SyncRevision(5, 0) : new SyncRevision(0, 5), records[original.ID].Revision);
        Assert.Equal(desktop ? new SyncRevision(2, 0) : new SyncRevision(0, 2), records[second.ID].Revision);
        Assert.True(records[second.ID].Deleted);
        Assert.Equal("Edited", Assert.Single(updated.Accounts).Issuer);
        Assert.True((await reopened.CommitImportAsync([original, second])).IsFailed);
        Assert.Equal(updated.Revision, (await reopened.ReadSnapshotAsync()).Value.Revision);
        Assert.True((await reopened.CommitImportAsync([original])).IsSuccess);
        var restored = (await reopened.ReadSnapshotAsync()).Value;
        Assert.Equal(records[original.ID].Revision.Advance(desktop), restored.History!.Records.Single(r => r.Id == original.ID).Revision);
        Assert.True((await reopened.CommitSyncAsync(restored, restored.Accounts, restored.History with { Revoked = true }, TestContext.Current.CancellationToken)).Value);
        var revoked = (await reopened.ReadSnapshotAsync()).Value;
        Assert.True((await reopened.CommitSyncAsync(revoked, revoked.Accounts, restored.History, TestContext.Current.CancellationToken)).IsFailed);
        Assert.True((await reopened.CommitImportAsync([original.WithFavorite(true)])).IsSuccess);
        Assert.True((await reopened.ReadSnapshotAsync()).Value.History!.Revoked);
    }

    [Fact]
    public async Task SyncCommit_CancelledAfterStagingPreservesOriginalVault()
    {
        using var temp = new TempDir();
        using var security = new SecurityContext();
        security.SetDek(new byte[32]);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var path = Path.Combine(temp.Path, "vault");
        var cancelStaging = false;
        using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance, new VaultService(security), path,
            new DelegatingPlatformFileSecurity
            {
                RestrictFile = file =>
                {
                    if (cancelStaging && file.EndsWith(".tmp", StringComparison.Ordinal)) cancellation.Cancel();
                }
            });
        var account = new Account(Guid.NewGuid(), "Original", "AAAA");
        Assert.True((await sut.AddNewAsync(account)).IsSuccess);
        var initial = (await sut.ReadSnapshotAsync()).Value;
        var history = VaultSyncHistory.Enroll(Guid.NewGuid(), new string('A', 64), true, initial.Accounts);
        Assert.True((await sut.CommitSyncAsync(initial, initial.Accounts, history, cancellation.Token)).Value);
        var reviewed = (await sut.ReadSnapshotAsync()).Value;
        var merged = history with { Records = [new SyncRecord(account.ID, new SyncRevision(1, 1), true)] };
        cancelStaging = true;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            sut.CommitSyncAsync(reviewed, [], merged, cancellation.Token));
        var stored = (await sut.ReadSnapshotAsync()).Value;
        Assert.Equal(reviewed.Revision, stored.Revision);
        Assert.Equal(history.Records, stored.History!.Records);
        Assert.Single(stored.Accounts);
        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SyncCommit_InterruptedWritePreservesAccountAndHistory(bool failStaging)
    {
        using var temp = new TempDir();
        using var security = new SecurityContext();
        security.SetDek(new byte[32]);
        var path = Path.Combine(temp.Path, "master.vault");
        var interrupt = false;
        var staged = false;
        using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance, new VaultService(security), path,
            new DelegatingPlatformFileSecurity
            {
                RestrictFile = file =>
                {
                    if (interrupt && file.EndsWith(".tmp", StringComparison.Ordinal)) staged = true;
                    if (interrupt && staged && (failStaging || file == path))
                        throw new IOException("Synthetic interruption.");
                }
            });
        var original = new Account(Guid.NewGuid(), "Original", "AAAA");
        Assert.True((await sut.AddNewAsync(original)).IsSuccess);
        var initial = (await sut.ReadSnapshotAsync()).Value;
        var history = VaultSyncHistory.Enroll(Guid.NewGuid(), new string('A', 64), true, initial.Accounts);
        Assert.True((await sut.CommitSyncAsync(initial, initial.Accounts, history, TestContext.Current.CancellationToken)).Value);
        var reviewed = (await sut.ReadSnapshotAsync()).Value;
        var merged = history with { Records = [new SyncRecord(original.ID, new SyncRevision(1, 1), true)] };
        interrupt = true;
        Assert.True((await sut.CommitSyncAsync(reviewed, [], merged, TestContext.Current.CancellationToken)).IsFailed);
        interrupt = false;
        var current = (await sut.ReadSnapshotAsync()).Value;
        Assert.Equal(reviewed.Revision, current.Revision);
        Assert.Equal(history.Records, current.History!.Records);
        Assert.Equal("Original", Assert.Single(current.Accounts).Issuer);
        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp"));
        Assert.True((await sut.CommitSyncAsync(reviewed, [], merged, TestContext.Current.CancellationToken)).Value);
        Assert.Empty((await sut.GetAllAsync()).Value);
        Assert.True(Assert.Single((await sut.ReadSnapshotAsync()).Value.History!.Records).Deleted);
    }

    [Fact]
    public async Task ReplaceIfUnchangedAsync_OnlyOneCompetingReplacementCommits()
    {
        using var temp = new TempDir();
        using var security = new SecurityContext();
        security.SetDek(new byte[32]);
        using var sut = CreateSut(Path.Combine(temp.Path, "master.vault"), new VaultService(security));
        var empty = (await sut.ReadSnapshotAsync()).Value;
        Assert.Null(empty.Revision);
        Assert.Empty(empty.Accounts);

        var accountId = Guid.NewGuid();
        var original = new Account(accountId, "Original", "AAAA");
        Assert.True((await sut.ReplaceIfUnchangedAsync(empty, [original])).Value);
        Assert.False((await sut.ReplaceIfUnchangedAsync(empty, [])).Value);

        var reviewed = (await sut.ReadSnapshotAsync()).Value;
        Assert.NotNull(reviewed.Revision);
        Assert.Equal("Original", Assert.Single(reviewed.Accounts).Issuer);
        var first = new Account(accountId, "First edit", "AAAA");
        var second = new Account(accountId, "Second edit", "AAAA");

        var outcomes = await Task.WhenAll(
            sut.ReplaceIfUnchangedAsync(reviewed, [first]),
            sut.ReplaceIfUnchangedAsync(reviewed, [second]));

        Assert.All(outcomes, outcome => Assert.True(outcome.IsSuccess));
        Assert.Single(outcomes, outcome => outcome.Value);
        var stored = (await sut.ReadSnapshotAsync()).Value;
        Assert.NotEqual(reviewed.Revision, stored.Revision);
        Assert.Equal(outcomes[0].Value ? first.Issuer : second.Issuer, Assert.Single(stored.Accounts).Issuer);
    }

    [Fact]
    public async Task ReplaceIfUnchangedAsync_NewerLocalMutationSurvivesOlderPreview()
    {
        using var temp = new TempDir();
        using var security = new SecurityContext();
        security.SetDek(new byte[32]);
        using var sut = CreateSut(Path.Combine(temp.Path, "master.vault"), new VaultService(security));
        var original = new Account(Guid.NewGuid(), "Original", "AAAA");
        Assert.True((await sut.AddNewAsync(original)).IsSuccess);
        var reviewed = (await sut.ReadSnapshotAsync()).Value;

        Assert.True((await sut.SaveFavoritesAsync([original.ID])).IsSuccess);
        var replacement = await sut.ReplaceIfUnchangedAsync(reviewed, []);

        Assert.True(replacement.IsSuccess);
        Assert.False(replacement.Value);
        Assert.True(Assert.Single((await sut.GetAllAsync()).Value).IsFavorite);
    }

    [Fact]
    public async Task ReplaceIfUnchangedAsync_ReviewedSnapshotCannotWriteAfterVaultLock()
    {
        using var temp = new TempDir();
        using var security = new SecurityContext();
        security.SetDek(new byte[32]);
        var path = Path.Combine(temp.Path, "master.vault");
        using var sut = CreateSut(path, new VaultService(security));
        Assert.True((await sut.AddNewAsync(new Account(Guid.NewGuid(), "Original", "AAAA"))).IsSuccess);
        var reviewed = (await sut.ReadSnapshotAsync()).Value;
        var cancellationToken = TestContext.Current.CancellationToken;
        var before = await File.ReadAllBytesAsync(path, cancellationToken);

        security.Lock();

        Assert.True((await sut.ReadSnapshotAsync()).IsFailed);
        Assert.True((await sut.ReplaceIfUnchangedAsync(reviewed, [])).IsFailed);
        Assert.Equal(before, await File.ReadAllBytesAsync(path, cancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplaceIfUnchangedAsync_FailedFinalHardeningPreservesPreviousEncryptedVault(bool denyRollback)
    {
        using var temp = new TempDir();
        using var security = new SecurityContext();
        security.SetDek(new byte[32]);
        var path = Path.Combine(temp.Path, "master.vault");
        var denyFinalFile = false;
        var staged = false;
        using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance, new VaultService(security), path,
            new DelegatingPlatformFileSecurity
            {
                RestrictFile = file =>
                {
                    if (denyFinalFile && file.EndsWith(".tmp", StringComparison.Ordinal)) staged = true;
                    if (staged && denyFinalFile && (file == path
                        || (denyRollback && file.EndsWith(".rollback", StringComparison.Ordinal))))
                        throw new UnauthorizedAccessException("Synthetic vault hardening failure.");
                }
            });
        var original = new Account(Guid.NewGuid(), "Original", "AAAA");
        Assert.True((await sut.AddNewAsync(original)).IsSuccess);
        var reviewed = (await sut.ReadSnapshotAsync()).Value;
        var before = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

        denyFinalFile = true;
        Assert.True((await sut.ReplaceIfUnchangedAsync(reviewed, [])).IsFailed);
        denyFinalFile = false;

        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp"));
        if (denyRollback)
        {
            var recoveryCopy = Assert.Single(Directory.GetFiles(temp.Path, "*.rollback"));
            Assert.Equal(before, await File.ReadAllBytesAsync(recoveryCopy, TestContext.Current.CancellationToken));
            return;
        }

        Assert.Empty(Directory.GetFiles(temp.Path, "*.rollback"));
        Assert.Equal(before, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.True((await sut.ReplaceIfUnchangedAsync(reviewed, [])).Value);
        Assert.Empty((await sut.GetAllAsync()).Value);
    }

    [Fact]
    public async Task ReadSnapshotAsync_ReturnsTheRevisionOfTheMigratedVault()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "master.vault");
        var envelopePath = Path.Combine(temp.Path, "authorization-envelope.bin");
        var cancellationToken = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(path, "TVLT-synthetic-legacy-data"u8.ToArray(), cancellationToken);
        await File.WriteAllTextAsync(envelopePath, "synthetic-envelope", cancellationToken);
        using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance, new LegacyMigrationTestVaultService(),
            path, NoOpPlatformFileSecurity.Instance, envelopePath);

        var snapshot = (await sut.ReadSnapshotAsync()).Value;

        Assert.Single(snapshot.Accounts);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path, cancellationToken))), snapshot.Revision);
        Assert.True((await sut.ReplaceIfUnchangedAsync(snapshot, [])).Value);
    }

    [Fact]
    public async Task GetAllAsync_WithWrongKeyForLegacyVault_LeavesOriginalBytesAndNoSnapshot()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "master.vault");
        var correctKey = RandomNumberGenerator.GetBytes(32);
        var wrongKey = RandomNumberGenerator.GetBytes(32);
        var nonce = RandomNumberGenerator.GetBytes(AeadAlgorithm.Aes256Gcm.NonceSize);
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(Array.Empty<object>());
        byte[]? ciphertext = null;
        try
        {
            using (var key = Key.Import(AeadAlgorithm.Aes256Gcm, correctKey, KeyBlobFormat.RawSymmetricKey))
                ciphertext = AeadAlgorithm.Aes256Gcm.Encrypt(key, nonce, ReadOnlySpan<byte>.Empty, plaintext);
            var original = "TVLT"u8.ToArray().Concat(nonce).Concat(ciphertext).ToArray();
            await File.WriteAllBytesAsync(path, original, TestContext.Current.CancellationToken);

            var securityContext = new Mock<ISecurityContext>();
            securityContext.SetupGet(value => value.IsUnlocked).Returns(true);
            securityContext.Setup(value => value.GetDekCopy()).Returns(() => (byte[])wrongKey.Clone());
            using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance,
                new VaultService(securityContext.Object), path, NoOpPlatformFileSecurity.Instance,
                Path.Combine(temp.Path, "authorization-envelope.bin"));

            var result = await sut.GetAllAsync();

            Assert.True(result.IsFailed);
            Assert.Equal(original, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
            Assert.False(Directory.Exists(Path.Combine(temp.Path, LegacyVaultRollbackSnapshot.DirectoryName)));
            CryptographicOperations.ZeroMemory(original);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(correctKey);
            CryptographicOperations.ZeroMemory(wrongKey);
            CryptographicOperations.ZeroMemory(nonce);
            CryptographicOperations.ZeroMemory(plaintext);
            if (ciphertext is not null) CryptographicOperations.ZeroMemory(ciphertext);
        }
    }

    [Fact]
    public async Task GetAllAsync_WithCurrentFormat_DoesNotRewriteOrCreateLegacySnapshot()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "master.vault");
        var current = "TVL2-current-encrypted-data"u8.ToArray();
        await File.WriteAllBytesAsync(path, current, TestContext.Current.CancellationToken);
        var vault = new LegacyMigrationTestVaultService();
        using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance, vault, path,
            NoOpPlatformFileSecurity.Instance, Path.Combine(temp.Path, "authorization-envelope.bin"));

        var result = await sut.GetAllAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(current, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal(0, vault.EncryptionCount);
        Assert.False(Directory.Exists(Path.Combine(temp.Path, LegacyVaultRollbackSnapshot.DirectoryName)));
    }

    [Fact]
    public async Task GetAllAsync_WhenLegacyVaultIsCorrupt_LeavesOriginalBytesAndNoSnapshot()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "master.vault");
        var original = "TVLT-corrupt-encrypted-data"u8.ToArray();
        await File.WriteAllBytesAsync(path, original, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "authorization-envelope.bin"), "synthetic-envelope", TestContext.Current.CancellationToken);
        using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance,
            new ThrowingVaultService(new CryptographicException("synthetic invalid vault")), path,
            NoOpPlatformFileSecurity.Instance, Path.Combine(temp.Path, "authorization-envelope.bin"));

        var result = await sut.GetAllAsync();

        Assert.True(result.IsFailed);
        Assert.Equal(original, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(Path.Combine(temp.Path, LegacyVaultRollbackSnapshot.DirectoryName)));
    }

    [Fact]
    public async Task GetAllAsync_WhenLegacySnapshotFails_LeavesOriginalVaultInPlace()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "master.vault");
        var original = "TVLT-encrypted-data"u8.ToArray();
        await File.WriteAllBytesAsync(path, original, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "authorization-envelope.bin"), "synthetic-envelope", TestContext.Current.CancellationToken);
        var vault = new LegacyMigrationTestVaultService();
        using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance, vault, path,
            new DelegatingPlatformFileSecurity
            {
                RestrictDirectory = directory =>
                {
                    if (directory.Contains("pre-upgrade-rollback.", StringComparison.Ordinal))
                        throw new UnauthorizedAccessException("synthetic snapshot denial");
                }
            }, Path.Combine(temp.Path, "authorization-envelope.bin"));

        var result = await sut.GetAllAsync();

        Assert.True(result.IsFailed);
        Assert.Equal(original, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(Path.Combine(temp.Path, LegacyVaultRollbackSnapshot.DirectoryName)));
        Assert.Empty(Directory.GetDirectories(temp.Path, "pre-upgrade-rollback.*.tmp"));
    }

    [Fact]
    public async Task GetAllAsync_WhenLegacyConversionCommitFails_KeepsOldVaultAndRollbackCopy()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "master.vault");
        var original = "TVLT-encrypted-data"u8.ToArray();
        await File.WriteAllBytesAsync(path, original, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(temp.Path, "authorization-envelope.bin"), "synthetic-envelope", TestContext.Current.CancellationToken);
        using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance,
            new LegacyMigrationTestVaultService(), path,
            new DelegatingPlatformFileSecurity
            {
                RestrictFile = file =>
                {
                    if (file.StartsWith(path + ".", StringComparison.Ordinal)
                        && file.EndsWith(".tmp", StringComparison.Ordinal))
                        File.WriteAllText(file, "synthetic truncated staging");
                }
            }, Path.Combine(temp.Path, "authorization-envelope.bin"));

        var result = await sut.GetAllAsync();

        Assert.True(result.IsFailed);
        Assert.Equal(original, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal(original, await File.ReadAllBytesAsync(Path.Combine(
            temp.Path, LegacyVaultRollbackSnapshot.DirectoryName, "master.totp"), TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(temp.Path, "master.vault.*.tmp"));
    }

    [Fact]
    public async Task GetAllAsync_WithCustomVaultAndSeparateEnvelope_ConvertsBesideCustomPath()
    {
        using var temp = new TempDir();
        var vaultDirectory = Path.Combine(temp.Path, "vault");
        var configDirectory = Path.Combine(temp.Path, "config");
        Directory.CreateDirectory(vaultDirectory);
        Directory.CreateDirectory(configDirectory);
        var path = Path.Combine(vaultDirectory, "custom.vault");
        var envelopePath = Path.Combine(configDirectory, "authorization-envelope.bin");
        var original = "TVLT-custom-encrypted-data"u8.ToArray();
        await File.WriteAllBytesAsync(path, original, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(envelopePath, "synthetic-envelope", TestContext.Current.CancellationToken);
        using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance,
            new LegacyMigrationTestVaultService(), path,
            NoOpPlatformFileSecurity.Instance, envelopePath);

        var result = await sut.GetAllAsync();

        Assert.True(result.IsSuccess);
        Assert.StartsWith("TVL2", Encoding.ASCII.GetString(
            await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)));
        Assert.Equal(original, await File.ReadAllBytesAsync(Path.Combine(vaultDirectory,
            LegacyVaultRollbackSnapshot.DirectoryName, "master.totp"), TestContext.Current.CancellationToken));
        Assert.Equal("synthetic-envelope", await File.ReadAllTextAsync(Path.Combine(vaultDirectory,
            LegacyVaultRollbackSnapshot.DirectoryName, "authorization-envelope.bin"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task GetAllAsync_WhenExistingRollbackVaultDiffers_LeavesLegacyVaultInPlace()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "master.vault");
        var envelopePath = Path.Combine(temp.Path, "authorization-envelope.bin");
        var original = "TVLT-original-encrypted-data"u8.ToArray();
        await File.WriteAllBytesAsync(path, original, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(envelopePath, "synthetic-envelope", TestContext.Current.CancellationToken);
        LegacyVaultRollbackSnapshot.Ensure(path, envelopePath, NoOpPlatformFileSecurity.Instance);
        await File.WriteAllTextAsync(Path.Combine(temp.Path,
            LegacyVaultRollbackSnapshot.DirectoryName, "master.totp"), "tampered-copy", TestContext.Current.CancellationToken);
        using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance,
            new LegacyMigrationTestVaultService(), path,
            NoOpPlatformFileSecurity.Instance, envelopePath);

        var result = await sut.GetAllAsync();

        Assert.True(result.IsFailed);
        Assert.Equal(original, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CommitImportAsync_WithoutLegacyEnvelope_DoesNotReplaceOldVault()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "master.vault");
        var original = "TVLT-encrypted-data"u8.ToArray();
        await File.WriteAllBytesAsync(path, original, TestContext.Current.CancellationToken);
        using var sut = new AccountDAL(NullLogger<AccountDAL>.Instance,
            new LegacyMigrationTestVaultService(), path,
            NoOpPlatformFileSecurity.Instance, Path.Combine(temp.Path, "authorization-envelope.bin"));

        var result = await sut.CommitImportAsync([new Account(Guid.NewGuid(), "Synthetic", "AAAA")]);

        Assert.True(result.IsFailed);
        Assert.Equal(original, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(Path.Combine(temp.Path, LegacyVaultRollbackSnapshot.DirectoryName)));
    }

    [Fact]
    public async Task GetAllAsync_WhenStorageMissing_ReturnsEmptyList()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var sut = CreateSut(storagePath, new EchoVaultService());

        var result = await sut.GetAllAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value);
    }

    [Fact]
    public async Task AddUpdateDelete_RoundTripFlow_PersistsExpectedEntries()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var sut = CreateSut(storagePath, new EchoVaultService());

        var id = Guid.NewGuid();
        var created = new Account(id, "GitHub", "AAAA", "john", isFavorite: true);

        Assert.True((await sut.AddNewAsync(created)).IsSuccess);

        var afterCreate = await sut.GetAllAsync();
        Assert.True(afterCreate.IsSuccess);
        var createdEntry = Assert.Single(afterCreate.Value);
        Assert.Equal("AAAA", createdEntry.Secret);
        Assert.True(createdEntry.IsFavorite);

        var updated = new Account(id, "GitHub", "BBBB", "john.doe");
        Assert.True((await sut.UpdateAsync(updated)).IsSuccess);

        var afterUpdate = await sut.GetAllAsync();
        Assert.True(afterUpdate.IsSuccess);
        var updatedEntry = Assert.Single(afterUpdate.Value);
        Assert.Equal("BBBB", updatedEntry.Secret);
        Assert.Equal("john.doe", updatedEntry.AccountName);
        Assert.False(updatedEntry.IsFavorite);

        Assert.True((await sut.DeleteAsync(updated)).IsSuccess);

        var afterDelete = await sut.GetAllAsync();
        Assert.True(afterDelete.IsSuccess);
        Assert.Empty(afterDelete.Value);
    }

    [Fact]
    public async Task CommitImportAsync_ReplacesVaultWithOneEncryptionAndWrite()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var vault = new CountingVaultService();
        var sut = CreateSut(storagePath, vault);
        Assert.True((await sut.AddNewAsync(
            new Account(Guid.NewGuid(), "Old", "JBSWY3DPEHPK3PXP"))).IsSuccess);
        var encryptionsBeforeCommit = vault.EncryptionCount;
        var imported = Enumerable.Range(1, 600)
            .Select(index => new Account(
                Guid.NewGuid(),
                $"Issuer {index}",
                "JBSWY3DPEHPK3PXP",
                $"account-{index}"))
            .ToArray();

        var result = await sut.CommitImportAsync(imported);

        Assert.True(result.IsSuccess);
        Assert.Equal(encryptionsBeforeCommit + 1, vault.EncryptionCount);
        var stored = await sut.GetAllAsync();
        Assert.True(stored.IsSuccess);
        Assert.Equal(600, stored.Value.Count);
        Assert.DoesNotContain(stored.Value, account => account.Issuer == "Old");
    }

    [Fact]
    public async Task SaveAndDeleteGroup_UpdatesEveryAssignmentInSingleVaultWrite()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var vault = new EchoVaultService();
        var sut = CreateSut(storagePath, vault);
        var first = new Account(Guid.NewGuid(), "GitHub", "AAAA", "alice");
        var second = new Account(Guid.NewGuid(), "Microsoft", "BBBB", "bob");
        var third = new Account(Guid.NewGuid(), "Google", "CCCC", "carol");
        Assert.True((await sut.AddNewAsync(first)).IsSuccess);
        Assert.True((await sut.AddNewAsync(second)).IsSuccess);
        Assert.True((await sut.AddNewAsync(third)).IsSuccess);
        var group = new AccountGroup(Guid.NewGuid(), "Work", "#4F6BED");

        Assert.True((await sut.SaveGroupAsync(group, [first.ID, second.ID])).IsSuccess);
        var grouped = (await sut.GetAllAsync()).Value;
        Assert.Equal(group, grouped.Single(account => account.ID == first.ID).Group);
        Assert.Equal(group, grouped.Single(account => account.ID == second.ID).Group);
        Assert.Null(grouped.Single(account => account.ID == third.ID).Group);

        var renamed = new AccountGroup(group.Id, "Office", "#E45757");
        Assert.True((await sut.SaveGroupAsync(renamed, [second.ID, third.ID])).IsSuccess);
        var reassigned = (await sut.GetAllAsync()).Value;
        Assert.Null(reassigned.Single(account => account.ID == first.ID).Group);
        Assert.Equal(renamed, reassigned.Single(account => account.ID == second.ID).Group);
        Assert.Equal(renamed, reassigned.Single(account => account.ID == third.ID).Group);

        Assert.True((await sut.DeleteGroupAsync(group.Id)).IsSuccess);
        Assert.All((await sut.GetAllAsync()).Value, account => Assert.Null(account.Group));
    }

    [Fact]
    public async Task SaveGroup_AllowsOneAccountInSeveralGroupsWithoutReplacingMemberships()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var sut = CreateSut(storagePath, new EchoVaultService());
        var account = new Account(Guid.NewGuid(), "GitHub", "AAAA", "alice");
        Assert.True((await sut.AddNewAsync(account)).IsSuccess);
        var test1 = new AccountGroup(Guid.NewGuid(), "test1", "#4C956C");
        var test2 = new AccountGroup(Guid.NewGuid(), "test2", "#4F6BED");
        var test3 = new AccountGroup(Guid.NewGuid(), "test3", "#E45757");

        Assert.True((await sut.SaveGroupAsync(test1, [account.ID])).IsSuccess);
        Assert.True((await sut.SaveGroupAsync(test2, [account.ID])).IsSuccess);
        Assert.True((await sut.SaveGroupAsync(test3, [account.ID])).IsSuccess);

        var stored = Assert.Single((await sut.GetAllAsync()).Value);
        Assert.Equal(3, stored.Groups.Count);
        Assert.Contains(test1, stored.Groups);
        Assert.Contains(test2, stored.Groups);
        Assert.Contains(test3, stored.Groups);

        Assert.True((await sut.DeleteGroupAsync(test2.Id)).IsSuccess);
        stored = Assert.Single((await sut.GetAllAsync()).Value);
        Assert.Equal([test1.Id, test3.Id], stored.Groups.Select(group => group.Id));
    }

    [Fact]
    public async Task SaveFavorites_UpdatesEverySelectionWithoutChangingGroupMetadata()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var sut = CreateSut(storagePath, new EchoVaultService());
        var group = new AccountGroup(Guid.NewGuid(), "Work", "#4F6BED");
        var first = new Account(Guid.NewGuid(), "GitHub", "AAAA", "alice", group: group, isFavorite: true);
        var second = new Account(Guid.NewGuid(), "Microsoft", "BBBB", "bob");
        Assert.True((await sut.AddNewAsync(first)).IsSuccess);
        Assert.True((await sut.AddNewAsync(second)).IsSuccess);

        var result = await sut.SaveFavoritesAsync([second.ID]);

        Assert.True(result.IsSuccess);
        var stored = (await sut.GetAllAsync()).Value;
        var storedFirst = stored.Single(account => account.ID == first.ID);
        var storedSecond = stored.Single(account => account.ID == second.ID);
        Assert.False(storedFirst.IsFavorite);
        Assert.Equal(group, storedFirst.Group);
        Assert.True(storedSecond.IsFavorite);
        Assert.Null(storedSecond.Group);
    }

    [Fact]
    public async Task SaveGroup_WhenNoSelectedAccountExists_LeavesAssignmentsUnchanged()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var sut = CreateSut(storagePath, new EchoVaultService());
        var existingGroup = new AccountGroup(Guid.NewGuid(), "Work", "#4F6BED");
        var account = new Account(
            Guid.NewGuid(),
            "GitHub",
            "AAAA",
            "alice",
            group: existingGroup);
        Assert.True((await sut.AddNewAsync(account)).IsSuccess);

        var result = await sut.SaveGroupAsync(
            new AccountGroup(existingGroup.Id, "Renamed", "#E45757"),
            [Guid.NewGuid()]);

        Assert.True(result.IsFailed);
        Assert.Equal(existingGroup, Assert.Single((await sut.GetAllAsync()).Value).Group);
    }

    [Fact]
    public async Task ExportEncryptedAsync_WritesDecryptableBlob()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var exportPath = Path.Combine(temp.Path, "export.totp");
        var vault = new EchoVaultService();
        var sut = CreateSut(storagePath, vault);

        var entry = new Account(Guid.NewGuid(), "Google", "CCCC", "a@b.com");
        Assert.True((await sut.AddNewAsync(entry)).IsSuccess);

        var exportResult = await sut.ExportEncryptedAsync(exportPath);

        Assert.True(exportResult.IsSuccess);
        Assert.True(File.Exists(exportPath));
        var exportedBlob = await File.ReadAllBytesAsync(exportPath, cancellationToken);
        var exportedItems = vault.ReadVault(exportedBlob).Accounts;
        var exported = Assert.Single(exportedItems);
        Assert.Equal(entry.ID, exported.ID);
        Assert.Equal("CCCC", exported.Secret);
    }

    [Fact]
    public async Task ExportEncryptedAsync_WhenTargetDirectoryMissing_ReturnsMappedError()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var sut = CreateSut(storagePath, new EchoVaultService());
        Assert.True((await sut.AddNewAsync(new Account(Guid.NewGuid(), "GitLab", "DDDD"))).IsSuccess);

        var target = Path.Combine(temp.Path, "missing", "export.totp");

        var result = await sut.ExportEncryptedAsync(target);

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorCode.ExportFileWriteFailed, result.GetErrorCode());
    }

    [Fact]
    public async Task ReEncryptStorageAsync_PreservesStoredEntries()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var sut = CreateSut(storagePath, new EchoVaultService());

        var entry = new Account(Guid.NewGuid(), "Azure", "EEEE");
        Assert.True((await sut.AddNewAsync(entry)).IsSuccess);

        var reEncryptResult = await sut.ReEncryptStorageAsync();
        var after = await sut.GetAllAsync();

        Assert.True(reEncryptResult.IsSuccess);
        Assert.True(after.IsSuccess);
        Assert.Single(after.Value);
        Assert.Equal(entry.ID, after.Value[0].ID);
    }

    [Fact]
    public async Task BackupOtpEntriesStorageFileAsync_WhenStorageMissing_ReturnsSuccess()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var sut = CreateSut(storagePath, new EchoVaultService());

        var result = await sut.BackupOtpEntriesStorageFileAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(Directory.GetFiles(temp.Path, "*.bak*"));
    }

    [Fact]
    public async Task BackupOtpEntriesStorageFileAsync_RotatesBackupsAndSkipsWhenUnchanged()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var sut = CreateSut(storagePath, new EchoVaultService());

        Assert.True((await sut.AddNewAsync(new Account(Guid.NewGuid(), "One", "1111"))).IsSuccess);
        Assert.True((await sut.BackupOtpEntriesStorageFileAsync()).IsSuccess);
        var bak1 = storagePath + ".bak1";
        Assert.True(File.Exists(bak1));
        var firstWrite = File.GetLastWriteTimeUtc(bak1);

        Assert.True((await sut.BackupOtpEntriesStorageFileAsync()).IsSuccess);
        var secondWrite = File.GetLastWriteTimeUtc(bak1);
        Assert.Equal(firstWrite, secondWrite);

        Assert.True((await sut.AddNewAsync(new Account(Guid.NewGuid(), "Two", "2222"))).IsSuccess);
        Assert.True((await sut.BackupOtpEntriesStorageFileAsync()).IsSuccess);

        Assert.True(File.Exists(storagePath + ".bak1"));
        Assert.True(File.Exists(storagePath + ".bak2"));
    }

    [Fact]
    public async Task BackupOtpEntriesStorageFileAsync_KeepsExactlyFiveGenerations()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var sut = CreateSut(storagePath, new EchoVaultService());

        for (var generation = 1; generation <= 7; generation++)
        {
            Assert.True((await sut.AddNewAsync(new Account(
                Guid.NewGuid(),
                $"Account {generation}",
                $"secret-{generation}"))).IsSuccess);
            Assert.True((await sut.BackupOtpEntriesStorageFileAsync()).IsSuccess);
        }

        Assert.Equal(5, Directory.GetFiles(temp.Path, "master.totp.bak*").Length);
        for (var generation = 1; generation <= 5; generation++)
            Assert.True(File.Exists($"{storagePath}.bak{generation}"));
        Assert.False(File.Exists($"{storagePath}.bak6"));
    }

    [Fact]
    public async Task BackupOtpEntriesStorageFileAsync_PublishedGenerationCanRestoreVault()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var vault = new EchoVaultService();
        var sut = CreateSut(storagePath, vault);
        var recoverable = new Account(Guid.NewGuid(), "Recoverable", "SYNTHETIC", "backup@example.test");
        Assert.True((await sut.AddNewAsync(recoverable)).IsSuccess);
        Assert.True((await sut.BackupOtpEntriesStorageFileAsync()).IsSuccess);
        Assert.True((await sut.AddNewAsync(new Account(Guid.NewGuid(), "Later", "SYNTHETIC-2"))).IsSuccess);

        File.Copy($"{storagePath}.bak1", storagePath, overwrite: true);
        var restored = await CreateSut(storagePath, vault).GetAllAsync();

        Assert.True(restored.IsSuccess);
        var account = Assert.Single(restored.Value);
        Assert.Equal(recoverable.ID, account.ID);
        Assert.Equal(recoverable.Secret, account.Secret);
    }

    [Fact]
    public async Task GetAllAsync_WhenVaultThrowsCryptographicException_ReturnsDecryptFailedError()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        await File.WriteAllBytesAsync(storagePath, Encoding.UTF8.GetBytes("blob"), cancellationToken);
        var sut = CreateSut(storagePath, new ThrowingVaultService(new CryptographicException("bad")));

        var result = await sut.GetAllAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorCode.OtpStorageDecryptFailed, result.GetErrorCode());
    }

    [Fact]
    public async Task AddNewAsync_WhenDirectoryCannotBeHardened_ReturnsAccessDeniedWithoutCreatingVault()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var fileSecurity = new DelegatingPlatformFileSecurity
        {
            RestrictDirectory = _ => throw new UnauthorizedAccessException("denied")
        };
        var sut = new AccountDAL(
            NullLogger<AccountDAL>.Instance,
            new EchoVaultService(),
            storagePath,
            fileSecurity);

        var result = await sut.AddNewAsync(new Account(Guid.NewGuid(), "GitHub", "AAAA"));

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorCode.OtpStorageAccessDenied, result.GetErrorCode());
        Assert.False(File.Exists(storagePath));
        Assert.Empty(Directory.GetFiles(temp.Path, "master.totp.*.tmp"));
    }

    [Fact]
    public async Task AddNewAsync_WhenStagedFileCannotBeHardened_PreservesExistingVault()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var originalBytes = Encoding.UTF8.GetBytes("[]");
        await File.WriteAllBytesAsync(storagePath, originalBytes, cancellationToken);
        var fileSecurity = new DelegatingPlatformFileSecurity
        {
            RestrictFile = path =>
            {
                if (path.EndsWith(".tmp", StringComparison.Ordinal))
                {
                    throw new UnauthorizedAccessException("denied");
                }
            }
        };
        var sut = new AccountDAL(
            NullLogger<AccountDAL>.Instance,
            new EchoVaultService(),
            storagePath,
            fileSecurity);

        var result = await sut.AddNewAsync(new Account(Guid.NewGuid(), "GitHub", "AAAA"));

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorCode.OtpStorageAccessDenied, result.GetErrorCode());
        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(storagePath, cancellationToken));
        Assert.Empty(Directory.GetFiles(temp.Path, "master.totp.*.tmp"));
    }

    [Fact]
    public async Task AddNewAsync_WhenStagedVaultIsTruncated_PreservesExistingVault()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var originalBytes = Encoding.UTF8.GetBytes("[]");
        await File.WriteAllBytesAsync(storagePath, originalBytes, cancellationToken);
        var sut = new AccountDAL(
            NullLogger<AccountDAL>.Instance,
            new EchoVaultService(),
            storagePath,
            new DelegatingPlatformFileSecurity
            {
                RestrictFile = path =>
                {
                    if (path.EndsWith(".tmp", StringComparison.Ordinal))
                        File.WriteAllText(path, "[");
                }
            });

        var result = await sut.AddNewAsync(new Account(Guid.NewGuid(), "GitHub", "AAAA"));

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorCode.OtpCreateFailed, result.GetErrorCode());
        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(storagePath, cancellationToken));
        Assert.Empty(Directory.GetFiles(temp.Path, "master.totp.*.tmp"));
    }

    [Fact]
    public async Task AddNewAsync_WhenPostCommitHardeningFails_RollsBackExistingVault()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var originalBytes = Encoding.UTF8.GetBytes("[]");
        await File.WriteAllBytesAsync(storagePath, originalBytes, cancellationToken);
        var stagedFileWasHardened = false;
        var sut = new AccountDAL(
            NullLogger<AccountDAL>.Instance,
            new EchoVaultService(),
            storagePath,
            new DelegatingPlatformFileSecurity
            {
                RestrictFile = path =>
                {
                    if (path.EndsWith(".tmp", StringComparison.Ordinal))
                    {
                        stagedFileWasHardened = true;
                    }
                    else if (stagedFileWasHardened
                             && string.Equals(path, storagePath, StringComparison.Ordinal))
                    {
                        throw new UnauthorizedAccessException("denied after commit");
                    }
                }
            });

        var result = await sut.AddNewAsync(new Account(Guid.NewGuid(), "GitHub", "AAAA"));

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorCode.OtpStorageAccessDenied, result.GetErrorCode());
        Assert.Equal(originalBytes, await File.ReadAllBytesAsync(storagePath, cancellationToken));
        Assert.Empty(Directory.GetFiles(temp.Path, "master.totp.*.tmp"));
        Assert.Empty(Directory.GetFiles(temp.Path, "master.totp.*.rollback"));
    }

    [Fact]
    public async Task AddNewAsync_WhenFirstCommitHardeningFails_RemovesFailedVault()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var sut = new AccountDAL(
            NullLogger<AccountDAL>.Instance,
            new EchoVaultService(),
            storagePath,
            new DelegatingPlatformFileSecurity
            {
                RestrictFile = path =>
                {
                    if (string.Equals(path, storagePath, StringComparison.Ordinal))
                        throw new UnauthorizedAccessException("denied after commit");
                }
            });

        var result = await sut.AddNewAsync(new Account(Guid.NewGuid(), "GitHub", "AAAA"));

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorCode.OtpStorageAccessDenied, result.GetErrorCode());
        Assert.False(File.Exists(storagePath));
        Assert.Empty(Directory.GetFiles(temp.Path, "master.totp.*.tmp"));
        Assert.Empty(Directory.GetFiles(temp.Path, "master.totp.*.rollback"));
    }

    [Fact]
    public async Task AddNewAsync_AfterCommit_ClearsTemporaryEncryptedBlob()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var vault = new TrackingVaultService();
        var sut = CreateSut(storagePath, vault);

        var result = await sut.AddNewAsync(new Account(Guid.NewGuid(), "GitHub", "AAAA"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(vault.LastEncryptedBlob);
        Assert.All(vault.LastEncryptedBlob, value => Assert.Equal(0, value));
    }

    [Fact]
    public async Task GetAllAsync_WhenVaultCannotBeHardened_ReturnsAccessDenied()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        await File.WriteAllTextAsync(storagePath, "[]", cancellationToken);
        var sut = new AccountDAL(
            NullLogger<AccountDAL>.Instance,
            new EchoVaultService(),
            storagePath,
            new DelegatingPlatformFileSecurity
            {
                RestrictFile = _ => throw new UnauthorizedAccessException("denied")
            });

        var result = await sut.GetAllAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorCode.OtpStorageAccessDenied, result.GetErrorCode());
    }

    [Fact]
    public async Task ExportEncryptedAsync_WhenStagedExportCannotBeHardened_PreservesExistingTarget()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        await File.WriteAllTextAsync(storagePath, "[]", cancellationToken);
        var targetPath = Path.Combine(temp.Path, "export.totp");
        var originalTarget = Encoding.UTF8.GetBytes("existing");
        await File.WriteAllBytesAsync(targetPath, originalTarget, cancellationToken);
        var sut = new AccountDAL(
            NullLogger<AccountDAL>.Instance,
            new EchoVaultService(),
            storagePath,
            new DelegatingPlatformFileSecurity
            {
                RestrictFile = path =>
                {
                    if (path.EndsWith(".tmp", StringComparison.Ordinal))
                    {
                        throw new UnauthorizedAccessException("denied");
                    }
                }
            });

        var result = await sut.ExportEncryptedAsync(targetPath);

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorCode.ExportFileAccessDenied, result.GetErrorCode());
        Assert.Equal(originalTarget, await File.ReadAllBytesAsync(targetPath, cancellationToken));
        Assert.Empty(Directory.GetFiles(temp.Path, "export.totp.*.tmp"));
    }

    [Fact]
    public async Task BackupAsync_WhenStagedBackupCannotBeHardened_DoesNotRotateBackups()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var setupSut = CreateSut(storagePath, new EchoVaultService());
        Assert.True((await setupSut.AddNewAsync(new Account(Guid.NewGuid(), "GitHub", "AAAA"))).IsSuccess);
        var sut = new AccountDAL(
            NullLogger<AccountDAL>.Instance,
            new EchoVaultService(),
            storagePath,
            new DelegatingPlatformFileSecurity
            {
                RestrictFile = path =>
                {
                    if (Path.GetFileName(path).Contains(".bak1.", StringComparison.Ordinal)
                        && path.EndsWith(".tmp", StringComparison.Ordinal))
                    {
                        throw new UnauthorizedAccessException("denied");
                    }
                }
            });

        var result = await sut.BackupOtpEntriesStorageFileAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorCode.OtpStorageBackupFailed, result.GetErrorCode());
        Assert.Empty(Directory.GetFiles(temp.Path, "*.bak*"));
    }

    [Fact]
    public async Task BackupAsync_WhenLatestStagingIsTruncated_DoesNotPublishBackup()
    {
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var setupSut = CreateSut(storagePath, new EchoVaultService());
        Assert.True((await setupSut.AddNewAsync(new Account(Guid.NewGuid(), "GitHub", "AAAA"))).IsSuccess);
        var sut = new AccountDAL(
            NullLogger<AccountDAL>.Instance,
            new EchoVaultService(),
            storagePath,
            new DelegatingPlatformFileSecurity
            {
                RestrictFile = path =>
                {
                    if (Path.GetFileName(path).Contains(".bak1.", StringComparison.Ordinal)
                        && path.EndsWith(".tmp", StringComparison.Ordinal))
                    {
                        File.WriteAllText(path, "[");
                    }
                }
            });

        var result = await sut.BackupOtpEntriesStorageFileAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorCode.OtpStorageBackupFailed, result.GetErrorCode());
        Assert.Empty(Directory.GetFiles(temp.Path, "*.bak*"));
        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp"));
    }

    [Fact]
    public async Task BackupAsync_WhenOlderGenerationCommitFails_DoesNotPublishNewLatestBackup()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temp = new TempDir();
        var storagePath = Path.Combine(temp.Path, "master.totp");
        var setupSut = CreateSut(storagePath, new EchoVaultService());
        Assert.True((await setupSut.AddNewAsync(new Account(Guid.NewGuid(), "One", "1111"))).IsSuccess);
        Assert.True((await setupSut.BackupOtpEntriesStorageFileAsync()).IsSuccess);
        Assert.True((await setupSut.AddNewAsync(new Account(Guid.NewGuid(), "Two", "2222"))).IsSuccess);
        Assert.True((await setupSut.BackupOtpEntriesStorageFileAsync()).IsSuccess);
        Assert.True((await setupSut.AddNewAsync(new Account(Guid.NewGuid(), "Three", "3333"))).IsSuccess);
        var originalLatest = await File.ReadAllBytesAsync($"{storagePath}.bak1", cancellationToken);
        var originalSecond = await File.ReadAllBytesAsync($"{storagePath}.bak2", cancellationToken);
        var secondGenerationWasStaged = false;
        var sut = new AccountDAL(
            NullLogger<AccountDAL>.Instance,
            new EchoVaultService(),
            storagePath,
            new DelegatingPlatformFileSecurity
            {
                RestrictFile = path =>
                {
                    if (path.StartsWith($"{storagePath}.bak2.", StringComparison.Ordinal)
                        && path.EndsWith(".tmp", StringComparison.Ordinal))
                    {
                        secondGenerationWasStaged = true;
                    }
                    else if (secondGenerationWasStaged
                             && string.Equals(path, $"{storagePath}.bak2", StringComparison.Ordinal))
                    {
                        throw new UnauthorizedAccessException("denied during rotation");
                    }
                }
            });

        var result = await sut.BackupOtpEntriesStorageFileAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(AppErrorCode.OtpStorageBackupFailed, result.GetErrorCode());
        Assert.Equal(originalLatest, await File.ReadAllBytesAsync($"{storagePath}.bak1", cancellationToken));
        Assert.Equal(originalSecond, await File.ReadAllBytesAsync($"{storagePath}.bak2", cancellationToken));
        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp"));
        Assert.Empty(Directory.GetFiles(temp.Path, "*.rollback"));

        var vault = new EchoVaultService();
        foreach (var backupPath in Directory.GetFiles(temp.Path, "master.totp.bak*"))
            Assert.NotNull(vault.ReadVault(await File.ReadAllBytesAsync(backupPath, cancellationToken)).Accounts);
    }

    private static AccountDAL CreateSut(string storagePath, IVaultService vault) =>
        new(NullLogger<AccountDAL>.Instance, vault, storagePath, NoOpPlatformFileSecurity.Instance);

    private sealed class EchoVaultService : IVaultService
    {
        public (List<Account> Accounts, VaultSyncHistory? History) ReadVault(byte[] encryptedBlob) =>
            (System.Text.Json.JsonSerializer.Deserialize<List<Account>>(encryptedBlob) ?? [], null);

        public byte[] EncryptVault(List<Account> entries, VaultSyncHistory? history = null) =>
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(entries);
    }

    private sealed class LegacyMigrationTestVaultService : IVaultService
    {
        public int EncryptionCount { get; private set; }

        public (List<Account> Accounts, VaultSyncHistory? History) ReadVault(byte[] encryptedBlob) =>
            ([new Account(Guid.NewGuid(), "Synthetic", "AAAA")], null);

        public byte[] EncryptVault(List<Account> entries, VaultSyncHistory? history = null)
        {
            EncryptionCount++;
            return "TVL2-current-encrypted-data"u8.ToArray();
        }
    }

    private sealed class ThrowingVaultService(Exception exception) : IVaultService
    {
        public (List<Account> Accounts, VaultSyncHistory? History) ReadVault(byte[] encryptedBlob) => throw exception;
        public byte[] EncryptVault(List<Account> entries, VaultSyncHistory? history = null) => throw exception;
    }

    private sealed class CountingVaultService : IVaultService
    {
        public int EncryptionCount { get; private set; }

        public (List<Account> Accounts, VaultSyncHistory? History) ReadVault(byte[] encryptedBlob) =>
            (System.Text.Json.JsonSerializer.Deserialize<List<Account>>(encryptedBlob) ?? [], null);

        public byte[] EncryptVault(List<Account> entries, VaultSyncHistory? history = null)
        {
            EncryptionCount++;
            return System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(entries);
        }
    }

    private sealed class TrackingVaultService : IVaultService
    {
        public byte[]? LastEncryptedBlob { get; private set; }

        public (List<Account> Accounts, VaultSyncHistory? History) ReadVault(byte[] encryptedBlob) => ([], null);

        public byte[] EncryptVault(List<Account> entries, VaultSyncHistory? history = null)
        {
            LastEncryptedBlob = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(entries);
            return LastEncryptedBlob;
        }
    }

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "totp-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                {
                    Directory.Delete(Path, recursive: true);
                }
            }
            catch
            {
                // best-effort test cleanup
            }
        }
    }
}
