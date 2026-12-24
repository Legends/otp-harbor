<#
.SYNOPSIS
Generates the additional desktop language-flag PNG assets.

.DESCRIPTION
Draws the reviewed French, Spanish, and Simplified Chinese language indicators with System.Drawing and writes them only to the shared flag asset directory.
#>
[CmdletBinding()]
param(
    [string]$OutputDirectory = 'OtpHarbor.UI.Avalonia.Shared/Assets/flags'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$resolvedOutput = (Resolve-Path -LiteralPath (Join-Path $repositoryRoot $OutputDirectory)).Path
$expectedOutput = (Resolve-Path -LiteralPath (
    Join-Path $repositoryRoot 'OtpHarbor.UI.Avalonia.Shared/Assets/flags')).Path
if (-not $resolvedOutput.Equals($expectedOutput, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Language flags may only be generated in the reviewed desktop flag directory.'
}

Add-Type -AssemblyName System.Drawing

function New-FlagBitmap {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][scriptblock]$Draw
    )

    $bitmap = [Drawing.Bitmap]::new(60, 40, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.CompositingQuality = [Drawing.Drawing2D.CompositingQuality]::HighQuality
            $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            & $Draw $graphics
        }
        finally {
            $graphics.Dispose()
        }
        $bitmap.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $bitmap.Dispose()
    }
}

New-FlagBitmap -Path (Join-Path $resolvedOutput 'fr.png') -Draw {
    param($graphics)
    $graphics.Clear([Drawing.Color]::White)
    $graphics.FillRectangle([Drawing.Brushes]::Navy, 0, 0, 20, 40)
    $graphics.FillRectangle([Drawing.Brushes]::Red, 40, 0, 20, 40)
}

New-FlagBitmap -Path (Join-Path $resolvedOutput 'es.png') -Draw {
    param($graphics)
    $red = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#AA151B'))
    $yellow = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#F1BF00'))
    try {
        $graphics.FillRectangle($red, 0, 0, 60, 10)
        $graphics.FillRectangle($yellow, 0, 10, 60, 20)
        $graphics.FillRectangle($red, 0, 30, 60, 10)
    }
    finally {
        $red.Dispose()
        $yellow.Dispose()
    }
}

function New-StarPoints([double]$X, [double]$Y, [double]$Radius, [double]$Angle) {
    $innerRadius = $Radius * 0.381966
    foreach ($point in 0..9) {
        $distance = if ($point % 2 -eq 0) { $Radius } else { $innerRadius }
        $direction = $Angle + $point * [Math]::PI / 5
        [Drawing.PointF]::new(
            $X + $distance * [Math]::Cos($direction),
            $Y + $distance * [Math]::Sin($direction))
    }
}

New-FlagBitmap -Path (Join-Path $resolvedOutput 'zh-cn.png') -Draw {
    param($graphics)
    $graphics.Clear([Drawing.ColorTranslator]::FromHtml('#DE2910'))
    $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $yellow = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#FFDE00'))
    try {
        $graphics.FillPolygon($yellow, [Drawing.PointF[]]@(New-StarPoints 10 10 6 (-[Math]::PI / 2)))
        $centers = @(@(20, 4), @(24, 8), @(24, 14), @(20, 18))
        foreach ($center in $centers) {
            $x, $y = $center
            $angle = [Math]::Atan2(10 - $y, 10 - $x)
            $graphics.FillPolygon($yellow, [Drawing.PointF[]]@(New-StarPoints $x $y 2 $angle))
        }
    }
    finally {
        $yellow.Dispose()
    }
}

Write-Output 'Generated reviewed French, Spanish, and Simplified Chinese language indicators.'
