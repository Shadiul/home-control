# Makes the house in Home's banner from Gemini's picture (art\originals\house.jpg, not in the repository):
#   native\Assets\Art\house.png          the room, seen from above, cut out of its magenta background
#   native\Assets\Art\house-lamp.png     the lamp's shade, which the app fills with the light's color
#   native\Assets\Art\house-light.png    the light the lamp spreads over the room
#   native\Assets\Art\house-window.png   the window's panes, which the app darkens at night
# Usage: powershell -ExecutionPolicy Bypass -File art\house.ps1
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSScriptRoot\Art.cs" -ReferencedAssemblies System.Drawing
Add-Type -AssemblyName System.Drawing
$to = "$PSScriptRoot\..\native\Assets\Art"
$width = 528 # three times the size it's shown at

# Solid leaves out the soft shadow Gemini drew on the background.
$whole = [Art]::Solid([Art]::Cut([Art]::Load("$PSScriptRoot\originals\house.jpg"), $false), 0.6)
$box = [Art]::Box($whole)
$size = $width, [int][Math]::Round($width * $box.Height / $box.Width)
function Save-Part($b, $name) { [Art]::Png([Art]::Fit($b, $box, $size[0], $size[1]), "$to\$name.png") }

# Shapes are measured in the full picture's pixels.
function New-Shape([Drawing.Drawing2D.GraphicsPath]$path) {
    $b = New-Object Drawing.Bitmap $whole.Width, $whole.Height
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
    $g.FillPath([Drawing.Brushes]::White, $path); $g.Dispose(); $b
}
function Add-Corners($path, [single[]]$xy) {
    $path.AddPolygon([Drawing.PointF[]]@(for ($i = 0; $i -lt $xy.Count; $i += 2) { New-Object Drawing.PointF $xy[$i], $xy[$i + 1] }))
}

Save-Part $whole 'house'

$shade = New-Object Drawing.Drawing2D.GraphicsPath
$shade.AddArc(927, 699, 194, 68, 180, 180); $shade.AddArc(902, 841, 245, 91, 0, 180); $shade.CloseFigure()
Save-Part (New-Shape $shade) 'house-lamp'

$panes = New-Object Drawing.Drawing2D.GraphicsPath
Add-Corners $panes 452, 679, 579, 640, 579, 806, 452, 839
Add-Corners $panes 598, 632, 722, 594, 722, 758, 598, 795
Add-Corners $panes 452, 868, 579, 829, 579, 988, 452, 1029
Add-Corners $panes 598, 821, 722, 782, 722, 944, 598, 980
Save-Part (New-Shape $panes) 'house-window'

# Strongest around the lamp, and only inside the room: not on the walls' tops and outer sides.
$room = New-Object Drawing.Drawing2D.GraphicsPath
Add-Corners $room 1026, 307, 1809, 549, 1805, 1558, 1026, 1810, 241, 1522, 241, 549
$fall = [Func[double, double, double]] {
    param($x, $y)
    $d = [Math]::Sqrt([Math]::Pow($x - 0.50, 2) + [Math]::Pow($y - 0.42, 2)) / 0.50
    $t = [Math]::Max(0.0, 1.0 - $d); $t * $t * (3 - 2 * $t)
}
# Scaled down first: the function runs once a pixel.
$light = [Art]::Fit((New-Shape $room), (New-Object Drawing.Rectangle 0, 0, $whole.Width, $whole.Height), 512, 512)
$light = [Art]::Mask($light, $fall)
$k = 512.0 / $whole.Width
$part = New-Object Drawing.Rectangle ([int]($box.X * $k)), ([int]($box.Y * $k)), ([int]($box.Width * $k)), ([int]($box.Height * $k))
[Art]::Png([Art]::Fit($light, $part, $size[0], $size[1]), "$to\house-light.png")
"box $box, saved at $($size -join ' x ')"
