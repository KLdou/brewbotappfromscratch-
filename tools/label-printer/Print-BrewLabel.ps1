<#
.SYNOPSIS
    Renders and prints ICEMAN BREWING thermal beer labels from Label.jpg (58x40 mm @ 203 DPI by default).
.DESCRIPTION
    Supports both an interactive WinForms GUI (-Gui or no action flags) and a headless CLI mode
    (-PreviewPath and/or -Print) for scripting and future Telegram bot integration.
#>
[CmdletBinding()]
param(
    [string]$Name = "",
    [string]$Style = "",
    [string]$Abv = "",
    [string]$Ibu = "",
    [string]$Og = "",
    [string]$Fg = "",
    [string]$Date = (Get-Date -Format 'dd.MM.yyyy'),
    [string]$Volume = "0.5",
    [string]$BatchNumber = "",
    [int]$Copies = 1,
    [string]$PrinterName = "Etiketki IP-802",
    [int]$Threshold = 165,
    [double]$OffsetXMm = 2.0,
    [double]$OffsetYMm = 0.0,
    [double]$LabelWidthMm = 58.0,
    [double]$LabelHeightMm = 40.0,
    [int]$Dpi = 203,
    [string]$TemplatePath = "",
    [string]$PreviewPath = "",
    [switch]$Print,
    [switch]$Gui
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

if (-not ('BrewLabelBinarizer' -as [type])) {
    Add-Type -ReferencedAssemblies 'System.Drawing' -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class BrewLabelBinarizer
{
    public static void BinarizeInPlace(Bitmap bmp, int threshold)
    {
        if (bmp == null) throw new ArgumentNullException("bmp");
        if (threshold < 1) threshold = 1;
        if (threshold > 254) threshold = 254;

        Rectangle rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int byteCount = Math.Abs(data.Stride) * bmp.Height;
            byte[] buffer = new byte[byteCount];
            Marshal.Copy(data.Scan0, buffer, 0, byteCount);

            int width = bmp.Width;
            int height = bmp.Height;
            int stride = data.Stride;

            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * stride;
                for (int x = 0; x < width; x++)
                {
                    int i = rowOffset + (x * 4);
                    byte b = buffer[i];
                    byte g = buffer[i + 1];
                    byte r = buffer[i + 2];
                    int lum = (int)(0.299 * r + 0.587 * g + 0.114 * b);
                    byte v = (lum < threshold) ? (byte)0 : (byte)255;
                    buffer[i] = v;
                    buffer[i + 1] = v;
                    buffer[i + 2] = v;
                    buffer[i + 3] = 255;
                }
            }

            Marshal.Copy(buffer, 0, data.Scan0, byteCount);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }

    public static Bitmap ScaleNearest(Bitmap src, int width, int height)
    {
        Bitmap dst = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(dst))
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;
            g.DrawImage(src, new Rectangle(0, 0, width, height), new Rectangle(0, 0, src.Width, src.Height), GraphicsUnit.Pixel);
        }
        return dst;
    }

    public static void CompositeBlackPixels(Bitmap target, Bitmap overlay)
    {
        if (target == null) throw new ArgumentNullException("target");
        if (overlay == null) throw new ArgumentNullException("overlay");
        if (target.Width != overlay.Width || target.Height != overlay.Height)
            throw new ArgumentException("Target and overlay dimensions must match.");

        Rectangle rect = new Rectangle(0, 0, target.Width, target.Height);
        BitmapData tData = target.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        BitmapData oData = overlay.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int byteCount = Math.Abs(tData.Stride) * target.Height;
            byte[] tBuf = new byte[byteCount];
            byte[] oBuf = new byte[byteCount];
            Marshal.Copy(tData.Scan0, tBuf, 0, byteCount);
            Marshal.Copy(oData.Scan0, oBuf, 0, byteCount);

            int width = target.Width;
            int height = target.Height;
            int stride = tData.Stride;

            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * stride;
                for (int x = 0; x < width; x++)
                {
                    int i = rowOffset + (x * 4);
                    if (oBuf[i + 2] < 128)
                    {
                        tBuf[i] = 0;
                        tBuf[i + 1] = 0;
                        tBuf[i + 2] = 0;
                        tBuf[i + 3] = 255;
                    }
                }
            }

            Marshal.Copy(tBuf, 0, tData.Scan0, byteCount);
        }
        finally
        {
            overlay.UnlockBits(oData);
            target.UnlockBits(tData);
        }
    }
}
'@
}

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if ([string]::IsNullOrWhiteSpace($TemplatePath)) {
    $TemplatePath = Join-Path $RepoRoot 'Label.png'
}
$StateFilePath = Join-Path $RepoRoot '.artifacts\label-printer-last.json'

function Resolve-BrewLabelFontFamily {
    $installed = New-Object System.Drawing.Text.InstalledFontCollection
    try {
        $names = @($installed.Families | ForEach-Object { $_.Name })
        foreach ($candidate in @(
            'Bahnschrift SemiBold Condensed',
            'Franklin Gothic Demi Cond',
            'Arial Narrow',
            'Arial'
        )) {
            if ($names -contains $candidate) {
                return $candidate
            }
        }
        return 'Arial'
    }
    finally {
        $installed.Dispose()
    }
}

function Format-CleanValue {
    param(
        [string]$Value,
        [string[]]$StripSuffixes = @()
    )
    if ([string]::IsNullOrWhiteSpace($Value)) {
        return ""
    }
    $clean = $Value.Trim()
    foreach ($suffix in $StripSuffixes) {
        if ($clean.EndsWith($suffix, [System.StringComparison]::OrdinalIgnoreCase)) {
            $clean = $clean.Substring(0, $clean.Length - $suffix.Length).Trim()
        }
    }
    return $clean
}

function Draw-FittedSingleLine {
    param(
        [System.Drawing.Graphics]$Graphics,
        [string]$Text,
        [string]$FontFamilyName,
        [System.Drawing.RectangleF]$Rect,
        [float]$MaxFontSize,
        [float]$MinFontSize,
        [System.Drawing.StringAlignment]$HorizontalAlignment = [System.Drawing.StringAlignment]::Center
    )

    if ([string]::IsNullOrWhiteSpace($Text)) {
        return
    }

    $sf = New-Object System.Drawing.StringFormat([System.Drawing.StringFormat]::GenericTypographic)
    $sf.Alignment = $HorizontalAlignment
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
    $sf.FormatFlags = [System.Drawing.StringFormatFlags]::NoWrap -bor [System.Drawing.StringFormatFlags]::NoClip
    $sf.Trimming = [System.Drawing.StringTrimming]::EllipsisCharacter

    try {
        $chosenSize = $MinFontSize
        for ($size = $MaxFontSize; $size -ge $MinFontSize; $size -= 2) {
            $testFont = New-Object System.Drawing.Font($FontFamilyName, $size, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
            try {
                $measured = $Graphics.MeasureString($Text, $testFont, [int]::MaxValue, $sf)
                if ($measured.Width -le $Rect.Width -and $measured.Height -le ($Rect.Height * 1.18)) {
                    $chosenSize = $size
                    break
                }
            }
            finally {
                $testFont.Dispose()
            }
        }

        $font = New-Object System.Drawing.Font($FontFamilyName, $chosenSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
        try {
            $Graphics.DrawString($Text, $font, [System.Drawing.Brushes]::Black, $Rect, $sf)
        }
        finally {
            $font.Dispose()
        }
    }
    finally {
        $sf.Dispose()
    }
}

function Draw-FittedMultiLine {
    param(
        [System.Drawing.Graphics]$Graphics,
        [string]$Text,
        [string]$FontFamilyName,
        [System.Drawing.RectangleF]$Rect,
        [float]$MaxFontSize,
        [float]$MinFontSize
    )

    if ([string]::IsNullOrWhiteSpace($Text)) {
        return
    }

    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
    $sf.FormatFlags = [System.Drawing.StringFormatFlags]::NoClip
    $sf.Trimming = [System.Drawing.StringTrimming]::Word

    $sfWord = New-Object System.Drawing.StringFormat([System.Drawing.StringFormat]::GenericTypographic)
    $sfWord.FormatFlags = [System.Drawing.StringFormatFlags]::NoWrap

    $words = @($Text -split '\s+' | Where-Object { $_ -ne '' })

    try {
        $chosenSize = $MinFontSize
        for ($size = $MaxFontSize; $size -ge $MinFontSize; $size -= 2) {
            $testFont = New-Object System.Drawing.Font($FontFamilyName, $size, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
            try {
                $wordTooWide = $false
                foreach ($w in $words) {
                    $wm = $Graphics.MeasureString($w, $testFont, [int]::MaxValue, $sfWord)
                    if ($wm.Width -gt ($Rect.Width * 0.98)) {
                        $wordTooWide = $true
                        break
                    }
                }
                if ($wordTooWide) {
                    continue
                }

                $layoutSize = New-Object System.Drawing.SizeF($Rect.Width, 10000)
                $measured = $Graphics.MeasureString($Text, $testFont, $layoutSize, $sf)
                if ($measured.Height -le ($Rect.Height * 1.06) -and $measured.Width -le $Rect.Width) {
                    $chosenSize = $size
                    break
                }
            }
            finally {
                $testFont.Dispose()
            }
        }

        $font = New-Object System.Drawing.Font($FontFamilyName, $chosenSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
        try {
            $Graphics.DrawString($Text, $font, [System.Drawing.Brushes]::Black, $Rect, $sf)
        }
        finally {
            $font.Dispose()
        }
    }
    finally {
        $sf.Dispose()
        $sfWord.Dispose()
    }
}

function New-BrewLabelBitmap {
    param(
        [string]$TemplateFile,
        [string]$BeerName,
        [string]$BeerStyle,
        [string]$AbvValue,
        [string]$IbuValue,
        [string]$OgValue,
        [string]$FgValue,
        [string]$DateValue,
        [string]$VolumeValue,
        [string]$BatchValue,
        [int]$BinarizeThreshold = 165,
        [double]$WidthMm = 58.0,
        [double]$HeightMm = 40.0,
        [int]$TargetDpi = 203
    )

    if (-not (Test-Path -LiteralPath $TemplateFile)) {
        throw "Файл шаблона не найден: $TemplateFile"
    }

    $fontFamily = Resolve-BrewLabelFontFamily

    # Load pre-sized 464x320 1-bit Label.png without locking file on disk and without altering its pixels
    $fs = [System.IO.File]::OpenRead($TemplateFile)
    try {
        $rawImg = [System.Drawing.Image]::FromStream($fs)
        try {
            $baseBmp = New-Object System.Drawing.Bitmap($rawImg.Width, $rawImg.Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $bg = [System.Drawing.Graphics]::FromImage($baseBmp)
            try {
                $bg.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
                $bg.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
                $bg.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::None
                $bg.DrawImage($rawImg, 0, 0, $rawImg.Width, $rawImg.Height)
            }
            finally {
                $bg.Dispose()
            }
        }
        finally {
            $rawImg.Dispose()
        }
    }
    finally {
        $fs.Dispose()
    }

    # Render ONLY dynamic data values onto a 4x supersampled white overlay, then downsample + binarize + composite black pixels
    $scale = 4
    $overlayHiRes = New-Object System.Drawing.Bitmap(($baseBmp.Width * $scale), ($baseBmp.Height * $scale), [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $g = [System.Drawing.Graphics]::FromImage($overlayHiRes)
        try {
            $g.Clear([System.Drawing.Color]::White)
            $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
            $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
            $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality

            # 1. Name (centered, 1-2 lines auto-fit inside Name box below ★ НАЗВАНИЕ ★)
            $cleanName = Format-CleanValue -Value $BeerName
            if ($cleanName -ne "") {
                Draw-FittedMultiLine -Graphics $g -Text $cleanName -FontFamilyName $fontFamily `
                    -Rect (New-Object System.Drawing.RectangleF((238 * $scale), (54 * $scale), (209 * $scale), (72 * $scale))) `
                    -MaxFontSize (38 * $scale) -MinFontSize (11 * $scale)
            }

            # 2. Style value only (right of pre-drawn СТИЛЬ: at X=232..287, Y=151..166)
            $cleanStyle = Format-CleanValue -Value $BeerStyle
            if ($cleanStyle -ne "") {
                Draw-FittedSingleLine -Graphics $g -Text $cleanStyle -FontFamilyName $fontFamily `
                    -Rect (New-Object System.Drawing.RectangleF((293 * $scale), (150 * $scale), (159 * $scale), (22 * $scale))) `
                    -MaxFontSize (23 * $scale) -MinFontSize (10 * $scale) -HorizontalAlignment ([System.Drawing.StringAlignment]::Near)
            }

            # 3. 2x2 Metric values only (drawn into blank spaces of pre-drawn АЛК: %, IBU:, НП: %, КП: %)
            $cleanAbv = Format-CleanValue -Value $AbvValue -StripSuffixes @('%')
            $cleanIbu = Format-CleanValue -Value $IbuValue -StripSuffixes @('IBU')
            $cleanOg  = Format-CleanValue -Value $OgValue  -StripSuffixes @('%', '°P', 'P', '°')
            $cleanFg  = Format-CleanValue -Value $FgValue  -StripSuffixes @('%', '°P', 'P', '°')

            if ($cleanAbv -ne "") {
                Draw-FittedSingleLine -Graphics $g -Text $cleanAbv -FontFamilyName $fontFamily `
                    -Rect (New-Object System.Drawing.RectangleF((284 * $scale), (197 * $scale), (30 * $scale), (22 * $scale))) `
                    -MaxFontSize (24 * $scale) -MinFontSize (10 * $scale)
            }
            if ($cleanIbu -ne "") {
                Draw-FittedSingleLine -Graphics $g -Text $cleanIbu -FontFamilyName $fontFamily `
                    -Rect (New-Object System.Drawing.RectangleF((393 * $scale), (197 * $scale), (54 * $scale), (22 * $scale))) `
                    -MaxFontSize (24 * $scale) -MinFontSize (10 * $scale)
            }
            if ($cleanOg -ne "") {
                Draw-FittedSingleLine -Graphics $g -Text $cleanOg -FontFamilyName $fontFamily `
                    -Rect (New-Object System.Drawing.RectangleF((272 * $scale), (246 * $scale), (42 * $scale), (23 * $scale))) `
                    -MaxFontSize (24 * $scale) -MinFontSize (10 * $scale)
            }
            if ($cleanFg -ne "") {
                Draw-FittedSingleLine -Graphics $g -Text $cleanFg -FontFamilyName $fontFamily `
                    -Rect (New-Object System.Drawing.RectangleF((387 * $scale), (246 * $scale), (42 * $scale), (23 * $scale))) `
                    -MaxFontSize (24 * $scale) -MinFontSize (10 * $scale)
            }

            # 4. Bottom footer values only (ВАРКА №: | ДАТА: | ОБЪЕМ: л are pre-drawn in Label.png)
            $cleanBatch = Format-CleanValue -Value $BatchValue -StripSuffixes @()
            if ($cleanBatch -ne "") {
                Draw-FittedSingleLine -Graphics $g -Text $cleanBatch -FontFamilyName $fontFamily `
                    -Rect (New-Object System.Drawing.RectangleF((93 * $scale), (288.5 * $scale), (56 * $scale), (21 * $scale))) `
                    -MaxFontSize (22 * $scale) -MinFontSize (10 * $scale)
            }
            $cleanDate = Format-CleanValue -Value $DateValue
            if ($cleanDate -ne "") {
                Draw-FittedSingleLine -Graphics $g -Text $cleanDate -FontFamilyName $fontFamily `
                    -Rect (New-Object System.Drawing.RectangleF((216 * $scale), (289.5 * $scale), (103 * $scale), (21 * $scale))) `
                    -MaxFontSize (22 * $scale) -MinFontSize (10 * $scale)
            }
            $cleanVol = Format-CleanValue -Value $VolumeValue -StripSuffixes @('л', 'l', 'L')
            if ($cleanVol -ne "") {
                Draw-FittedSingleLine -Graphics $g -Text $cleanVol -FontFamilyName $fontFamily `
                    -Rect (New-Object System.Drawing.RectangleF((401 * $scale), (288.75 * $scale), (37 * $scale), (21 * $scale))) `
                    -MaxFontSize (22 * $scale) -MinFontSize (10 * $scale)
            }
        }
        finally {
            $g.Dispose()
        }

        $textScaled = New-Object System.Drawing.Bitmap($baseBmp.Width, $baseBmp.Height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            $sg = [System.Drawing.Graphics]::FromImage($textScaled)
            try {
                $sg.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $sg.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
                $sg.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
                $sg.Clear([System.Drawing.Color]::White)
                $sg.DrawImage($overlayHiRes, (New-Object System.Drawing.Rectangle(0, 0, $baseBmp.Width, $baseBmp.Height)), (New-Object System.Drawing.Rectangle(0, 0, $overlayHiRes.Width, $overlayHiRes.Height)), [System.Drawing.GraphicsUnit]::Pixel)
            }
            finally {
                $sg.Dispose()
            }

            [BrewLabelBinarizer]::BinarizeInPlace($textScaled, $BinarizeThreshold)
            [BrewLabelBinarizer]::CompositeBlackPixels($baseBmp, $textScaled)
        }
        finally {
            $textScaled.Dispose()
        }

        $baseBmp.SetResolution([float]$TargetDpi, [float]$TargetDpi)
        return $baseBmp
    }
    catch {
        $baseBmp.Dispose()
        throw
    }
    finally {
        $overlayHiRes.Dispose()
    }
}

function Resolve-PrinterPaperSize {
    param(
        [System.Drawing.Printing.PrinterSettings]$PrinterSettings,
        [double]$WidthMm,
        [double]$HeightMm
    )

    $targetName = "$([int][math]::Round($WidthMm))x$([int][math]::Round($HeightMm))"
    foreach ($ps in $PrinterSettings.PaperSizes) {
        if ($ps.PaperName -eq $targetName) {
            return $ps
        }
    }

    $targetW = [int][math]::Round($WidthMm / 0.254)
    $targetH = [int][math]::Round($HeightMm / 0.254)
    $best = $null
    $bestDiff = [int]::MaxValue
    foreach ($ps in $PrinterSettings.PaperSizes) {
        $diff = [math]::Abs($ps.Width - $targetW) + [math]::Abs($ps.Height - $targetH)
        if ($diff -lt $bestDiff) {
            $bestDiff = $diff
            $best = $ps
        }
    }
    if ($null -ne $best -and $bestDiff -le 20) {
        return $best
    }
    return $null
}

function Invoke-BrewLabelPrint {
    param(
        [System.Drawing.Bitmap]$Bitmap,
        [string]$TargetPrinterName,
        [int]$CopyCount = 1,
        [double]$WidthMm = 58.0,
        [double]$HeightMm = 40.0,
        [double]$OffsetXMm = 2.0,
        [double]$OffsetYMm = 0.0
    )

    if ($CopyCount -lt 1) {
        throw "Количество копий должно быть >= 1."
    }

    $pd = New-Object System.Drawing.Printing.PrintDocument
    try {
        $pd.DocumentName = "ICEMAN BREWING Label"
        $pd.PrinterSettings.PrinterName = $TargetPrinterName
        if (-not $pd.PrinterSettings.IsValid) {
            throw "Принтер '$TargetPrinterName' не найден или недоступен."
        }

        $matchedPaper = Resolve-PrinterPaperSize -PrinterSettings $pd.PrinterSettings -WidthMm $WidthMm -HeightMm $HeightMm
        if ($null -ne $matchedPaper) {
            $pd.DefaultPageSettings.PaperSize = $matchedPaper
        }
        $pd.DefaultPageSettings.Landscape = $false
        $pd.OriginAtMargins = $false
        $pd.PrintController = New-Object System.Drawing.Printing.StandardPrintController

        $state = [pscustomobject]@{
            Printed   = 0
            Total     = $CopyCount
            Bmp       = $Bitmap
            OffsetXMm = $OffsetXMm
            OffsetYMm = $OffsetYMm
        }

        $handler = [System.Drawing.Printing.PrintPageEventHandler]{
            param($sender, $e)
            $state.Printed++
            $area = $e.Graphics.VisibleClipBounds
            $pad = 2.0  # ~0.5 mm safe margin
            $shiftX = $state.OffsetXMm / 0.254
            $shiftY = $state.OffsetYMm / 0.254

            $leftPad   = $pad + [math]::Max(0.0, $shiftX)
            $rightPad  = $pad + [math]::Max(0.0, -$shiftX)
            $topPad    = $pad + [math]::Max(0.0, $shiftY)
            $bottomPad = $pad + [math]::Max(0.0, -$shiftY)

            $availW = [math]::Max(10.0, $area.Width - $leftPad - $rightPad)
            $availH = [math]::Max(10.0, $area.Height - $topPad - $bottomPad)

            $imgAspect = [double]$state.Bmp.Width / [double]$state.Bmp.Height
            $areaAspect = $availW / $availH
            if ($areaAspect -gt $imgAspect) {
                $drawH = $availH
                $drawW = $drawH * $imgAspect
            }
            else {
                $drawW = $availW
                $drawH = $drawW / $imgAspect
            }

            $drawX = $area.X + $leftPad + (($availW - $drawW) / 2.0)
            $drawY = $area.Y + $topPad + (($availH - $drawH) / 2.0)

            $e.Graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
            $e.Graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
            $e.Graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::None
            $e.Graphics.DrawImage($state.Bmp, [float]$drawX, [float]$drawY, [float]$drawW, [float]$drawH)

            $e.HasMorePages = ($state.Printed -lt $state.Total)
        }

        $pd.add_PrintPage($handler)
        $pd.Print()
    }
    finally {
        $pd.Dispose()
    }
}

function Load-LastLabelState {
    if (-not (Test-Path -LiteralPath $StateFilePath)) {
        return $null
    }
    try {
        $raw = Get-Content -LiteralPath $StateFilePath -Raw -Encoding UTF8
        return ($raw | ConvertFrom-Json)
    }
    catch {
        return $null
    }
}

function Save-LastLabelState {
    param([hashtable]$Data)
    try {
        $dir = Split-Path -Parent $StateFilePath
        if (-not (Test-Path -LiteralPath $dir)) {
            New-Item -ItemType Directory -Path $dir -Force | Out-Null
        }
        $json = $Data | ConvertTo-Json -Depth 3
        [System.IO.File]::WriteAllText($StateFilePath, $json, [System.Text.UTF8Encoding]::new($false))
    }
    catch {
        # Non-fatal if state cannot be persisted
    }
}

function Show-BrewLabelGui {
    [System.Windows.Forms.Application]::EnableVisualStyles()

    $saved = Load-LastLabelState

    $initName   = if ($Name -ne "") { $Name } elseif ($null -ne $saved -and $saved.Name) { [string]$saved.Name } else { "" }
    $initStyle  = if ($Style -ne "") { $Style } elseif ($null -ne $saved -and $saved.Style) { [string]$saved.Style } else { "" }
    $initAbv    = if ($Abv -ne "") { $Abv } elseif ($null -ne $saved -and $saved.Abv) { [string]$saved.Abv } else { "" }
    $initIbu    = if ($Ibu -ne "") { $Ibu } elseif ($null -ne $saved -and $saved.Ibu) { [string]$saved.Ibu } else { "" }
    $initOg     = if ($Og -ne "") { $Og } elseif ($null -ne $saved -and $saved.Og) { [string]$saved.Og } else { "" }
    $initFg     = if ($Fg -ne "") { $Fg } elseif ($null -ne $saved -and $saved.Fg) { [string]$saved.Fg } else { "" }
    $initDate   = if ($PSBoundParameters.ContainsKey('Date')) { $Date } elseif ($null -ne $saved -and $saved.Date) { [string]$saved.Date } else { (Get-Date -Format 'dd.MM.yyyy') }
    $initVol    = if ($PSBoundParameters.ContainsKey('Volume')) { $Volume } elseif ($null -ne $saved -and $saved.Volume) { [string]$saved.Volume } else { "0.5" }
    $initBatch  = if ($BatchNumber -ne "") { $BatchNumber } elseif ($null -ne $saved -and $saved.BatchNumber) { [string]$saved.BatchNumber } else { "" }
    $initThresh  = if ($PSBoundParameters.ContainsKey('Threshold')) { $Threshold } elseif ($null -ne $saved -and $saved.PSObject.Properties['Threshold']) { [int]$saved.Threshold } else { 165 }
    $initOffsetX = if ($PSBoundParameters.ContainsKey('OffsetXMm')) { $OffsetXMm } elseif ($null -ne $saved -and $saved.PSObject.Properties['OffsetXMm']) { [double]$saved.OffsetXMm } else { 2.0 }
    $initOffsetY = if ($PSBoundParameters.ContainsKey('OffsetYMm')) { $OffsetYMm } elseif ($null -ne $saved -and $saved.PSObject.Properties['OffsetYMm']) { [double]$saved.OffsetYMm } else { 0.0 }
    $initCopies  = if ($PSBoundParameters.ContainsKey('Copies')) { $Copies } else { 1 }

    $form = New-Object System.Windows.Forms.Form
    $form.Text = "ICEMAN BREWING — Печать этикеток (58×40 мм)"
    $form.ClientSize = New-Object System.Drawing.Size(1070, 646)
    $form.FormBorderStyle = [System.Windows.Forms.FormBorderStyle]::FixedDialog
    $form.MaximizeBox = $false
    $form.StartPosition = [System.Windows.Forms.FormStartPosition]::CenterScreen
    $form.Font = New-Object System.Drawing.Font('Segoe UI', 9.5)

    # Helper to add label + textbox
    $addLabel = {
        param($text, $x, $y, $w)
        $lbl = New-Object System.Windows.Forms.Label
        $lbl.Text = $text
        $lbl.Location = New-Object System.Drawing.Point($x, $y)
        $lbl.Size = New-Object System.Drawing.Size($w, 22)
        $lbl.TextAlign = [System.Drawing.ContentAlignment]::MiddleLeft
        $form.Controls.Add($lbl)
        return $lbl
    }

    $y = 16
    & $addLabel "Название пива:" 16 $y 310 | Out-Null
    $txtName = New-Object System.Windows.Forms.TextBox
    $txtName.Location = New-Object System.Drawing.Point(16, ($y + 22))
    $txtName.Size = New-Object System.Drawing.Size(315, 25)
    $txtName.Text = $initName
    $form.Controls.Add($txtName)

    $y += 56
    & $addLabel "Стиль:" 16 $y 310 | Out-Null
    $txtStyle = New-Object System.Windows.Forms.TextBox
    $txtStyle.Location = New-Object System.Drawing.Point(16, ($y + 22))
    $txtStyle.Size = New-Object System.Drawing.Size(315, 25)
    $txtStyle.Text = $initStyle
    $form.Controls.Add($txtStyle)

    $y += 56
    & $addLabel "АЛК (%):" 16 $y 150 | Out-Null
    & $addLabel "IBU:" 181 $y 150 | Out-Null
    $txtAbv = New-Object System.Windows.Forms.TextBox
    $txtAbv.Location = New-Object System.Drawing.Point(16, ($y + 22))
    $txtAbv.Size = New-Object System.Drawing.Size(150, 25)
    $txtAbv.Text = $initAbv
    $form.Controls.Add($txtAbv)

    $txtIbu = New-Object System.Windows.Forms.TextBox
    $txtIbu.Location = New-Object System.Drawing.Point(181, ($y + 22))
    $txtIbu.Size = New-Object System.Drawing.Size(150, 25)
    $txtIbu.Text = $initIbu
    $form.Controls.Add($txtIbu)

    $y += 56
    & $addLabel "НП (%):" 16 $y 150 | Out-Null
    & $addLabel "КП (%):" 181 $y 150 | Out-Null
    $txtOg = New-Object System.Windows.Forms.TextBox
    $txtOg.Location = New-Object System.Drawing.Point(16, ($y + 22))
    $txtOg.Size = New-Object System.Drawing.Size(150, 25)
    $txtOg.Text = $initOg
    $form.Controls.Add($txtOg)

    $txtFg = New-Object System.Windows.Forms.TextBox
    $txtFg.Location = New-Object System.Drawing.Point(181, ($y + 22))
    $txtFg.Size = New-Object System.Drawing.Size(150, 25)
    $txtFg.Text = $initFg
    $form.Controls.Add($txtFg)

    $y += 56
    & $addLabel "Дата розлива:" 16 $y 150 | Out-Null
    & $addLabel "Объём бутылки (л):" 181 $y 150 | Out-Null
    $txtDate = New-Object System.Windows.Forms.TextBox
    $txtDate.Location = New-Object System.Drawing.Point(16, ($y + 22))
    $txtDate.Size = New-Object System.Drawing.Size(150, 25)
    $txtDate.Text = $initDate
    $form.Controls.Add($txtDate)

    $cmbVolume = New-Object System.Windows.Forms.ComboBox
    $cmbVolume.Location = New-Object System.Drawing.Point(181, ($y + 22))
    $cmbVolume.Size = New-Object System.Drawing.Size(150, 25)
    [void]$cmbVolume.Items.AddRange(@("0.33", "0.45", "0.5", "0.75", "1.0", "1.5", "2.0"))
    $cmbVolume.Text = $initVol
    $form.Controls.Add($cmbVolume)

    $y += 56
    & $addLabel "Варка № (необязательно):" 16 $y 315 | Out-Null
    $txtBatch = New-Object System.Windows.Forms.TextBox
    $txtBatch.Location = New-Object System.Drawing.Point(16, ($y + 22))
    $txtBatch.Size = New-Object System.Drawing.Size(315, 25)
    $txtBatch.Text = $initBatch
    $form.Controls.Add($txtBatch)

    $y += 60
    & $addLabel "Принтер:" 16 $y 315 | Out-Null
    $cmbPrinter = New-Object System.Windows.Forms.ComboBox
    $cmbPrinter.Location = New-Object System.Drawing.Point(16, ($y + 22))
    $cmbPrinter.Size = New-Object System.Drawing.Size(315, 25)
    $cmbPrinter.DropDownStyle = [System.Windows.Forms.ComboBoxStyle]::DropDownList
    $printers = @([System.Drawing.Printing.PrinterSettings]::InstalledPrinters)
    foreach ($p in $printers) {
        [void]$cmbPrinter.Items.Add($p)
    }
    if ($cmbPrinter.Items.Contains($PrinterName)) {
        $cmbPrinter.SelectedItem = $PrinterName
    }
    else {
        $ipMatch = $printers | Where-Object { $_ -match 'IP-802' } | Select-Object -First 1
        if ($ipMatch) {
            $cmbPrinter.SelectedItem = $ipMatch
        }
        elseif ($cmbPrinter.Items.Count -gt 0) {
            $cmbPrinter.SelectedIndex = 0
        }
    }
    $form.Controls.Add($cmbPrinter)

    $y += 56
    & $addLabel "Копий:" 16 $y 150 | Out-Null
    & $addLabel "Порог ч/б (контраст):" 181 $y 155 | Out-Null
    $numCopies = New-Object System.Windows.Forms.NumericUpDown
    $numCopies.Location = New-Object System.Drawing.Point(16, ($y + 22))
    $numCopies.Size = New-Object System.Drawing.Size(150, 25)
    $numCopies.Minimum = 1
    $numCopies.Maximum = 200
    $numCopies.Value = [math]::Max(1, [math]::Min(200, $initCopies))
    $form.Controls.Add($numCopies)

    $numThreshold = New-Object System.Windows.Forms.NumericUpDown
    $numThreshold.Location = New-Object System.Drawing.Point(181, ($y + 22))
    $numThreshold.Size = New-Object System.Drawing.Size(150, 25)
    $numThreshold.Minimum = 80
    $numThreshold.Maximum = 230
    $numThreshold.Increment = 5
    $numThreshold.Value = [math]::Max(80, [math]::Min(230, $initThresh))
    $form.Controls.Add($numThreshold)

    $y += 56
    & $addLabel "Сдвиг X (мм, +вправо):" 16 $y 155 | Out-Null
    & $addLabel "Сдвиг Y (мм, +вниз):" 181 $y 155 | Out-Null
    $numOffsetX = New-Object System.Windows.Forms.NumericUpDown
    $numOffsetX.Location = New-Object System.Drawing.Point(16, ($y + 22))
    $numOffsetX.Size = New-Object System.Drawing.Size(150, 25)
    $numOffsetX.DecimalPlaces = 1
    $numOffsetX.Minimum = [decimal]-5.0
    $numOffsetX.Maximum = [decimal]10.0
    $numOffsetX.Increment = [decimal]0.5
    $numOffsetX.Value = [decimal][math]::Max(-5.0, [math]::Min(10.0, $initOffsetX))
    $form.Controls.Add($numOffsetX)

    $numOffsetY = New-Object System.Windows.Forms.NumericUpDown
    $numOffsetY.Location = New-Object System.Drawing.Point(181, ($y + 22))
    $numOffsetY.Size = New-Object System.Drawing.Size(150, 25)
    $numOffsetY.DecimalPlaces = 1
    $numOffsetY.Minimum = [decimal]-5.0
    $numOffsetY.Maximum = [decimal]5.0
    $numOffsetY.Increment = [decimal]0.5
    $numOffsetY.Value = [decimal][math]::Max(-5.0, [math]::Min(5.0, $initOffsetY))
    $form.Controls.Add($numOffsetY)

    # Right panel: live 1-bit preview (464x320 scaled 1.5x = 696x480)
    $lblPreviewTitle = New-Object System.Windows.Forms.Label
    $lblPreviewTitle.Text = "Превью 1-bit (464×320 px @ 203 DPI — 58×40 мм, масштаб 1.5×):"
    $lblPreviewTitle.Location = New-Object System.Drawing.Point(354, 16)
    $lblPreviewTitle.Size = New-Object System.Drawing.Size(696, 22)
    $form.Controls.Add($lblPreviewTitle)

    $picPreview = New-Object System.Windows.Forms.PictureBox
    $picPreview.Location = New-Object System.Drawing.Point(354, 42)
    $picPreview.Size = New-Object System.Drawing.Size(696, 480)
    $picPreview.BorderStyle = [System.Windows.Forms.BorderStyle]::FixedSingle
    $picPreview.BackColor = [System.Drawing.Color]::White
    $form.Controls.Add($picPreview)

    # Bottom action buttons
    $btnSave = New-Object System.Windows.Forms.Button
    $btnSave.Text = "Сохранить PNG..."
    $btnSave.Location = New-Object System.Drawing.Point(16, 592)
    $btnSave.Size = New-Object System.Drawing.Size(150, 36)
    $form.Controls.Add($btnSave)

    $btnTest = New-Object System.Windows.Forms.Button
    $btnTest.Text = "Тест (1 шт.)"
    $btnTest.Location = New-Object System.Drawing.Point(181, 592)
    $btnTest.Size = New-Object System.Drawing.Size(150, 36)
    $form.Controls.Add($btnTest)

    $btnPrint = New-Object System.Windows.Forms.Button
    $btnPrint.Text = "Печать"
    $btnPrint.Location = New-Object System.Drawing.Point(354, 592)
    $btnPrint.Size = New-Object System.Drawing.Size(180, 36)
    $btnPrint.Font = New-Object System.Drawing.Font('Segoe UI', 10, [System.Drawing.FontStyle]::Bold)
    $form.Controls.Add($btnPrint)

    $lblStatus = New-Object System.Windows.Forms.Label
    $lblStatus.Text = "Готово к печати"
    $lblStatus.Location = New-Object System.Drawing.Point(548, 592)
    $lblStatus.Size = New-Object System.Drawing.Size(502, 36)
    $lblStatus.TextAlign = [System.Drawing.ContentAlignment]::MiddleLeft
    $form.Controls.Add($lblStatus)

    $script:CurrentLabelBmp = $null

    $refreshPreview = {
        try {
            $newBmp = New-BrewLabelBitmap `
                -TemplateFile $TemplatePath `
                -BeerName $txtName.Text `
                -BeerStyle $txtStyle.Text `
                -AbvValue $txtAbv.Text `
                -IbuValue $txtIbu.Text `
                -OgValue $txtOg.Text `
                -FgValue $txtFg.Text `
                -DateValue $txtDate.Text `
                -VolumeValue $cmbVolume.Text `
                -BatchValue $txtBatch.Text `
                -BinarizeThreshold ([int]$numThreshold.Value) `
                -WidthMm $LabelWidthMm `
                -HeightMm $LabelHeightMm `
                -TargetDpi $Dpi

            $scaledPreview = [BrewLabelBinarizer]::ScaleNearest($newBmp, $picPreview.Width, $picPreview.Height)

            $oldPic = $picPreview.Image
            $picPreview.Image = $scaledPreview
            if ($null -ne $oldPic) { $oldPic.Dispose() }

            if ($null -ne $script:CurrentLabelBmp) { $script:CurrentLabelBmp.Dispose() }
            $script:CurrentLabelBmp = $newBmp

            $lblStatus.Text = "Превью обновлено ($($newBmp.Width)×$($newBmp.Height) px @ $Dpi DPI)"
        }
        catch {
            $lblStatus.Text = "Ошибка рендера: $($_.Exception.Message)"
        }
    }

    $saveState = {
        Save-LastLabelState -Data @{
            Name        = $txtName.Text
            Style       = $txtStyle.Text
            Abv         = $txtAbv.Text
            Ibu         = $txtIbu.Text
            Og          = $txtOg.Text
            Fg          = $txtFg.Text
            Date        = $txtDate.Text
            Volume      = $cmbVolume.Text
            BatchNumber = $txtBatch.Text
            Threshold   = [int]$numThreshold.Value
            OffsetXMm   = [double]$numOffsetX.Value
            OffsetYMm   = [double]$numOffsetY.Value
        }
    }

    $debounceTimer = New-Object System.Windows.Forms.Timer
    $debounceTimer.Interval = 120
    $debounceTimer.add_Tick({
        $debounceTimer.Stop()
        & $refreshPreview
    })

    $scheduleRefresh = {
        $debounceTimer.Stop()
        $debounceTimer.Start()
    }

    foreach ($ctrl in @($txtName, $txtStyle, $txtAbv, $txtIbu, $txtOg, $txtFg, $txtDate, $cmbVolume, $txtBatch)) {
        $ctrl.add_TextChanged($scheduleRefresh)
    }
    $numThreshold.add_ValueChanged($scheduleRefresh)

    $btnSave.add_Click({
        & $refreshPreview
        & $saveState
        $dlg = New-Object System.Windows.Forms.SaveFileDialog
        $dlg.Filter = "PNG Image (*.png)|*.png"
        $safeFile = if ($txtName.Text.Trim() -ne "") { ($txtName.Text.Trim() -replace '[\\/:*?"<>|]', '_') } else { "label" }
        $dlg.FileName = "$safeFile.png"
        if ($dlg.ShowDialog($form) -eq [System.Windows.Forms.DialogResult]::OK) {
            $script:CurrentLabelBmp.Save($dlg.FileName, [System.Drawing.Imaging.ImageFormat]::Png)
            $lblStatus.Text = "Сохранено: $($dlg.FileName)"
        }
    })

    $doPrint = {
        param([int]$count)
        & $refreshPreview
        & $saveState
        if ($null -eq $cmbPrinter.SelectedItem) {
            [System.Windows.Forms.MessageBox]::Show($form, "Не выбран принтер.", "Ошибка печати", [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Error) | Out-Null
            return
        }
        $selectedPrinter = [string]$cmbPrinter.SelectedItem
        try {
            $lblStatus.Text = "Отправка на '$selectedPrinter' ($count шт.)..."
            $form.Refresh()
            Invoke-BrewLabelPrint -Bitmap $script:CurrentLabelBmp -TargetPrinterName $selectedPrinter -CopyCount $count -WidthMm $LabelWidthMm -HeightMm $LabelHeightMm -OffsetXMm ([double]$numOffsetX.Value) -OffsetYMm ([double]$numOffsetY.Value)
            $lblStatus.Text = "Отправлено на печать: $count шт. -> $selectedPrinter"
        }
        catch {
            $lblStatus.Text = "Ошибка печати: $($_.Exception.Message)"
            [System.Windows.Forms.MessageBox]::Show($form, $_.Exception.Message, "Ошибка печати", [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Error) | Out-Null
        }
    }

    $btnTest.add_Click({ & $doPrint 1 })
    $btnPrint.add_Click({ & $doPrint ([int]$numCopies.Value) })

    $form.add_FormClosing({
        & $saveState
        $debounceTimer.Dispose()
        if ($null -ne $picPreview.Image) { $picPreview.Image.Dispose() }
        if ($null -ne $script:CurrentLabelBmp) { $script:CurrentLabelBmp.Dispose() }
    })

    & $refreshPreview
    [void]$form.ShowDialog()
}

# Entry point
$useGui = $Gui.IsPresent -or ([string]::IsNullOrWhiteSpace($PreviewPath) -and -not $Print.IsPresent)
if ($useGui) {
    Show-BrewLabelGui
}
else {
    $bmp = New-BrewLabelBitmap `
        -TemplateFile $TemplatePath `
        -BeerName $Name `
        -BeerStyle $Style `
        -AbvValue $Abv `
        -IbuValue $Ibu `
        -OgValue $Og `
        -FgValue $Fg `
        -DateValue $Date `
        -VolumeValue $Volume `
        -BatchValue $BatchNumber `
        -BinarizeThreshold $Threshold `
        -WidthMm $LabelWidthMm `
        -HeightMm $LabelHeightMm `
        -TargetDpi $Dpi

    try {
        if (-not [string]::IsNullOrWhiteSpace($PreviewPath)) {
            $outDir = Split-Path -Parent $PreviewPath
            if (-not [string]::IsNullOrWhiteSpace($outDir) -and -not (Test-Path -LiteralPath $outDir)) {
                New-Item -ItemType Directory -Path $outDir -Force | Out-Null
            }
            $bmp.Save($PreviewPath, [System.Drawing.Imaging.ImageFormat]::Png)
            Write-Output "Saved preview: $PreviewPath ($($bmp.Width)x$($bmp.Height) @ $Dpi DPI)"
        }

        if ($Print.IsPresent) {
            Invoke-BrewLabelPrint -Bitmap $bmp -TargetPrinterName $PrinterName -CopyCount $Copies -WidthMm $LabelWidthMm -HeightMm $LabelHeightMm -OffsetXMm $OffsetXMm -OffsetYMm $OffsetYMm
            Write-Output "Printed $Copies label(s) to '$PrinterName' ($($LabelWidthMm)x$($LabelHeightMm) mm)"
        }
    }
    finally {
        $bmp.Dispose()
    }
}
