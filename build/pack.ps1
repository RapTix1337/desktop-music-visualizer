<#
.SYNOPSIS
Builds the installer, the portable version and the packages for updates.

.EXAMPLE
build\pack.ps1 1.0.0

.NOTES
If the output folder contains the package of the version before, the update from it becomes small.
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    # The folder "packages" of the project if nothing is given.
    [string]$Output,
    # Installed copies look for updates under this name. It must never change.
    [string]$Id = 'RapTix1337.MusicVisualizer',
    # A file with the list of changes, for the page of the version on GitHub.
    [string]$Notes
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$Output = if ($Output) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output) } else { "$root\packages" }
$notesOption = if ($Notes) { '--releaseNotes', (Resolve-Path $Notes).Path } else { @() }
$work = "$root\obj\pack-$PID"
. "$PSScriptRoot\common.ps1"

Push-Location $root
try {
    Invoke-Checked { dotnet tool restore }
    Publish-Program $Version $work
    $env:VPK_SKIP_UPDATES = 'true'
    Invoke-Checked {
        dotnet vpk pack --packId $Id --packVersion $Version --packDir "$work\app" --mainExe MusicVisualizer.exe --runtime win10.0.19041-x64 --outputDir $Output `
            --packTitle 'Pocket Visualizer' --packAuthors RapTix1337 --icon src/MusicVisualizer.App/icon.ico --shortcuts StartMenuRoot @notesOption
    }
}
finally {
    Pop-Location
    Remove-Work $work
}
