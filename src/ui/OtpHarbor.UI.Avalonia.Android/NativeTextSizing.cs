namespace TOTP.Avalonia.Android;

internal static class NativeTextSizing
{
    internal const float MaximumDenseFontScale = 1.15f;
    internal const float MinimumViewportScale = 0.85f;
    internal const float AccountFavoriteWidthDp = 48f;
    internal const float AccountFavoriteRadiusDp = 12f;
    internal const float AccountCountdownRadiusDp = 16f;
    internal const float ExpandedAccountRowHeightDp = 104f;
    internal const float ExpandedAccountHeaderHeightDp = 48f;
    internal const float ExpandedAccountBrandSizeDp = 36f;

    internal static float AccountFavoriteCenterOffsetDp(bool stackCountdown) =>
        AccountFavoriteWidthDp / 2f + (stackCountdown ? 0f : 6f);

    internal static float AccountLabelRightOffsetDp(bool stackCountdown) =>
        AccountFavoriteCenterOffsetDp(stackCountdown) - AccountFavoriteRadiusDp - 4f;

    internal static (float FavoriteLeft, float CountdownCenter, float LabelRight) ExpandedAccountHeaderColumns(float cardRightDp)
    {
        var favoriteLeft = cardRightDp - AccountFavoriteWidthDp;
        var countdownCenter = favoriteLeft - AccountCountdownRadiusDp;
        return (favoriteLeft, countdownCenter, countdownCenter - AccountCountdownRadiusDp - 6f);
    }

    internal static float ExpandedNextTokenWidthDp(float availableWidthDp) => Math.Min(112f, availableWidthDp * 0.42f);

    internal static (float CodeWidth, float FavoriteLeft, float CountdownCenter, bool StackCountdown) AccountRowColumns(
        float rowWidthDp, float codeRightDp, float eightDigitCodeWidthDp)
    {
        // Keep a shared column for mixed code lengths without growing it with the viewport.
        var codeWidth = MathF.Ceiling(eightDigitCodeWidthDp) + 4f;
        var codeLeft = codeRightDp - codeWidth;
        if (rowWidthDp < 304f)
        {
            var stackedFavoriteLeft = codeLeft - 4f - AccountFavoriteWidthDp;
            return (codeWidth, stackedFavoriteLeft, stackedFavoriteLeft + AccountFavoriteWidthDp / 2f, true);
        }

        var countdownCenter = codeLeft - 4f - AccountCountdownRadiusDp;
        var favoriteLeft = countdownCenter - AccountCountdownRadiusDp - 2f - AccountFavoriteWidthDp;
        return (codeWidth, favoriteLeft, countdownCenter, false);
    }

    internal static float ResolvePixels(
        float textSp,
        float density,
        float fontScale,
        float viewportWidthDp,
        float referenceWidthDp)
    {
        if (textSp <= 0 || density <= 0) return 0;

        var effectiveFontScale = Math.Clamp(fontScale, 0.5f, MaximumDenseFontScale);
        var viewportScale = referenceWidthDp <= 0
            ? 1f
            : Math.Clamp(viewportWidthDp / referenceWidthDp, MinimumViewportScale, 1f);
        return textSp * density * effectiveFontScale * viewportScale;
    }

    internal static float FitPixels(
        float preferredPixels,
        float measuredWidth,
        float availableWidth,
        float minimumPixels)
    {
        if (preferredPixels <= 0 || availableWidth <= 0) return Math.Max(0, minimumPixels);
        if (measuredWidth <= availableWidth || measuredWidth <= 0) return preferredPixels;

        return Math.Clamp(
            preferredPixels * availableWidth / measuredWidth,
            Math.Min(minimumPixels, preferredPixels),
            preferredPixels);
    }
}
