using TOTP.Avalonia.Android;

namespace TOTP.Tests.Avalonia.Mobile;

public sealed class NativeTextSizingTests
{
    [Theory]
    [InlineData(296)]
    [InlineData(320)]
    [InlineData(360)]
    [InlineData(390)]
    [InlineData(430)]
    public void EightDigitColumn_FitsGroupedCodeAtReadableMinimumAndLargeFontScale(float viewport)
    {
        var minimumPixels = NativeTextSizing.ResolvePixels(18, 1, 1.5f, viewport, 344);
        // Eight monospace digits and the thin grouping space.
        var measured = minimumPixels * (8 * 0.65f + 0.2f);
        var (codeWidth, _, _, _) = NativeTextSizing.AccountRowColumns(viewport, viewport - 12, measured);
        Assert.InRange(codeWidth - measured, 4f, 5f);
    }

    [Theory]
    [InlineData(304)]
    [InlineData(336)]
    [InlineData(351)]
    [InlineData(406)]
    public void AccountRow_UsesDistinctSideBySideTargetsAtPhoneWidths(float rowWidth)
    {
        var codeRight = rowWidth - 12;
        var (codeWidth, favoriteLeft, countdownCenter, stackCountdown) =
            NativeTextSizing.AccountRowColumns(rowWidth, codeRight, 97f);

        Assert.False(stackCountdown);
        Assert.True(favoriteLeft > 66);
        Assert.True(favoriteLeft + NativeTextSizing.AccountFavoriteWidthDp
            < countdownCenter - NativeTextSizing.AccountCountdownRadiusDp);
        Assert.True(countdownCenter + NativeTextSizing.AccountCountdownRadiusDp < codeRight - codeWidth);
    }

    [Fact]
    public void AccountRow_GivesExtraWidthToIssuerWhileKeepingControlsAlignedWithCode()
    {
        var phone = NativeTextSizing.AccountRowColumns(351, 339, 97f);
        var wide = NativeTextSizing.AccountRowColumns(406, 394, 97f);

        Assert.True(phone.FavoriteLeft - 70f >= 80f);
        Assert.Equal(phone.CodeWidth, wide.CodeWidth);
        Assert.Equal(55f, wide.FavoriteLeft - phone.FavoriteLeft);
        Assert.Equal(55f, wide.CountdownCenter - phone.CountdownCenter);
    }

    [Theory]
    [InlineData(true, 12f)]
    [InlineData(false, 18f)]
    public void AccountRow_UsesTheSpaceBetweenTheLabelsAndTheVisibleStar(bool stacked, float additionalWidth)
    {
        var labelRight = NativeTextSizing.AccountLabelRightOffsetDp(stacked);
        var starLeft = NativeTextSizing.AccountFavoriteCenterOffsetDp(stacked) - NativeTextSizing.AccountFavoriteRadiusDp;

        Assert.Equal(additionalWidth, labelRight + 4f);
        Assert.Equal(4f, starLeft - labelRight);
    }

    [Theory]
    [InlineData(272)]
    [InlineData(320)]
    [InlineData(351)]
    [InlineData(406)]
    public void ExpandedAccountRow_ReservesIndependentSpaceForLabelsCountdownFavoriteAndBothCodes(float width)
    {
        var (favoriteLeft, countdownCenter, labelRight) = NativeTextSizing.ExpandedAccountHeaderColumns(width - 2f);
        Assert.True(labelRight - 48f >= 132f);
        Assert.True(labelRight < countdownCenter - NativeTextSizing.AccountCountdownRadiusDp);
        Assert.Equal(favoriteLeft, countdownCenter + NativeTextSizing.AccountCountdownRadiusDp);
        Assert.Equal(width - 2f, favoriteLeft + NativeTextSizing.AccountFavoriteWidthDp);

        var availableForCodes = width - 28f;
        var nextTokenWidth = NativeTextSizing.ExpandedNextTokenWidthDp(availableForCodes);
        Assert.True(nextTokenWidth >= 96f);
        Assert.True(availableForCodes - nextTokenWidth - 8f >= 128f);
    }

    [Fact]
    public void AccountRow_StacksCountdownUnderFavoriteOnVeryNarrowRows()
    {
        var (_, favoriteLeft, countdownCenter, stackCountdown) = NativeTextSizing.AccountRowColumns(296, 284, 97f);

        Assert.True(stackCountdown);
        Assert.Equal(favoriteLeft + NativeTextSizing.AccountFavoriteWidthDp / 2f, countdownCenter);
    }

    [Fact]
    public void ResolvePixels_DefaultFontAndReferenceWidth_PreservesRequestedSize()
    {
        var result = NativeTextSizing.ResolvePixels(17, 3, 1, 344, 344);

        Assert.Equal(51, result);
    }

    [Fact]
    public void ResolvePixels_LargeSystemFont_IsBoundedForDenseRows()
    {
        var result = NativeTextSizing.ResolvePixels(17, 3, 1.5f, 344, 344);

        Assert.Equal(17 * 3 * NativeTextSizing.MaximumDenseFontScale, result, 3);
    }

    [Fact]
    public void ResolvePixels_CompactViewport_ReducesSizeWithinReadableLimit()
    {
        var result = NativeTextSizing.ResolvePixels(17, 3, 1, 280, 344);

        Assert.Equal(17 * 3 * NativeTextSizing.MinimumViewportScale, result, 3);
    }

    [Fact]
    public void FitPixels_TextWiderThanItsRegion_ScalesItToAvailableWidth()
    {
        var result = NativeTextSizing.FitPixels(72, 144, 108, 36);

        Assert.Equal(54, result);
    }

    [Fact]
    public void FitPixels_ExtremeWidthPressure_PreservesMinimumSize()
    {
        var result = NativeTextSizing.FitPixels(72, 288, 24, 36);

        Assert.Equal(36, result);
    }
}
