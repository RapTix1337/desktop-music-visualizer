<#
.SYNOPSIS
Fails if the folder of the finished program contains something that THIRD-PARTY-NOTICES.txt does not cover.
#>
param([Parameter(Mandatory)][string]$Folder)
$ErrorActionPreference = 'Stop'
$notices = [IO.File]::ReadAllText("$Folder\THIRD-PARTY-NOTICES.txt")
$list = $notices.Substring(0, $notices.IndexOf('=====')) # the names, without the texts of the licences
$packages = (dotnet nuget locals global-packages --list) -replace '^.*?: ' | Select-Object -First 1
$problems = @()

function Test-Named([string]$name) { $list -cmatch "(?<![\w.])$([regex]::Escape($name))(?![\w]|\.\w)" }
function Get-Words([string]$text) { ($text -replace '\b(19|20)\d\d\b' -replace '\s+', ' ').Trim() } # a newer year is no other licence

$all = Get-Words $notices
# Something from the beginning and the end of each part. What changes with the versions is compared in detail below.
$expected = [ordered]@{
    1 = 'Permission is hereby granted, free of charge, to any person', 'OTHER DEALINGS IN THE SOFTWARE.'
    2 = 'MICROSOFT SOFTWARE LICENSE TERMS MICROSOFT .NET LIBRARY', 'ONLY DIRECT DAMAGES UP TO U.S. $5.00.'
    3 = 'License notice for ASP.NET', 'License notice for amd/aocl-libm-ose'
    4 = 'Jean-loup Gailly and Mark Adler', 'James Newton-King'
    5 = 'Sven Groot (Ookii.org)', 'POSSIBILITY OF SUCH DAMAGE.'
    6 = 'MICROSOFT WINDOWS SOFTWARE DEVELOPMENT KIT (SDK) FOR WINDOWS 10', 'EULAID:WIN10SDK.RTM'
    7 = 'Rust standard library', 'Copyright (C) Microsoft Corporation. All rights reserved.', 'END OF TERMS AND CONDITIONS'
}
$texts = $notices -split '(?m)^={100}\r?\n(?=\d  )'
foreach ($part in $expected.Keys) {
    foreach ($text in $expected.$part) { if (-not (Get-Words $texts[$part]).Contains((Get-Words $text))) { $problems += "Part $part is not complete." } }
}
foreach ($file in 'LICENSE', 'MusicVisualizer.exe') { if (-not (Test-Path "$Folder\$file")) { $problems += "$file is missing." } }
$parts = [IO.File]::ReadAllText("$Folder\MusicVisualizer.deps.json") | ConvertFrom-Json
$known = 'LICENSE', 'THIRD-PARTY-NOTICES.txt', 'MusicVisualizer.exe', 'MusicVisualizer.deps.json', 'MusicVisualizer.runtimeconfig.json'
foreach ($part in $parts.targets.'.NETCoreApp,Version=v10.0/win-x64'.PSObject.Properties) {
    $name, $version = $part.Name -replace '^runtimepack\.' -split '/'
    $files = @($part.Value.runtime, $part.Value.native | Where-Object { $_ } | ForEach-Object { $_.PSObject.Properties.Name } | Split-Path -Leaf)
    $known += $files
    if ($parts.libraries.($part.Name).type -eq 'project') { continue }

    if (-not (Test-Named $name)) { $problems += "$name is not named." }
    $package = Join-Path $packages "$name\$version".ToLowerInvariant()
    $about = [xml][IO.File]::ReadAllText("$package\$name.nuspec")
    if ($about.package.metadata.license.InnerText -ne 'MIT') { $problems += "$name $version is not under the MIT licence any more." }
    if ($part.Value.native) {
        # Some of them are under terms of Microsoft: https://github.com/dotnet/core/blob/main/license-information-windows.md
        foreach ($file in $part.Value.native.PSObject.Properties.Name | Split-Path -Leaf) {
            if ((Test-Path "$Folder\$file") -and -not (Test-Named ($file -replace '_amd64_amd64_[\d.]+(?=\.dll$)'))) { $problems += "$file is not named." }
        }
    }
    # Not in the packages of Windows Presentation Foundation and Windows Forms, so their two parts have to be compared by hand:
    # https://github.com/dotnet/wpf/blob/main/THIRD-PARTY-NOTICES.TXT and https://github.com/dotnet/winforms/blob/main/THIRD-PARTY-NOTICES.TXT
    foreach ($others in Get-ChildItem $package -File | Where-Object { $_.Name -match 'notice' }) {
        foreach ($notice in [IO.File]::ReadAllText($others.FullName) -split '(?m)^(?=License notice for )') {
            if (-not $all.Contains((Get-Words $notice))) { $problems += "$name $version has a new or changed notice: $(($notice -split "`n")[0].Trim())" }
        }
    }
    if ($name -eq 'Velopack' -and -not $notices.Contains("come from Velopack $version.")) { $problems += "The libraries inside Velopack $version are missing. Run build/velopack-notices.py." }
}
$problems += Get-ChildItem $Folder -Recurse -File | Where-Object { $_.Name -notin $known } | ForEach-Object { "$($_.Name) comes from nowhere." }

if ($problems) { throw "THIRD-PARTY-NOTICES.txt does not fit what is shipped:`n  " + ($problems -join "`n  ") }
"THIRD-PARTY-NOTICES.txt covers all $($known.Count) files."
