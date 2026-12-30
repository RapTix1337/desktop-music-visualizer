<#
.SYNOPSIS
Installs the packages of pack.ps1 on this computer, starts the program, and removes it again. Fails if anything of that does not work.

.EXAMPLE
build\try-packages.ps1 packages 1.0.1 -Before setup-of-1.0.0.exe

.NOTES
On your own computer only with packages that have an -Id of their own, or it removes the copy that you have installed.
The shortcut starts the program with your real settings, so your own copy must not be running then.
#>
param(
    [Parameter(Mandatory)][string]$Packages,
    [Parameter(Mandatory)][string]$Version,
    # The installer of the version before. With it, that one is installed first and has to update itself.
    [string]$Before,
    # The same for the portable version: its .zip file.
    [string]$BeforePortable
)
$ErrorActionPreference = 'Stop'
$Packages = (Resolve-Path $Packages).Path
$setup = (Get-ChildItem $Packages -Filter '*-win-Setup.exe').FullName
$id = (Split-Path $setup -Leaf) -replace '-win-Setup\.exe$'
$installed = "$env:LOCALAPPDATA\$id"
$program = "$installed\current\MusicVisualizer.exe"
$work = Join-Path ([IO.Path]::GetTempPath()) "try-$PID"
$errors = "$env:APPDATA\MusicVisualizer\error.txt"
if (Test-Path $installed) { throw "$installed is already there." }

function Get-Running { Get-Process MusicVisualizer -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $program } }
function Get-Shortcuts {
    $shell = New-Object -ComObject WScript.Shell
    Get-ChildItem ([Environment]::GetFolderPath('Programs')), ([Environment]::GetFolderPath('Desktop')) -Filter *.lnk -Recurse |
        Where-Object { $shell.CreateShortcut($_.FullName).TargetPath -like "$installed\*" }
}
function Wait-For([string]$what, [scriptblock]$condition) {
    for ($end = (Get-Date).AddSeconds(90); -not (& $condition); Start-Sleep -Milliseconds 250) { if ((Get-Date) -gt $end) { throw "Did not happen: $what" } }
    "ok  $what"
}
function Get-InstalledVersion { if (Test-Path "$installed\current\sq.version") { ([xml](Get-Content "$installed\current\sq.version" -Raw)).package.metadata.version } }
function Start-Program {
    Start-Process $program "--settings `"$work\settings.json`" --updates `"$Packages`" 2"
}
function Stop-Program { Get-Running | Stop-Process -Force; Wait-For 'the program ends' { -not (Get-Running) } }

New-Item -ItemType Directory $work | Out-Null
$since = Get-Date
try {
    $first = if ($Before) { (Resolve-Path $Before).Path } else { $setup }
    Start-Process $first '--silent' -Wait
    Wait-For 'it is installed' { Test-Path $program }
    if ($Before) {
        if ((Get-InstalledVersion) -eq $Version) { throw "$Before is not an older version." }
        Get-Running | Stop-Process -Force
        Start-Program
        Wait-For "version $(Get-InstalledVersion) fetches $Version" { Test-Path "$installed\packages\$id-$Version-full.nupkg" }
        Start-Sleep 3 # until it has noticed that
        Stop-Program
    }
    Start-Program
    Wait-For "version $Version is there" { (Get-InstalledVersion) -eq $Version }
    # The updater also starts the program for a moment, to tell it about the update. That one does not count.
    Wait-For 'it runs' { Get-Running | Where-Object StartTime -lt (Get-Date).AddSeconds(-3) }
    $running = (Get-Running).Id
    Start-Sleep 8
    if ((Get-Running).Id -ne $running) { throw 'It did not keep running.' }
    if ((Test-Path $errors) -and (Get-Item $errors).LastWriteTime -gt $since) { throw "It has crashed:`n$(Get-Content $errors -Raw)" }
    if ((Get-Item $program).VersionInfo.ProductVersion -notlike "$Version*") { throw "It says that it is $((Get-Item $program).VersionInfo.ProductVersion)." }
    foreach ($file in 'LICENSE', 'THIRD-PARTY-NOTICES.txt') { if (-not (Test-Path "$installed\current\$file")) { throw "$file is missing." } }
    'ok  it keeps running, without an error'
    Stop-Program
    $shortcuts = @(Get-Shortcuts)
    if ($shortcuts.Count -ne 1) { throw "There should be one shortcut, but there are $($shortcuts.Count): $($shortcuts.Name -join ', ')" }
    Start-Process $shortcuts[0].FullName
    Wait-For "the shortcut '$($shortcuts[0].BaseName)' starts it" { Get-Running }
    Stop-Program
}
finally {
    Get-Running | Stop-Process -Force
    if (Test-Path "$installed\Update.exe") { Start-Process "$installed\Update.exe" 'uninstall --silent' -Wait }
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
Wait-For 'it is removed' { -not (Test-Path $program) -and -not (Test-Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$id") -and -not (Get-Shortcuts) }

if ($BeforePortable) {
    $installed = Join-Path ([IO.Path]::GetTempPath()) "try-portable-$PID" # everything above now looks there
    $program = "$installed\current\MusicVisualizer.exe"
    New-Item -ItemType Directory $work | Out-Null
    try {
        Expand-Archive (Resolve-Path $BeforePortable).Path $installed
        Start-Program
        Wait-For "portable version $(Get-InstalledVersion) fetches $Version" { Test-Path "$installed\packages\$id-$Version-full.nupkg" }
        Start-Sleep 3
        Stop-Program
        Start-Program
        Wait-For "portable version $Version is there" { (Get-InstalledVersion) -eq $Version }
        Wait-For 'it runs' { Get-Running | Where-Object StartTime -lt (Get-Date).AddSeconds(-3) }
        Stop-Program
        foreach ($file in Get-ChildItem $installed -Filter *.exe | Where-Object Name -ne 'Update.exe') {
            Start-Process $file.FullName
            Wait-For "'$($file.Name)' starts it" { Get-Running }
            Stop-Program
        }
    }
    finally {
        Get-Running | Stop-Process -Force
        Start-Sleep 1
        Remove-Item $work, $installed -Recurse -Force -ErrorAction SilentlyContinue
    }
}
