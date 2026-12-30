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

function Invoke-Checked([scriptblock]$command) {
    & $command
    if ($LASTEXITCODE -ne 0) { throw "This has failed: $command" }
}

Push-Location $root
try {
    Invoke-Checked { dotnet tool restore }
    # Many files instead of a single one, or every update would have to replace everything.
    # ContinuousIntegrationBuild keeps the folders of this computer, which may contain a name, out of the program.
    Invoke-Checked {
        dotnet publish src/MusicVisualizer.App -c Release -r win-x64 --self-contained -p:Version=$Version -p:ContinuousIntegrationBuild=true `
            --artifacts-path "$work\build" -o "$work\app"
    }
    & "$PSScriptRoot\check-notices.ps1" "$work\app"
    $env:VPK_SKIP_UPDATES = 'true'
    Invoke-Checked {
        dotnet vpk pack --packId $Id --packVersion $Version --packDir "$work\app" --mainExe MusicVisualizer.exe --runtime win10.0.19041-x64 --outputDir $Output `
            --packTitle 'Pocket Visualizer' --packAuthors RapTix1337 --icon src/MusicVisualizer.App/icon.ico --shortcuts StartMenuRoot @notesOption
    }
}
finally {
    Pop-Location
    # For a moment something may still hold a file. That must not make finished packages look like a failure.
    for ($try = 1; $try -le 10 -and (Test-Path $work); $try++) {
        if ($try -gt 1) { Start-Sleep -Milliseconds 500 }
        Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $work) { Write-Warning "$work is still in use. It can be deleted later." }
}
