using System.Security.Cryptography;
using FluentResults;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TOTP.Core.Backup;
using TOTP.Core.Models;
using TOTP.Core.Security.Interfaces;
using TOTP.Core.Security.Models;
using TOTP.Core.Services.Models;
using TOTP.DAL.Services;
using TOTP.Infrastructure.Security;
using TOTP.Infrastructure.Services;
using TOTP.Infrastructure.Sync;
using TOTP.Tests.Common;
using TOTP.Tests.Security;

namespace TOTP.Tests.Backup;

public sealed class AutomaticBackupSnapshotServiceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SyncRecovery_AuthenticatesPortableCopyBeforeMigration(bool empty)
    {
        var token = TestContext.Current.CancellationToken;
        var directory = CreateTemporaryDirectory();
        var path = Path.Combine(directory, "vault");
        var key = RandomNumberGenerator.GetBytes(32);
        try
        {
            using var security = new SecurityContext();
            security.SetDek(key);
            var vault = new VaultService(security);
            using var dal = new AccountDAL(NullLogger<AccountDAL>.Instance, vault, path, NoOpPlatformFileSecurity.Instance);
            if (!empty)
            {
                var group = new AccountGroup(Guid.NewGuid(), "Example", "#4C956C");
                Assert.True((await dal.AddNewAsync(new Account(Guid.NewGuid(), "Synthetic", "AAAA",
                    groups: [group], isFavorite: true))).IsSuccess);
            }

            var password = new MasterPasswordService(NullLogger<MasterPasswordService>.Instance);
            var store = new Mock<IAuthorizationEnvelopeStore>();
            var wrapper = await password.WrapKeyV2Async(key, "synthetic password", token);
            store.Setup(value => value.LoadAsync(token)).ReturnsAsync(() =>
                Result.Ok<AuthorizationEnvelopeV2?>(CreateDeviceEnvelope() with
                {
                    PasswordWrapper = wrapper with
                    {
                        Kdf = wrapper.Kdf with { Salt = wrapper.Kdf.Salt.ToArray() },
                        WrappedKey = wrapper.WrappedKey with
                        {
                            Nonce = wrapper.WrappedKey.Nonce.ToArray(),
                            Ciphertext = wrapper.WrappedKey.Ciphertext.ToArray()
                        }
                    }
                }));
            var snapshots = CreateService(path, store.Object, password, vault);
            var recovery = new SyncRecovery(path, snapshots, vault, NoOpPlatformFileSecurity.Instance,
                NullLogger<SyncRecovery>.Instance);
            var original = (await dal.ReadSnapshotAsync()).Value;
            Assert.False(await recovery.CreateVerifiedAsync(original, "wrong password", token));
            Assert.Empty(Directory.GetFiles(directory, "pre-sync-*"));
            Assert.Equal(original.Revision, (await dal.ReadSnapshotAsync()).Value.Revision);
            Assert.True(await recovery.CreateVerifiedAsync(original, "synthetic password", token));
            var copy = Assert.Single(Directory.GetFiles(directory, "pre-sync-*.otphbackup"));
            Assert.Equal(copy, recovery.RecoveryFile);
            var verified = await File.ReadAllBytesAsync(copy, token);
            Assert.False(await recovery.CreateVerifiedAsync(original, "wrong password", token));
            Assert.Equal(verified, await File.ReadAllBytesAsync(copy, token));
            Assert.Single(Directory.GetFiles(directory, "pre-sync-*"));
            Assert.Equal(original.Revision, (await dal.ReadSnapshotAsync()).Value.Revision);

            security.Lock();
            await using var stream = File.OpenRead(copy);
            var restored = await snapshots.ReadAccountsAsync(stream, "synthetic password", token);
            Assert.True(restored.IsSuccess);
            Assert.Equal(original.Accounts.Count, restored.Value.Count);
            if (!empty) Assert.True(VaultSyncHistory.SameContent(original.Accounts[0], restored.Value[0]));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Restore_OlderBackupRequiresReviewAndCannotRestoreDeletedAccountsOrTrust(bool desktop)
    {
        var token = TestContext.Current.CancellationToken;
        using var security = new SecurityContext();
        security.SetDek(new byte[32]);
        var vault = new VaultService(security);
        var directory = CreateTemporaryDirectory();
        var path = Path.Combine(directory, "vault.dat");
        try
        {
            using var dal = new AccountDAL(NullLogger<AccountDAL>.Instance, vault, path, NoOpPlatformFileSecurity.Instance);
            var original = new Account(Guid.NewGuid(), "Original", "AAAA");
            var deleted = new Account(Guid.NewGuid(), "Deleted", "BBBB");
            Assert.True((await dal.CommitImportAsync([original, deleted])).IsSuccess);
            var initial = (await dal.ReadSnapshotAsync()).Value;
            var history = VaultSyncHistory.Enroll(Guid.NewGuid(), new string('A', 64), desktop, initial.Accounts);
            Assert.True((await dal.CommitSyncAsync(initial, initial.Accounts, history, TestContext.Current.CancellationToken)).Value);
            var store = new Mock<IAuthorizationEnvelopeStore>();
            store.Setup(value => value.LoadAsync(token)).ReturnsAsync(Result.Ok<AuthorizationEnvelopeV2?>(CreateDeviceEnvelope()));
            var password = new Mock<IMasterPasswordService>();
            password.Setup(value => value.UnwrapKeyV2Async(It.IsAny<PasswordKeyWrapperV2>(), "correct password", token))
                .ReturnsAsync(() => new byte[32]);
            var backup = CreateService(path, store.Object, password.Object, vault);
            using var snapshot = (await backup.CreateAsync(token)).Value;
            await using var stream = new MemoryStream(snapshot.Payload.ToArray(), writable: false);
            var recovered = (await backup.ReadAccountsAsync(stream, "correct password", token)).Value;
            Assert.Equal(2, recovered.Count);

            var edited = new Account(original.ID, "Edited", "AAAA");
            Assert.True((await dal.UpdateAsync(edited)).IsSuccess);
            Assert.True((await dal.DeleteAsync(deleted)).IsSuccess);
            var active = (await dal.ReadSnapshotAsync()).Value;
            Assert.True((await dal.CommitSyncAsync(active, active.Accounts, active.History! with { Revoked = true }, TestContext.Current.CancellationToken)).Value);
            var revoked = (await dal.ReadSnapshotAsync()).Value;
            var importer = new AccountImportService(new AccountManager(dal));
            var rejected = await importer.RestoreBackupAsync(recovered, ImportConflictStrategy.ReplaceExisting,
                (_, _) => Task.FromResult(true), token);
            Assert.Equal(AccountImportStatus.InvalidTargets, rejected.Value.Status);
            Assert.Equal(revoked.Revision, (await dal.ReadSnapshotAsync()).Value.Revision);

            var selected = recovered.Where(account => account.ID == original.ID).ToArray();
            var stale = await importer.RestoreBackupAsync(selected, ImportConflictStrategy.ReplaceExisting, async (preview, _) =>
            {
                Assert.Single(preview.ChangedConflicts);
                Assert.True((await dal.SaveFavoritesAsync([original.ID])).IsSuccess);
                return true;
            }, token);
            Assert.True(stale.IsFailed);
            var latest = (await dal.ReadSnapshotAsync()).Value;
            Assert.True(Assert.Single(latest.Accounts).IsFavorite);
            Assert.Equal("Edited", latest.Accounts[0].Issuer);

            var restored = await importer.RestoreBackupWithConflictResolutionAsync(selected, (preview, _) =>
            {
                var conflict = Assert.Single(preview.ChangedConflicts);
                return Task.FromResult<AccountImportResolution?>(new([new(conflict.ImportIndex, AccountImportConflictAction.Replace)]));
            }, token);
            Assert.Equal(AccountImportStatus.Completed, restored.Value.Status);
            var final = (await dal.ReadSnapshotAsync()).Value;
            Assert.Equal("Original", Assert.Single(final.Accounts).Issuer);
            Assert.True(final.History!.Revoked);
            Assert.True(final.History.Records.Single(record => record.Id == deleted.ID).Deleted);
            Assert.Equal(latest.History!.Records.Single(record => record.Id == original.ID).Revision.Advance(desktop),
                final.History.Records.Single(record => record.Id == original.ID).Revision);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [MemberData(nameof(TOTP.Tests.Infrastructure.Services.TotpConfigurationTests.Configurations), MemberType = typeof(TOTP.Tests.Infrastructure.Services.TotpConfigurationTests))]
    public async Task CreateThenRead_V2Container_PreservesLinkedMultiGroupProfile(string algorithm, int digits)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = CreateTemporaryDirectory();
        var key = RandomNumberGenerator.GetBytes(32);
        try
        {
            using var security = new SecurityContext();
            security.SetDek(key);
            var vaultService = new VaultService(security);
            var firstGroup = new AccountGroup(Guid.NewGuid(), "test1", "#4C956C");
            var secondGroup = new AccountGroup(Guid.NewGuid(), "test2", "#4F6BED");
            var account = new Account(
                Guid.NewGuid(),
                "Issuer",
                "TEST",
                groups: [firstGroup, secondGroup], algorithm: algorithm, digits: digits);
            var vaultPath = Path.Combine(directory, "vault.dat");
            await File.WriteAllBytesAsync(
                vaultPath,
                vaultService.EncryptVault([account]),
                cancellationToken);
            var store = new Mock<IAuthorizationEnvelopeStore>();
            store.Setup(value => value.LoadAsync(cancellationToken))
                .ReturnsAsync(Result.Ok<AuthorizationEnvelopeV2?>(CreateDeviceEnvelope()));
            var password = new Mock<IMasterPasswordService>();
            password.Setup(value => value.UnwrapKeyV2Async(
                    It.IsAny<PasswordKeyWrapperV2>(),
                    "correct password",
                    cancellationToken))
                .ReturnsAsync(() => key.ToArray());
            var sut = CreateService(vaultPath, store.Object, password.Object, vaultService);

            using var snapshot = (await sut.CreateAsync(cancellationToken)).Value;
            var package = AutomaticBackupPackageV2Codec.Deserialize(snapshot.Payload);
            await using var backupStream = new MemoryStream(snapshot.Payload.ToArray(), writable: false);
            var restored = await sut.ReadAccountsAsync(
                backupStream,
                "correct password",
                cancellationToken);

            Assert.True(package.IsSuccess);
            Assert.NotEqual(Guid.Empty, package.Value.BackupId);
            Assert.NotEmpty(package.Value.EncryptedAccounts);
            Assert.NotEmpty(package.Value.EncryptedProfile);
            Assert.Null(package.Value.AuthorizationEnvelope.QuickUnlockWrapper);
            Assert.True(restored.IsSuccess);
            var restoredAccount = Assert.Single(restored.Value);
            Assert.Equal(algorithm, restoredAccount.Algorithm);
            Assert.Equal(digits, restoredAccount.Digits);
            Assert.Equal(account.Secret, restoredAccount.Secret);
            Assert.Equal(
                new[] { firstGroup.Id, secondGroup.Id },
                restoredAccount.Groups.Select(group => group.Id));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task CreateAsync_RemovesDeviceQuickUnlockWrapperFromPortableSnapshot()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = CreateTemporaryDirectory();
        try
        {
            var vaultPath = Path.Combine(directory, "vault.dat");
            var vault = new byte[] { 1, 3, 5, 7 };
            await File.WriteAllBytesAsync(vaultPath, vault, cancellationToken);
            var store = new Mock<IAuthorizationEnvelopeStore>();
            store.Setup(value => value.LoadAsync(cancellationToken))
                .ReturnsAsync(Result.Ok<AuthorizationEnvelopeV2?>(CreateDeviceEnvelope()));
            var sut = CreateService(vaultPath, store.Object, new Mock<IMasterPasswordService>().Object, new CapturingVaultReader([]));

            using var snapshot = (await sut.CreateAsync(cancellationToken)).Value;
            var decoded = AutomaticBackupPackageV1Codec.Deserialize(snapshot.Payload);

            Assert.True(decoded.IsSuccess);
            Assert.Equal(vault, decoded.Value.EncryptedVault);
            Assert.Null(decoded.Value.AuthorizationEnvelope.QuickUnlockWrapper);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ReadAccountsAsync_CorrectMasterPassword_UsesIndependentBackupKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var package = CreatePortablePackage();
        var encoded = AutomaticBackupPackageV1Codec.Serialize(package).Value;
        var expectedAccounts = new[]
        {
            new Account(Guid.NewGuid(), "Issuer", "JBSWY3DPEHPK3PXP")
        };
        var password = new Mock<IMasterPasswordService>();
        password.Setup(value => value.UnwrapKeyV2Async(
                It.IsAny<PasswordKeyWrapperV2>(),
                "correct password",
                cancellationToken))
            .ReturnsAsync([7, 8, 9]);
        var reader = new CapturingVaultReader(expectedAccounts);
        var temporaryVaultPath = Path.GetTempFileName();
        var sut = CreateService(temporaryVaultPath, Mock.Of<IAuthorizationEnvelopeStore>(), password.Object, reader);
        try
        {
            await using var stream = new MemoryStream(encoded, writable: false);

            var result = await sut.ReadAccountsAsync(stream, "correct password", cancellationToken);

            Assert.True(result.IsSuccess);
            Assert.Equal(expectedAccounts, result.Value);
            Assert.Equal(package.EncryptedVault, reader.EncryptedVault);
            Assert.Equal(new byte[] { 7, 8, 9 }, reader.VaultKey);
        }
        finally
        {
            File.Delete(temporaryVaultPath);
        }
    }

    [Fact]
    public async Task ReadAccountsAsync_WrongMasterPassword_DoesNotAttemptVaultDecryption()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var encoded = AutomaticBackupPackageV1Codec.Serialize(CreatePortablePackage()).Value;
        var password = new Mock<IMasterPasswordService>();
        password.Setup(value => value.UnwrapKeyV2Async(
                It.IsAny<PasswordKeyWrapperV2>(),
                It.IsAny<string>(),
                cancellationToken))
            .ReturnsAsync((byte[]?)null);
        var reader = new CapturingVaultReader([]);
        var temporaryVaultPath = Path.GetTempFileName();
        var sut = CreateService(temporaryVaultPath, Mock.Of<IAuthorizationEnvelopeStore>(), password.Object, reader);
        try
        {
            await using var stream = new MemoryStream(encoded, writable: false);

            var result = await sut.ReadAccountsAsync(stream, "wrong password", cancellationToken);

            Assert.True(result.IsFailed);
            Assert.Equal(AutomaticBackupErrorCode.InvalidPassword, ErrorCode(result.Errors));
            Assert.False(reader.WasCalled);
        }
        finally
        {
            File.Delete(temporaryVaultPath);
        }
    }

    private static AutomaticBackupSnapshotService CreateService(
        string vaultPath,
        IAuthorizationEnvelopeStore store,
        IMasterPasswordService password,
        IVaultSnapshotReader reader) => new(
        vaultPath,
        store,
        password,
        reader,
        NoOpPlatformFileSecurity.Instance,
        TimeProvider.System,
        NullLogger<AutomaticBackupSnapshotService>.Instance);

    private static AutomaticBackupPackageV1 CreatePortablePackage()
    {
        var vault = new byte[] { 2, 4, 6, 8 };
        return new AutomaticBackupPackageV1
        {
            CreatedUtc = DateTimeOffset.UtcNow,
            VaultSha256 = Convert.ToHexString(SHA256.HashData(vault)),
            EncryptedVault = vault,
            AuthorizationEnvelope = AuthorizationEnvelopeV2CodecTests.CreateEnvelope()
        };
    }

    private static AuthorizationEnvelopeV2 CreateDeviceEnvelope() =>
        AuthorizationEnvelopeV2CodecTests.CreateEnvelope() with
        {
            QuickUnlockWrapper = new PlatformQuickUnlockWrapperV2
            {
                Provider = "test-device",
                ProviderVersion = 1,
                AuthenticationPolicy = "user-verification-required",
                KeyReference = "device-only-reference",
                WrappedKey = new PlatformWrappedKeyV2
                {
                    Algorithm = "test",
                    Ciphertext = new byte[32]
                }
            }
        };

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"otp-harbor-auto-backup-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static AutomaticBackupErrorCode ErrorCode(IEnumerable<FluentResults.IError> errors) =>
        Assert.IsType<AutomaticBackupError>(Assert.Single(errors)).Code;

    private sealed class CapturingVaultReader(IReadOnlyList<Account> accounts) : IVaultSnapshotReader
    {
        public byte[]? EncryptedVault { get; private set; }
        public byte[]? VaultKey { get; private set; }
        public bool WasCalled { get; private set; }

        public Result<IReadOnlyList<Account>> ReadAccounts(
            ReadOnlySpan<byte> encryptedVault,
            ReadOnlySpan<byte> vaultKey)
        {
            WasCalled = true;
            EncryptedVault = encryptedVault.ToArray();
            VaultKey = vaultKey.ToArray();
            return Result.Ok(accounts);
        }
    }
}
