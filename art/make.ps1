# Turns Gemini's full-size pictures (art\originals, not in the repository) into the app's:
#   native\Assets\Art\*       cut-out devices, tint layers and scene pictures
#   native\Assets\icon.*      the app icon at every size Windows asks for
#   art\icon.png              the icon large, for the installer's artwork (installer\art\render.ps1) and the README
# Usage: powershell -ExecutionPolicy Bypass -File art\make.ps1
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSScriptRoot\Art.cs" -ReferencedAssemblies System.Drawing
$from = "$PSScriptRoot\originals"; $assets = "$PSScriptRoot\..\native\Assets"; $to = "$assets\Art"
New-Item -ItemType Directory -Force $to | Out-Null

# Note for edits: PowerShell picks whole-number Min and Max when one side is a whole number, so write 1.0.
function Read-Picture($name) { [Art]::Load("$from\$name.jpg") }
function Get-Whole($b) { New-Object Drawing.Rectangle 0, 0, $b.Width, $b.Height }
function Save-Fit($b, $name, $longest) {
    $k = [Math]::Min(1.0, $longest / [Math]::Max($b.Width, $b.Height))
    [Art]::Png([Art]::Fit($b, (Get-Whole $b), [int][Math]::Round($b.Width * $k), [int][Math]::Round($b.Height * $k)), "$to\$name.png")
}

# Cut-outs: the devices on their plain green or magenta backgrounds.
$green = 'bulb', 'ac', 'ac-side', 'speaker', 'mode-auto', 'mode-heat'
$cut = @{}
foreach ($name in 'house', 'bulb', 'ac', 'ac-side', 'speaker', 'plug', 'sensor', 'hub', 'mode-auto', 'mode-cool', 'mode-dry', 'mode-fan', 'mode-heat') {
    $c = [Art]::Cut((Read-Picture $name), ($green -contains $name))
    $cut[$name] = $c.Clone([Art]::Box($c), $c.PixelFormat)
}
$sizes = [ordered]@{ 'house' = 440; 'bulb' = 480; 'ac' = 640; 'ac-side' = 360; 'speaker' = 380; 'plug' = 360; 'sensor' = 360; 'hub' = 360 }
foreach ($name in $sizes.Keys) { Save-Fit $cut[$name] $name $sizes[$name] }
foreach ($mode in 'auto', 'cool', 'dry', 'fan', 'heat') { Save-Fit $cut["mode-$mode"] "mode-$mode" 160 }

# Layers the app colours: the bulb's glass, the bright middle of it, and the house's window panes.
$glass = [Func[double, double, double]] { param($x, $y) (0.732 - $y) / 0.012 }
$core = [Func[double, double, double]] {
    param($x, $y)
    if ($y -gt 0.735) { return 0.0 }
    $d = [Math]::Sqrt([Math]::Pow(($x - 0.5) / 0.5, 2) + [Math]::Pow(($y - 0.36) / 0.40, 2))
    $t = [Math]::Max(0.0, 1.0 - $d); $t * $t * (3 - 2 * $t)
}
Save-Fit ([Art]::Mask($cut['bulb'], $glass)) 'bulb-glass' 480
Save-Fit ([Art]::Mask($cut['bulb'], $core)) 'bulb-core' 480
# Measured on a house 720 and a speaker 580 pixels wide, and scaled to the pictures there are.
$k = $cut['house'].Width / 720.0
$panes = 138, 324, 226, 411, 233, 324, 321, 411, 138, 419, 226, 512, 233, 419, 321, 512 | ForEach-Object { [int]($_ * $k) }
Save-Fit ([Art]::Panes($cut['house'], [int[]]$panes)) 'house-window' 440
$k = $cut['speaker'].Width / 580.0
[Art]::Png([Art]::Round($cut['speaker'], [int](291 * $k), [int](530 * $k), [int](246 * $k), 300), "$to\speaker-cone.png")

# The group shown in an empty home.
$group = New-Object Drawing.Bitmap 1500, 1000
$g = [Drawing.Graphics]::FromImage($group); $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
foreach ($p in @('ac', 330, 330, 290), @('speaker', 560, 960, 560), @('bulb', 230, 965, 600), @('plug', 1010, 960, 340)) {
    $name, $x, $bottom, $h = $p; $b = $cut[$name]
    $g.DrawImage($b, [single]$x, [single]($bottom - $h), [single]($b.Width * $h / $b.Height), [single]$h)
}
$g.Dispose()
Save-Fit ($group.Clone([Art]::Box($group), $group.PixelFormat)) 'devices' 620

# Scenes: the part of each picture its card shows (left, top and size, 0-1), and how much to lift the dark parts (below 1: brighter).
$scenes = [ordered]@{
    'home-cooldown' = 0.30, 0.08, 0.70, 0.9; 'home-movie' = 0.34, 0.20, 0.66, 0.85; 'home-sleep' = 0.34, 0.16, 0.66, 0.75; 'home-alloff' = 0.28, 0.04, 0.72, 0.72
    'light-bright' = 0.20, 0.04, 0.80, 1.1; 'light-reading' = 0.14, 0.12, 0.72, 1.0; 'light-relax' = 0.28, 0.12, 0.72, 0.95
    'light-night' = 0.28, 0.14, 0.70, 0.75; 'light-movie' = 0.27, 0.20, 0.64, 0.8; 'light-party' = 0.12, 0.0, 0.76, 0.9
}
foreach ($name in $scenes.Keys) {
    $x, $y, $z, $lift = $scenes[$name]; $b = Read-Picture $name
    $part = New-Object Drawing.Rectangle ([int]($x * $b.Width)), ([int]($y * $b.Height)), ([int]($z * $b.Width)), ([int]($z * $b.Height))
    $w = if ($name -like 'home-*') { 800 } else { 480 }
    [Art]::Jpg([Art]::Gamma([Art]::Fit($b, $part, $w, [int]($w * $b.Height / $b.Width)), $lift), "$to\$name.jpg", 86)
}

# The icon. At the smallest sizes the house is drawn a little larger on its tile.
$icon = Read-Picture 'icon'; $w = $icon.Width
$close = [Art]::Fit($icon, (New-Object Drawing.Rectangle ([int](0.09 * $w)), ([int](0.08 * $w)), ([int](0.83 * $w)), ([int](0.83 * $w))), $w, $w)
$frames = foreach ($size in 16, 20, 24, 32, 40, 48, 64, 128, 256) { if ($size -le 32) { [Art]::Tile($close, $size, 4, 48) } else { [Art]::Tile($icon, $size, 10, 52) } }
[Art]::Ico([Drawing.Bitmap[]]$frames, "$assets\icon.ico")
[Art]::Png([Art]::Tile($close, 256, 4, 48), "$assets\icon.png")
[Art]::Png([Art]::Tile($icon, 1024, 10, 52), "$PSScriptRoot\icon.png")
"{0} pictures, {1:N1} MB" -f (Get-ChildItem $to).Count, ((Get-ChildItem $to | Measure-Object Length -Sum).Sum / 1MB)
