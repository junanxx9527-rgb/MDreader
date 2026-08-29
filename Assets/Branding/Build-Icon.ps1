param(
    [string]$Source = (Join-Path $PSScriptRoot 'Source\mdreader-icon-approved.png')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$finalDirectory = Join-Path $PSScriptRoot 'Final'
$masterPath = Join-Path $finalDirectory 'mdreader-icon-master.png'
$iconPath = Join-Path $finalDirectory 'MDreader.ico'
$previewSizes = @(16, 64)
$iconSizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)

function New-TransparentBitmap {
    param([int]$Width, [int]$Height)

    return [System.Drawing.Bitmap]::new(
        $Width,
        $Height,
        [System.Drawing.Imaging.PixelFormat]::Format32bppArgb
    )
}

function New-RoundedRectanglePath {
    param(
        [System.Drawing.RectangleF]$Bounds,
        [float]$Radius
    )

    $diameter = $Radius * 2
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc($Bounds.X, $Bounds.Y, $diameter, $diameter, 180, 90)
    $path.AddArc($Bounds.Right - $diameter, $Bounds.Y, $diameter, $diameter, 270, 90)
    $path.AddArc($Bounds.Right - $diameter, $Bounds.Bottom - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($Bounds.X, $Bounds.Bottom - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

function Resize-IconImage {
    param(
        [System.Drawing.Image]$Image,
        [int]$Size
    )

    $bitmap = New-TransparentBitmap -Width $Size -Height $Size
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.Clear([System.Drawing.Color]::Transparent)
        $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
        $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $graphics.DrawImage($Image, 0, 0, $Size, $Size)
    }
    finally {
        $graphics.Dispose()
    }
    return $bitmap
}

if (-not (Test-Path -LiteralPath $Source)) {
    throw "Icon source does not exist: $Source"
}

New-Item -ItemType Directory -Path $finalDirectory -Force | Out-Null

$sourceImage = [System.Drawing.Bitmap]::FromFile($Source)
try {
    $scaledSource = Resize-IconImage -Image $sourceImage -Size 1024
    try {
        $master = New-TransparentBitmap -Width 1024 -Height 1024
        $graphics = [System.Drawing.Graphics]::FromImage($master)
        $mask = New-RoundedRectanglePath -Bounds ([System.Drawing.RectangleF]::new(24, 22, 976, 980)) -Radius 224
        $texture = [System.Drawing.TextureBrush]::new(
            $scaledSource,
            [System.Drawing.Drawing2D.WrapMode]::Clamp
        )
        try {
            $graphics.Clear([System.Drawing.Color]::Transparent)
            $graphics.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
            $graphics.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
            $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $graphics.FillPath($texture, $mask)
            $master.Save($masterPath, [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally {
            $texture.Dispose()
            $mask.Dispose()
            $graphics.Dispose()
        }

        foreach ($size in $previewSizes) {
            $preview = Resize-IconImage -Image $master -Size $size
            try {
                $preview.Save(
                    (Join-Path $finalDirectory ("mdreader-icon-preview-$size.png")),
                    [System.Drawing.Imaging.ImageFormat]::Png
                )
            }
            finally {
                $preview.Dispose()
            }
        }

        $frames = @()
        foreach ($size in $iconSizes) {
            $frame = Resize-IconImage -Image $master -Size $size
            $stream = [System.IO.MemoryStream]::new()
            try {
                $frame.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
                $frames += [pscustomobject]@{
                    Size = $size
                    Bytes = $stream.ToArray()
                }
            }
            finally {
                $stream.Dispose()
                $frame.Dispose()
            }
        }

        $fileStream = [System.IO.File]::Open(
            $iconPath,
            [System.IO.FileMode]::Create,
            [System.IO.FileAccess]::Write,
            [System.IO.FileShare]::None
        )
        $writer = [System.IO.BinaryWriter]::new($fileStream)
        try {
            $writer.Write([uint16]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]$frames.Count)

            [uint32]$offset = 6 + (16 * $frames.Count)
            foreach ($frame in $frames) {
                $dimension = if ($frame.Size -eq 256) { 0 } else { $frame.Size }
                $writer.Write([byte]$dimension)
                $writer.Write([byte]$dimension)
                $writer.Write([byte]0)
                $writer.Write([byte]0)
                $writer.Write([uint16]1)
                $writer.Write([uint16]32)
                $writer.Write([uint32]$frame.Bytes.Length)
                $writer.Write([uint32]$offset)
                $offset += [uint32]$frame.Bytes.Length
            }

            foreach ($frame in $frames) {
                $writer.Write([byte[]]$frame.Bytes)
            }
        }
        finally {
            $writer.Dispose()
            $fileStream.Dispose()
        }
    }
    finally {
        if ($master) { $master.Dispose() }
        $scaledSource.Dispose()
    }
}
finally {
    $sourceImage.Dispose()
}

Write-Host "Built $masterPath"
Write-Host "Built $iconPath"
