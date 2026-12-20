namespace TOTP.Avalonia.Shared.Presentation;

public static class RankedTextFilter
{
    public static IReadOnlyList<T> Apply<T>(
        IEnumerable<T>? items,
        string? query,
        Func<T, IEnumerable<string?>> searchableTextSelector,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(searchableTextSelector);
        var source = AsReadOnlyList(items);
        var searchText = query?.Trim() ?? string.Empty;
        return searchText.Length == 0
            ? source
            : RankEnumerableFields(source, [searchText], searchableTextSelector, cancellationToken);
    }

    public static IReadOnlyList<T> Apply<T>(
        IEnumerable<T>? items,
        string? query,
        Func<T, int> fieldCountSelector,
        Func<T, int, string?> fieldSelector,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fieldCountSelector);
        ArgumentNullException.ThrowIfNull(fieldSelector);
        var source = AsReadOnlyList(items);
        var searchText = query?.Trim() ?? string.Empty;
        return searchText.Length == 0
            ? source
            : RankIndexedFields(source, [searchText], fieldCountSelector, fieldSelector, cancellationToken);
    }

    public static IReadOnlyList<T> ApplyTerms<T>(
        IEnumerable<T>? items,
        string? query,
        Func<T, IEnumerable<string?>> searchableTextSelector,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(searchableTextSelector);
        var source = AsReadOnlyList(items);
        var terms = SplitTerms(query);
        return terms.Length == 0
            ? source
            : RankEnumerableFields(source, terms, searchableTextSelector, cancellationToken);
    }

    public static IReadOnlyList<T> ApplyTerms<T>(
        IEnumerable<T>? items,
        string? query,
        Func<T, int> fieldCountSelector,
        Func<T, int, string?> fieldSelector,
        CancellationToken cancellationToken = default) =>
        ApplyTermsByFieldPriority(items, query, fieldCountSelector, fieldSelector, 0, cancellationToken);

    /// <summary>
    /// Requires every term to match, then ranks by the first matching priority field and its match quality.
    /// Fields after the priority fields share a fallback tier.
    /// </summary>
    public static IReadOnlyList<T> ApplyTermsByFieldPriority<T>(
        IEnumerable<T>? items,
        string? query,
        Func<T, int> fieldCountSelector,
        Func<T, int, string?> fieldSelector,
        int prioritizedFieldCount,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fieldCountSelector);
        ArgumentNullException.ThrowIfNull(fieldSelector);
        ArgumentOutOfRangeException.ThrowIfNegative(prioritizedFieldCount);
        var source = AsReadOnlyList(items);
        var terms = SplitTerms(query);
        return terms.Length == 0
            ? source
            : RankIndexedFields(source, terms, fieldCountSelector, fieldSelector, cancellationToken, prioritizedFieldCount);
    }

    private static IReadOnlyList<T> RankEnumerableFields<T>(
        IReadOnlyList<T> source,
        IReadOnlyList<string> terms,
        Func<T, IEnumerable<string?>> searchableTextSelector,
        CancellationToken cancellationToken)
    {
        var itemBuckets = new int[source.Count];
        var termRanks = new MatchRank[terms.Count];
        var counts = new int[3];
        for (var itemIndex = 0; itemIndex < source.Count; itemIndex++)
        {
            if ((itemIndex & 63) == 0) cancellationToken.ThrowIfCancellationRequested();
            Array.Clear(termRanks);
            foreach (var value in searchableTextSelector(source[itemIndex]))
                RankValueForTerms(value, terms, termRanks);
            StoreItemBucket(itemBuckets, itemIndex, termRanks, counts);
        }

        return MaterializeRanked(source, itemBuckets, counts);
    }

    private static IReadOnlyList<T> RankIndexedFields<T>(
        IReadOnlyList<T> source,
        IReadOnlyList<string> terms,
        Func<T, int> fieldCountSelector,
        Func<T, int, string?> fieldSelector,
        CancellationToken cancellationToken,
        int prioritizedFieldCount = 0)
    {
        var itemBuckets = new int[source.Count];
        var termRanks = new MatchRank[terms.Count];
        var counts = new int[(prioritizedFieldCount + 1) * (int)MatchRank.Exact];
        for (var itemIndex = 0; itemIndex < source.Count; itemIndex++)
        {
            if ((itemIndex & 63) == 0) cancellationToken.ThrowIfCancellationRequested();
            Array.Clear(termRanks);
            var item = source[itemIndex];
            var fieldCount = Math.Max(0, fieldCountSelector(item));
            var priority = prioritizedFieldCount;
            var priorityRank = MatchRank.None;
            for (var fieldIndex = 0; fieldIndex < fieldCount; fieldIndex++)
            {
                var fieldRank = RankValueForTerms(fieldSelector(item, fieldIndex), terms, termRanks);
                if (fieldIndex < priority && fieldRank != MatchRank.None)
                {
                    priority = fieldIndex;
                    priorityRank = fieldRank;
                }
            }
            StoreItemBucket(itemBuckets, itemIndex, termRanks, counts, priority, priorityRank);
        }

        return MaterializeRanked(source, itemBuckets, counts);
    }

    private static MatchRank RankValueForTerms(
        string? value,
        IReadOnlyList<string> terms,
        MatchRank[] termRanks)
    {
        if (string.IsNullOrEmpty(value)) return MatchRank.None;
        var fieldRank = MatchRank.None;
        for (var index = 0; index < terms.Count; index++)
        {
            if (termRanks[index] == MatchRank.Exact) continue;
            var rank = RankValue(value, terms[index]);
            if (rank > termRanks[index]) termRanks[index] = rank;
            if (rank > fieldRank) fieldRank = rank;
        }
        return fieldRank;
    }

    private static void StoreItemBucket(
        int[] itemBuckets,
        int itemIndex,
        IReadOnlyList<MatchRank> termRanks,
        int[] counts,
        int priority = 0,
        MatchRank priorityRank = MatchRank.None)
    {
        var itemRank = MatchRank.Exact;
        for (var termIndex = 0; termIndex < termRanks.Count; termIndex++)
        {
            if (termRanks[termIndex] == MatchRank.None)
                return;

            if (termRanks[termIndex] < itemRank) itemRank = termRanks[termIndex];
        }

        var rank = priorityRank == MatchRank.None ? itemRank : priorityRank;
        var bucketIndex = priority * (int)MatchRank.Exact + (int)MatchRank.Exact - (int)rank;
        counts[bucketIndex]++;
        itemBuckets[itemIndex] = bucketIndex + 1;
    }

    private static IReadOnlyList<T> MaterializeRanked<T>(
        IReadOnlyList<T> source,
        IReadOnlyList<int> itemBuckets,
        IReadOnlyList<int> counts)
    {
        var resultLength = 0;
        var offsets = new int[counts.Count];
        for (var bucketIndex = 0; bucketIndex < counts.Count; bucketIndex++)
        {
            offsets[bucketIndex] = resultLength;
            resultLength += counts[bucketIndex];
        }

        var result = new T[resultLength];
        for (var index = 0; index < source.Count; index++)
        {
            var bucket = itemBuckets[index];
            if (bucket > 0)
                result[offsets[bucket - 1]++] = source[index];
        }

        return result;
    }

    private static MatchRank RankValue(string value, string query)
    {
        if (string.Equals(value, query, StringComparison.CurrentCultureIgnoreCase))
            return MatchRank.Exact;
        if (value.StartsWith(query, StringComparison.CurrentCultureIgnoreCase))
            return MatchRank.Prefix;
        return value.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            ? MatchRank.Partial
            : MatchRank.None;
    }

    private static IReadOnlyList<T> AsReadOnlyList<T>(IEnumerable<T>? items) => items switch
    {
        null => Array.Empty<T>(),
        IReadOnlyList<T> list => list,
        _ => items.ToArray()
    };

    private static string[] SplitTerms(string? query) => (query ?? string.Empty).Split(
        (char[]?)null,
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private enum MatchRank : byte
    {
        None,
        Partial,
        Prefix,
        Exact
    }
}
