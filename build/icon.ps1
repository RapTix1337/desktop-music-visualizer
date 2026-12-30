<#
.SYNOPSIS
Draws the icon of the program: a pocket with a visor, and bars that look out of it.

.EXAMPLE
build\icon.ps1
Writes src\MusicVisualizer.App\icon.ico again.

.EXAMPLE
build\icon.ps1 -Logos <folder>
Writes the pictures that a package for the Microsoft Store needs.

.NOTES
Every size is drawn on its own, with all edges on whole points, or it would be blurred next to the clock.
#>
param([string]$Logos)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

$colours = @{ Bars = '#FF8440'; Pocket = '#625B70'; Visor = '#1D1922'; Eyes = '#FF8440' }

function Get-Brush([string]$name) { [Windows.Media.BrushConverter]::new().ConvertFromString($colours.$name) }

<# The picture of a size, as PNG. The icon itself may be smaller than the picture; then it is in the middle. #>
function Get-Picture([int]$size, [int]$width = $size, [int]$height = $size) {
    $unit = $size / 64 # everything was designed on a grid of 64
    function Round([double]$length, [int]$least = 1) { [Math]::Max($least, [Math]::Round($length * $unit, [MidpointRounding]::AwayFromZero)) }

    $bar, $gap = (Round 9), (Round 2.5)
    $bars = 4 * $bar + 3 * $gap
    $edge = [Math]::Max(1, [Math]::Round((50 * $unit - $bars) / 2, [MidpointRounding]::AwayFromZero))
    $pocket = $bars + 2 * $edge
    $left, $top = [Math]::Floor(($width - $pocket) / 2), [Math]::Floor(($height - $size) / 2)
    $seam, $bottom = (Round 26), (Round 62)
    $visor = [pscustomobject]@{ Left = $left + (Round 5); Top = $top + (Round 33); Width = $pocket - 2 * (Round 5); Height = Round 20 }
    $eye = [pscustomobject]@{ In = Round 7; Width = Round 6; Height = Round 12 }
    # So small, round ends would only be pale spots.
    $tip, $round = if ($size -lt 32) { 0, 0 } else { (2.5 * $unit), ($eye.Width / 2) }

    $drawing = [Windows.Media.DrawingVisual]::new()
    $context = $drawing.RenderOpen()
    $x = $left + $edge
    foreach ($start in 9, 17, 2, 12) {
        # They go on behind the pocket, so that nothing shines through at its edge.
        $from = Round $start 0
        $context.DrawRoundedRectangle((Get-Brush Bars), $null, [Windows.Rect]::new($x, $top + $from, $bar, $seam - $from + (Round 4)), $tip, $tip)
        $x += $bar + $gap
    }
    $above, $below, $right = (4 * $unit), (14 * $unit), ($left + $pocket)
    $shape = 'M{0},{1} a{2},{2} 0 0 1 {2},-{2} H{3} a{2},{2} 0 0 1 {2},{2} V{4} a{5},{5} 0 0 1 -{5},{5} H{6} a{5},{5} 0 0 1 -{5},-{5} z' -f @(
        $left, ($top + $seam + $above), $above, ($right - $above), ($top + $bottom - $below), $below, ($left + $below) |
            ForEach-Object { ([double]$_).ToString([Globalization.CultureInfo]::InvariantCulture) })
    $context.DrawGeometry((Get-Brush Pocket), $null, [Windows.Media.Geometry]::Parse($shape))
    $context.DrawRoundedRectangle((Get-Brush Visor), $null, [Windows.Rect]::new($visor.Left, $visor.Top, $visor.Width, $visor.Height), $visor.Height / 2, $visor.Height / 2)
    $y = $visor.Top + [Math]::Floor(($visor.Height - $eye.Height) / 2)
    foreach ($x in ($visor.Left + $eye.In), ($visor.Left + $visor.Width - $eye.In - $eye.Width)) {
        $context.DrawRoundedRectangle((Get-Brush Eyes), $null, [Windows.Rect]::new($x, $y, $eye.Width, $eye.Height), $round, $round)
    }
    $context.Close()

    $picture = [Windows.Media.Imaging.RenderTargetBitmap]::new($width, $height, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $picture.Render($drawing)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($picture))
    $stream = [IO.MemoryStream]::new()
    $encoder.Save($stream)
    , $stream.ToArray()
}

if ($Logos) {
    $Logos = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Logos)
    New-Item -ItemType Directory -Force $Logos | Out-Null
    function Save([string]$name, [byte[]]$picture) { [IO.File]::WriteAllBytes("$Logos\$name.png", $picture) }
    # The names are rules of Windows: it picks the picture that fits the scaling of the screen.
    foreach ($scale in 100, 125, 150, 200, 400) {
        $points = { param($length) [int][Math]::Round($length * $scale / 100, [MidpointRounding]::AwayFromZero) }
        Save "StoreLogo.scale-$scale" (Get-Picture (& $points 50))
        Save "Square44x44Logo.scale-$scale" (Get-Picture (& $points 44))
        # Windows shows the name at the bottom of a tile, so the icon does not fill it.
        Save "Square150x150Logo.scale-$scale" (Get-Picture (& $points 80) (& $points 150) (& $points 150))
    }
    foreach ($size in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
        $picture = Get-Picture $size
        # Without the last two, Windows would put a coloured square behind the icon in the taskbar.
        foreach ($form in '', '_altform-unplated', '_altform-lightunplated') { Save "Square44x44Logo.targetsize-$size$form" $picture }
    }
}
else {
    $sizes = 16, 20, 24, 32, 40, 48, 64, 256
    $pictures = @($sizes | ForEach-Object { , (Get-Picture $_) })
    $file = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($file)
    foreach ($number in 0, 1, $sizes.Count) { $writer.Write([uint16]$number) }
    $at = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $side = [byte]($sizes[$i] % 256) # 0 means 256
        foreach ($number in $side, $side, 0, 0) { $writer.Write([byte]$number) }
        foreach ($number in 1, 32) { $writer.Write([uint16]$number) }
        foreach ($number in $pictures[$i].Length, $at) { $writer.Write([uint32]$number) }
        $at += $pictures[$i].Length
    }
    foreach ($picture in $pictures) { $writer.Write([byte[]]$picture) }
    [IO.File]::WriteAllBytes("$(Split-Path $PSScriptRoot)\src\MusicVisualizer.App\icon.ico", $file.ToArray())
}
