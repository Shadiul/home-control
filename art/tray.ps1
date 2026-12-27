# Draws the notification-area icon: the app icon's house in two grays, silver walls with a slate roof, outline and
# window, which shows on both a dark and a light taskbar.
#   native\Assets\tray.ico
# Usage: powershell -ExecutionPolicy Bypass -File art\tray.ps1
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSScriptRoot\Art.cs" -ReferencedAssemblies System.Drawing
Add-Type -AssemblyName System.Drawing

function Get-Color([int]$rgb) { [Drawing.Color]::FromArgb(255, [Drawing.Color]::FromArgb($rgb)) }
function Get-Point($x, $y) { New-Object Drawing.PointF $x, $y }

# A slanted fade across the 16 x 16 grid, like light from the top left.
function New-Fade([int]$from, [int]$to) {
    New-Object Drawing.Drawing2D.LinearGradientBrush (Get-Point 0 0), (Get-Point 17 17), (Get-Color $from), (Get-Color $to)
}

# Drawn on a 16 x 16 grid, eight times too large, then scaled down. The walls and floor are on whole pixels at 16.
function New-House([int]$size) {
    $big = $size * 8; $b = New-Object Drawing.Bitmap $big, $big
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $g.ScaleTransform($big / 16.0, $big / 16.0)
    $slate = New-Fade 0x8A9198 0x4C5359; $silver = New-Fade 0xE6E9EC 0xBFC2C5

    # The walls: a slate shape with a silver one a pixel smaller inside it.
    $outer = New-Object Drawing.Drawing2D.GraphicsPath
    $outer.AddLine(2, 7, 8, 2); $outer.AddLine(8, 2, 14, 7)
    $outer.AddArc(11, 12, 3, 3, 0, 90); $outer.AddArc(2, 12, 3, 3, 90, 90); $outer.CloseFigure()
    $g.FillPath($slate, $outer)
    $inner = New-Object Drawing.Drawing2D.GraphicsPath
    $inner.AddLine(3, 7, 8, 2.8); $inner.AddLine(8, 2.8, 13, 7)
    $inner.AddArc(12, 13, 1, 1, 0, 90); $inner.AddArc(3, 13, 1, 1, 90, 90); $inner.CloseFigure()
    $g.FillPath($silver, $inner)

    $g.FillEllipse($slate, 6, 7.6, 4, 4)
    $pen = New-Object Drawing.Pen $slate, 1.9
    $pen.StartCap = $pen.EndCap = $pen.LineJoin = 'Round'
    $g.DrawLines($pen, [Drawing.PointF[]]@((Get-Point 1.1 7.6), (Get-Point 8 1.9), (Get-Point 14.9 7.6)))
    $g.Dispose()
    [Art]::Fit($b, (New-Object Drawing.Rectangle 0, 0, $big, $big), $size, $size)
}

$frames = foreach ($size in 16, 20, 24, 28, 32, 40, 48, 64) { New-House $size }
[Art]::Ico([Drawing.Bitmap[]]$frames, "$PSScriptRoot\..\native\Assets\tray.ico")
