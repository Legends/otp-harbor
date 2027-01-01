using FluentResults;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TOTP.Core.Models;
using TOTP.Core.Security;
using TOTP.Core.Services.Interfaces;
using TOTP.Core.Services.Models;
using TOTP.Core.Validation;

namespace TOTP.Infrastructure.Services;

public sealed class AccountImportService(IAccountManager accountManager,
    ILogger<AccountImportService>? logger = null, AuthorizationState? authorization = null) : IAccountImportService
{
    private readonly ILogger<AccountImportService> _logger = logger ?? NullLogger<AccountImportService>.Instance;
    private const int MaximumImportAccounts = 10_000;

    public Task<Result<AccountImportPreview>> PreviewNewVaultRestoreAsync(
        IReadOnlyList<Account> importedAccounts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(importedAccounts);
        return Task.Run(() =>
        {
            if (!TryValidate(importedAccounts, out var validated))
                return Result.Fail<AccountImportPreview>("The backup accounts are invalid.");

            var review = ReviewNewVaultBackup(validated, cancellationToken);
            return Result.Ok(new AccountImportPreview(validated.Count, review.Targets.Count, ImportConflictStrategy.SkipExisting)
            {
                Entries = review.Entries,
                NewCount = validated.Count - review.Targets.Count,
                InputDuplicateCount = review.Targets.Count,
                UnchangedCount = review.Targets.Count - review.ChangedConflicts.Count,
                ChangedConflicts = review.ChangedConflicts
            });
        }, cancellationToken);
    }

    public Task<Result<NewVaultRestorePlan>> PrepareNewVaultRestoreAsync(
        IReadOnlyList<Account> importedAccounts, AccountImportResolution resolution, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(importedAccounts);
        ArgumentNullException.ThrowIfNull(resolution);
        return Task.Run(() =>
        {
            if (!TryValidate(importedAccounts, out var validated))
                return Result.Fail<NewVaultRestorePlan>("The backup accounts are invalid.");

            var review = ReviewNewVaultBackup(validated, cancellationToken);
            if (!TryValidateResolution(review.ChangedConflicts, resolution, out var decisions)
                || decisions.Values.Contains(AccountImportConflictAction.KeepBoth))
                return Result.Fail<NewVaultRestorePlan>("The backup review choices are invalid.");

            var selected = validated.Where((_, index) => !review.Targets.ContainsKey(index)).ToDictionary(account => account.ID);
            foreach (var decision in decisions.OrderBy(decision => decision.Key))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (decision.Value != AccountImportConflictAction.Replace) continue;
                var target = review.Targets[decision.Key];
                var incoming = validated[decision.Key];
                selected[target] = new Account(target, incoming.Issuer, incoming.Secret, incoming.AccountName, incoming.PeriodSeconds,
                    isFavorite: incoming.IsFavorite, groups: incoming.Groups, algorithm: incoming.Algorithm, digits: incoming.Digits);
            }

            if (selected.Values.Select(account => (account.Issuer.ToUpperInvariant(), account.AccountName?.ToUpperInvariant() ?? string.Empty))
                .Distinct().Count() != selected.Count)
                return Result.Fail<NewVaultRestorePlan>("The selected backup entries have conflicting account names.");

            return Result.Ok(new NewVaultRestorePlan(selected.Values.ToArray(),
                review.Targets.Count - review.ChangedConflicts.Count, review.ChangedConflicts.Count));
        }, cancellationToken);
    }

    private static NewVaultReview ReviewNewVaultBackup(IReadOnlyList<Account> accounts, CancellationToken cancellationToken)
    {
        var review = new NewVaultReview();
        BuildImportPlan(accounts, [], ImportConflictStrategy.SkipExisting, null,
            profileAuthoritative: true, cancellationToken, newVaultReview: review);
        return review;
    }

    private sealed class NewVaultReview
    {
        public List<AccountImportEntryPreview> Entries { get; } = [];
        public List<AccountImportConflict> ChangedConflicts { get; } = [];
        public Dictionary<int, Guid> Targets { get; } = [];
    }

    public async Task<Result<AccountImportOutcome>> ImportAsync(
        IReadOnlyList<Account> importedAccounts,
        ImportConflictStrategy conflictStrategy,
        Func<AccountImportPreview, CancellationToken, Task<bool>> confirmAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(importedAccounts);
        ArgumentNullException.ThrowIfNull(confirmAsync);

        return await ImportCoreAsync(
            importedAccounts,
            conflictStrategy,
            confirmAsync,
            null,
            profileAuthoritative: false,
            cancellationToken);
    }

    public async Task<Result<AccountImportOutcome>> ImportWithConflictResolutionAsync(
        IReadOnlyList<Account> importedAccounts,
        Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> resolveAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(importedAccounts);
        ArgumentNullException.ThrowIfNull(resolveAsync);

        return await ImportCoreAsync(
            importedAccounts,
            null,
            null,
            resolveAsync,
            profileAuthoritative: false,
            cancellationToken);
    }

    public async Task<Result<AccountImportOutcome>> RestoreBackupAsync(
        IReadOnlyList<Account> importedAccounts,
        ImportConflictStrategy conflictStrategy,
        Func<AccountImportPreview, CancellationToken, Task<bool>> confirmAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(importedAccounts);
        ArgumentNullException.ThrowIfNull(confirmAsync);

        return await ImportCoreAsync(
            importedAccounts,
            conflictStrategy,
            confirmAsync,
            null,
            profileAuthoritative: true,
            cancellationToken);
    }

    public async Task<Result<AccountImportOutcome>> RestoreBackupWithConflictResolutionAsync(
        IReadOnlyList<Account> importedAccounts,
        Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>> resolveAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(importedAccounts);
        ArgumentNullException.ThrowIfNull(resolveAsync);

        return await ImportCoreAsync(
            importedAccounts,
            null,
            null,
            resolveAsync,
            profileAuthoritative: true,
            cancellationToken);
    }

    private async Task<Result<AccountImportOutcome>> ImportCoreAsync(
        IReadOnlyList<Account> importedAccounts,
        ImportConflictStrategy? requestedStrategy,
        Func<AccountImportPreview, CancellationToken, Task<bool>>? confirmAsync,
        Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>? resolveAsync,
        bool profileAuthoritative,
        CancellationToken cancellationToken)
    {
        if (authorization is { IsConfigured: false } or { IsUnlocked: false })
            return Result.Fail<AccountImportOutcome>("An unlocked vault is required for account import.");

        _logger.LogDebug("Account import started. Incoming count: {IncomingCount}; backup restore: {IsBackupRestore}.",
            importedAccounts.Count, profileAuthoritative);
        Result<AccountImportOutcome> result;
        try
        {
            result = await ExecuteImportAsync(importedAccounts, requestedStrategy, confirmAsync,
                resolveAsync, profileAuthoritative, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogDebug("Account import cancelled.");
            throw;
        }
        if (result.IsFailed)
            _logger.LogError("Account import failed safely.");
        else
        {
            var outcome = result.Value;
            var level = outcome.Status switch
            {
                AccountImportStatus.Completed => LogLevel.Information,
                AccountImportStatus.Cancelled => LogLevel.Debug,
                _ => LogLevel.Warning
            };
            _logger.Log(level, "Account import finished. Status: {Status}; added: {Added}; replaced: {Replaced}; skipped: {Skipped}.",
                outcome.Status, outcome.Added, outcome.Replaced, outcome.Skipped);
        }
        return result;
    }

    private async Task<Result<AccountImportOutcome>> ExecuteImportAsync(
        IReadOnlyList<Account> importedAccounts,
        ImportConflictStrategy? requestedStrategy,
        Func<AccountImportPreview, CancellationToken, Task<bool>>? confirmAsync,
        Func<AccountImportPreview, CancellationToken, Task<AccountImportResolution?>>? resolveAsync,
        bool profileAuthoritative,
        CancellationToken cancellationToken)
    {

        try
        {
            if (!TryValidate(importedAccounts, out var validated))
                return Result.Ok(new AccountImportOutcome(AccountImportStatus.InvalidTargets));
            _logger.LogTrace("Account import validation completed. Valid account count: {AccountCount}.", validated.Count);

            var currentResult = await accountManager.ReadImportSnapshotAsync();
            if (currentResult.IsFailed)
                return Result.Ok(new AccountImportOutcome(AccountImportStatus.ExistingAccountsUnavailable));

            if (currentResult.Value.History is { } history)
            {
                var deleted = history.Records.Where(record => record.Deleted).Select(record => record.Id).ToHashSet();
                if (validated.Any(account => deleted.Contains(account.ID)))
                    return Result.Ok(new AccountImportOutcome(AccountImportStatus.InvalidTargets));
            }

            var externalReview = requestedStrategy is null && !profileAuthoritative;
            var matches = await Task.Run(() =>
            {
                var candidates = currentResult.Value.Accounts.ToList();
                var values = new List<(int ImportIndex, Account Incoming, Account? Existing)>();
                for (var index = 0; index < validated.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var incoming = validated[index];
                    values.Add((index, incoming, FindMatch(incoming, candidates, externalReview)));
                    if (externalReview) candidates.Add(incoming);
                }
                return values;
            }, cancellationToken);
            var incomingIndexes = new Dictionary<Account, int>(ReferenceEqualityComparer.Instance);
            for (var index = 0; index < validated.Count; index++) incomingIndexes.Add(validated[index], index);
            var unchanged = matches.Count(value =>
                value.Existing is not null
                && SamePayload(value.Existing, value.Incoming, profileAuthoritative));
            var changedConflicts = matches
                .Where(value => value.Existing is not null
                    && !SamePayload(value.Existing, value.Incoming, profileAuthoritative))
                .Select(value => CreateConflict(value.ImportIndex, value.Existing!, value.Incoming, profileAuthoritative))
                .ToList();
            var newCount = validated.Count - unchanged - changedConflicts.Count;
            var inputIds = new HashSet<Guid>();
            var inputIdentities = new HashSet<(string Issuer, string Account)>();
            var inputDuplicateCount = 0;
            foreach (var match in matches)
            {
                var identity = (match.Incoming.Issuer.ToUpperInvariant(), (match.Incoming.AccountName ?? string.Empty).ToUpperInvariant());
                var duplicateId = !inputIds.Add(match.Incoming.ID);
                var duplicateIdentity = !inputIdentities.Add(identity);
                if ((!externalReview && duplicateId) || duplicateIdentity)
                {
                    inputDuplicateCount++;
                }
            }
            if (inputDuplicateCount > 0 && !externalReview)
                newCount = (await Task.Run(() => BuildImportPlan(validated, currentResult.Value.Accounts,
                    requestedStrategy ?? ImportConflictStrategy.SkipExisting, null, profileAuthoritative, cancellationToken),
                    cancellationToken)).Added;
            var conflicts = unchanged + changedConflicts.Count;
            if (requestedStrategy == ImportConflictStrategy.SkipExisting
                && conflicts == validated.Count)
            {
                return Result.Ok(new AccountImportOutcome(
                    AccountImportStatus.Completed,
                    Skipped: validated.Count) { Unchanged = unchanged, SkippedExistingConflicts = changedConflicts.Count });
            }

            var preview = new AccountImportPreview(
                validated.Count,
                conflicts,
                requestedStrategy ?? ImportConflictStrategy.SkipExisting)
            {
                NewCount = newCount,
                InputDuplicateCount = inputDuplicateCount,
                Entries = matches.Select(match => PreviewEntry(match.Incoming) with
                {
                    ImportIndex = match.ImportIndex,
                    Existing = match.Existing is null ? null : PreviewEntry(match.Existing),
                    ExistingIsFromExport = match.Existing is not null && incomingIndexes.ContainsKey(match.Existing)
                }).ToArray(),
                UnchangedCount = unchanged,
                ChangedConflicts = changedConflicts
            };
            ImportConflictStrategy conflictStrategy;
            IReadOnlyDictionary<int, AccountImportConflictAction>? perAccountResolution = null;
            if (requestedStrategy.HasValue)
            {
                if (!IsSupportedStrategy(requestedStrategy.Value))
                    return Result.Fail<AccountImportOutcome>("The import conflict strategy is invalid.");

                var confirmed = await confirmAsync!(preview, cancellationToken);
                if (!confirmed)
                    return Result.Ok(new AccountImportOutcome(AccountImportStatus.Cancelled));

                conflictStrategy = requestedStrategy.Value;
            }
            else
            {
                var resolution = await resolveAsync!(preview, cancellationToken);
                if (resolution is null)
                    return Result.Ok(new AccountImportOutcome(AccountImportStatus.Cancelled));
                if (!TryValidateResolution(changedConflicts, resolution, out perAccountResolution)
                    || profileAuthoritative && perAccountResolution.Values.Contains(AccountImportConflictAction.KeepBoth))
                    return Result.Fail<AccountImportOutcome>("The import conflict resolution is invalid.");

                conflictStrategy = ImportConflictStrategy.SkipExisting;
            }

            if (conflictStrategy == ImportConflictStrategy.SkipExisting
                && newCount == 0
                && (perAccountResolution is null
                    || perAccountResolution.Values.All(value =>
                        value == AccountImportConflictAction.Skip)))
            {
                return Result.Ok(new AccountImportOutcome(
                    AccountImportStatus.Completed,
                    Skipped: validated.Count)
                {
                    Unchanged = unchanged,
                    SkippedExistingConflicts = perAccountResolution is null ? changedConflicts.Count : 0,
                    SkippedByReview = perAccountResolution?.Count ?? 0
                });
            }

            cancellationToken.ThrowIfCancellationRequested();
            var backup = await accountManager.BackupOtpEntriesStorageFileAsync();
            if (backup.IsFailed)
                return Result.Ok(new AccountImportOutcome(AccountImportStatus.RecoveryBackupFailed));

            IReadOnlyDictionary<int, ReviewedTarget>? reviewedTargets = null;
            if (externalReview)
            {
                reviewedTargets = matches.ToDictionary(match => match.ImportIndex,
                    match => new ReviewedTarget(match.Existing?.ID,
                        match.Existing is not null && incomingIndexes.TryGetValue(match.Existing, out var index) ? index : null));
            }
            return await ApplyAsync(
                validated,
                currentResult.Value,
                conflictStrategy,
                perAccountResolution,
                profileAuthoritative,
                cancellationToken,
                reviewedTargets);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return Result.Fail("The account import workflow failed safely.");
        }
    }

    private async Task<Result<AccountImportOutcome>> ApplyAsync(
        IReadOnlyList<Account> imported,
        AccountVaultSnapshot reviewed,
        ImportConflictStrategy strategy,
        IReadOnlyDictionary<int, AccountImportConflictAction>? perAccountResolution,
        bool profileAuthoritative,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<int, ReviewedTarget>? reviewedTargets = null)
    {
        var plan = await Task.Run(
            () => BuildImportPlan(
                imported,
                reviewed.Accounts,
                strategy,
                perAccountResolution,
                profileAuthoritative,
                cancellationToken,
                reviewedTargets),
            cancellationToken).ConfigureAwait(false);

        var outcome = new AccountImportOutcome(AccountImportStatus.Completed, plan.Added, plan.Replaced, plan.Skipped)
        {
            KeptBoth = plan.KeptBoth,
            Unchanged = plan.Unchanged,
            SkippedDuplicateEntries = plan.SkippedDuplicateEntries,
            SkippedExistingConflicts = plan.SkippedExistingConflicts,
            SkippedByReview = plan.SkippedByReview
        };
        if (plan.Added == 0 && plan.Replaced == 0) return Result.Ok(outcome);

        var committed = await accountManager.CommitReviewedImportAsync(reviewed, plan.Accounts).ConfigureAwait(false);
        return committed.IsSuccess
            ? Result.Ok(outcome)
            : Result.Fail<AccountImportOutcome>(committed.Errors);
    }

    private static ImportPlan BuildImportPlan(
        IReadOnlyList<Account> imported,
        IReadOnlyList<Account> existing,
        ImportConflictStrategy strategy,
        IReadOnlyDictionary<int, AccountImportConflictAction>? perAccountResolution,
        bool profileAuthoritative,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<int, ReviewedTarget>? reviewedTargets = null,
        NewVaultReview? newVaultReview = null)
    {
        var working = existing.ToList();
        var resolvedTargets = new Dictionary<int, Account>();
        var writtenIds = new HashSet<Guid>();
        var addedCount = 0;
        var replacedCount = 0;
        var skippedCount = 0;
        var keptBothCount = 0;
        var unchangedCount = 0;
        var skippedDuplicateEntries = 0;
        var skippedExistingConflicts = 0;
        var skippedByReview = 0;
        for (var importIndex = 0; importIndex < imported.Count; importIndex++)
        {
            var incoming = imported[importIndex];
            cancellationToken.ThrowIfCancellationRequested();
            Account? match;
            if (reviewedTargets is not null && reviewedTargets.TryGetValue(importIndex, out var target))
            {
                var targetId = target.ImportIndex is { } priorIndex
                    ? resolvedTargets.GetValueOrDefault(priorIndex)?.ID
                    : target.AccountId;
                match = targetId is { } id ? working.FirstOrDefault(account => account.ID == id) : null;
            }
            else match = FindMatch(incoming, working, !profileAuthoritative && perAccountResolution is not null);
            var resolvedAction = perAccountResolution is not null
                && perAccountResolution.TryGetValue(importIndex, out var action)
                    ? action
                    : (AccountImportConflictAction?)null;
            var unchanged = match is not null && SamePayload(match, incoming, profileAuthoritative);
            if (newVaultReview is not null)
            {
                newVaultReview.Entries.Add(PreviewEntry(incoming) with
                {
                    ImportIndex = importIndex,
                    Existing = match is null ? null : PreviewEntry(match),
                    ExistingIsFromExport = match is not null
                });
                if (match is not null)
                {
                    newVaultReview.Targets.Add(importIndex, match.ID);
                    if (!unchanged)
                        newVaultReview.ChangedConflicts.Add(CreateConflict(importIndex, match, incoming, profileAuthoritative));
                }
            }
            if (resolvedAction == AccountImportConflictAction.Skip
                || match is not null && (unchanged
                                      || (resolvedAction is null
                                          && strategy == ImportConflictStrategy.SkipExisting)))
            {
                if (match is not null) resolvedTargets[importIndex] = match;
                if (resolvedAction == AccountImportConflictAction.Skip) skippedByReview++;
                else if (unchanged) unchangedCount++;
                else if (match is not null && writtenIds.Contains(match.ID)) skippedDuplicateEntries++;
                else skippedExistingConflicts++;
                skippedCount++;
                continue;
            }

            if (resolvedAction == AccountImportConflictAction.Replace && match is null)
                throw new InvalidOperationException("The reviewed import target is unavailable.");

            if (match is not null
                && (resolvedAction == AccountImportConflictAction.Replace
                    || strategy == ImportConflictStrategy.ReplaceExisting))
            {
                var replacement = new Account(
                    match.ID,
                    incoming.Issuer,
                    incoming.Secret,
                    incoming.AccountName,
                    incoming.PeriodSeconds,
                    isFavorite: incoming.IsFavorite || match.IsFavorite,
                    groups: ResolveGroups(match, incoming, profileAuthoritative),
                    algorithm: incoming.Algorithm, digits: incoming.Digits);
                working.Remove(match);
                working.Add(replacement);
                writtenIds.Add(replacement.ID);
                resolvedTargets[importIndex] = replacement;
                replacedCount++;
            }
            else
            {
                var identityCollision = match ?? FindMatch(incoming, working, !profileAuthoritative && perAccountResolution is not null);
                var added = identityCollision is null
                    ? new Account(
                        working.Any(value => value.ID == incoming.ID) ? Guid.NewGuid() : incoming.ID,
                        incoming.Issuer,
                        incoming.Secret,
                        incoming.AccountName,
                        incoming.PeriodSeconds,
                        isFavorite: incoming.IsFavorite,
                        groups: incoming.Groups,
                        algorithm: incoming.Algorithm, digits: incoming.Digits)
                    : CreateKeepBoth(incoming, working);
                working.Add(added);
                writtenIds.Add(added.ID);
                resolvedTargets[importIndex] = added;
                addedCount++;
                if (match is not null) keptBothCount++;
            }
        }

        return new ImportPlan(
            working,
            addedCount,
            replacedCount,
            skippedCount,
            keptBothCount,
            unchangedCount,
            skippedDuplicateEntries,
            skippedExistingConflicts,
            skippedByReview);
    }

    private static bool TryValidate(IReadOnlyCollection<Account> imported, out List<Account> validated)
    {
        validated = [];
        if (imported.Count is 0 or > MaximumImportAccounts) return false;

        foreach (var account in imported)
        {
            var issuer = account.Issuer?.Trim();
            var accountName = account.AccountName?.Trim();
            var validGroups = AccountGroupPolicy.TryNormalizeGroups(account.Groups, out var groups);
            if (string.IsNullOrWhiteSpace(issuer)
                || issuer.Length > 256
                || (accountName?.Length ?? 0) > 256
                || !SecretValidation.IsValidBase32Secret(account.Secret)
                || !TotpPeriodPolicy.IsSupported(account.PeriodSeconds)
                || !TotpConfigurationPolicy.IsSupported(account.Algorithm, account.Digits)
                || !validGroups)
            {
                validated.Clear();
                return false;
            }

            validated.Add(new Account(
                account.ID == Guid.Empty ? Guid.NewGuid() : account.ID,
                issuer,
                SecretValidation.NormalizeBase32Secret(account.Secret),
                string.IsNullOrWhiteSpace(accountName) ? null : accountName,
                account.PeriodSeconds,
                isFavorite: account.IsFavorite,
                groups: groups,
                algorithm: account.Algorithm.ToUpperInvariant(), digits: account.Digits));
        }

        return true;
    }

    private static AccountImportEntryPreview PreviewEntry(Account account) =>
        new(account.Issuer, account.AccountName, account.Algorithm, account.Digits, account.PeriodSeconds);

    private static AccountImportConflict CreateConflict(int index, Account existing, Account incoming, bool profileAuthoritative) =>
        new(index, existing.Issuer, existing.AccountName ?? string.Empty, incoming.Issuer, incoming.AccountName ?? string.Empty,
            !SameIssuer(existing, incoming), !SameAccountName(existing, incoming), !SameSecret(existing, incoming),
            existing.PeriodSeconds != incoming.PeriodSeconds, incoming.IsFavorite && !existing.IsFavorite,
            GroupsChanged(existing, incoming, profileAuthoritative), existing.Algorithm != incoming.Algorithm, existing.Digits != incoming.Digits);

    private static Account? FindMatch(Account incoming, IEnumerable<Account> accounts, bool identityOnly = false) =>
        (identityOnly ? null : accounts.FirstOrDefault(account => account.ID == incoming.ID))
        ?? accounts.FirstOrDefault(account =>
            string.Equals(account.Issuer.Trim(), incoming.Issuer.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(
                (account.AccountName ?? string.Empty).Trim(),
                (incoming.AccountName ?? string.Empty).Trim(),
                StringComparison.OrdinalIgnoreCase));

    private static bool SamePayload(
        Account left,
        Account right,
        bool profileAuthoritative) =>
        SameIssuer(left, right)
        && SameAccountName(left, right)
        && SameSecret(left, right)
        && left.Algorithm == right.Algorithm
        && left.Digits == right.Digits
        && left.PeriodSeconds == right.PeriodSeconds
        && (!right.IsFavorite || left.IsFavorite)
        && !GroupsChanged(left, right, profileAuthoritative);

    private static bool GroupsChanged(
        Account left,
        Account right,
        bool profileAuthoritative)
    {
        if (!profileAuthoritative && right.Groups.Count == 0) return false;
        return !left.Groups
            .OrderBy(group => group.Id)
            .SequenceEqual(right.Groups.OrderBy(group => group.Id));
    }

    private static IReadOnlyList<AccountGroup> ResolveGroups(
        Account existing,
        Account incoming,
        bool profileAuthoritative) =>
        profileAuthoritative || incoming.Groups.Count > 0
            ? incoming.Groups
            : existing.Groups;

    private static bool SameIssuer(Account left, Account right) =>
        string.Equals(
            left.Issuer.Trim(),
            right.Issuer.Trim(),
            StringComparison.OrdinalIgnoreCase);

    private static bool SameAccountName(Account left, Account right) =>
        string.Equals(
            (left.AccountName ?? string.Empty).Trim(),
            (right.AccountName ?? string.Empty).Trim(),
            StringComparison.OrdinalIgnoreCase);

    private static bool SameSecret(Account left, Account right) =>
        string.Equals(
            SecretValidation.NormalizeBase32Secret(left.Secret),
            SecretValidation.NormalizeBase32Secret(right.Secret),
            StringComparison.Ordinal);

    private static bool IsSupportedStrategy(ImportConflictStrategy strategy) =>
        strategy is ImportConflictStrategy.SkipExisting
            or ImportConflictStrategy.ReplaceExisting
            or ImportConflictStrategy.KeepBoth;

    private static bool TryValidateResolution(
        IReadOnlyCollection<AccountImportConflict> conflicts,
        AccountImportResolution resolution,
        out IReadOnlyDictionary<int, AccountImportConflictAction> decisions)
    {
        var expectedIndexes = conflicts.Select(value => value.ImportIndex).ToHashSet();
        var resolved = new Dictionary<int, AccountImportConflictAction>();
        foreach (var decision in resolution.Conflicts)
        {
            if (!expectedIndexes.Contains(decision.ImportIndex)
                || !Enum.IsDefined(decision.Action)
                || !resolved.TryAdd(decision.ImportIndex, decision.Action))
            {
                decisions = new Dictionary<int, AccountImportConflictAction>();
                return false;
            }
        }

        if (resolved.Count != expectedIndexes.Count)
        {
            decisions = new Dictionary<int, AccountImportConflictAction>();
            return false;
        }

        decisions = resolved;
        return true;
    }

    private static Account CreateKeepBoth(Account incoming, IReadOnlyCollection<Account> accounts)
    {
        var suffix = 1;
        string issuer;
        do
        {
            issuer = suffix == 1
                ? $"{incoming.Issuer} (imported)"
                : $"{incoming.Issuer} (imported {suffix})";
            suffix++;
        } while (accounts.Any(account =>
            string.Equals(account.Issuer, issuer, StringComparison.OrdinalIgnoreCase)
            && string.Equals(account.AccountName, incoming.AccountName, StringComparison.OrdinalIgnoreCase)));

        return new Account(
            Guid.NewGuid(),
            issuer,
            incoming.Secret,
            incoming.AccountName,
            incoming.PeriodSeconds,
            isFavorite: incoming.IsFavorite,
            groups: incoming.Groups,
            algorithm: incoming.Algorithm, digits: incoming.Digits);
    }

    private sealed record ImportPlan(
        IReadOnlyCollection<Account> Accounts,
        int Added,
        int Replaced,
        int Skipped,
        int KeptBoth,
        int Unchanged,
        int SkippedDuplicateEntries,
        int SkippedExistingConflicts,
        int SkippedByReview);

    private sealed record ReviewedTarget(Guid? AccountId, int? ImportIndex);
}
