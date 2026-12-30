<#
.SYNOPSIS
Builds the package for the Microsoft Store.

.EXAMPLE
build\pack-store.ps1 1.2.0

.NOTES
The package is not signed; Microsoft does that. Windows installs it only from the Store. For a trial on your own computer,
switch on the developer mode of Windows, give it a name of its own, such as -Name PocketVisualizer.Trial -Publisher CN=Trial,
unpack the package and run: Add-AppxPackage -Register <folder>\AppxManifest.xml
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    # The folder "packages\store" of the project if nothing is given.
    [string]$Output,
    # For trials: another name and publisher than in store\AppxManifest.xml.
    [string]$Name,
    [string]$Publisher
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$Output = if ($Output) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output) } else { "$root\packages\store" }
$work = "$root\obj\pack-store-$PID"
. "$PSScriptRoot\common.ps1"

Push-Location $root
try {
    $tools = 'build/store/tools.csproj'
    Invoke-Checked { dotnet restore $tools --artifacts-path "$work\tools" }
    $packages = (dotnet nuget locals global-packages --list) -replace '^.*?: ' | Select-Object -First 1
    $newest = ([xml](Get-Content $tools -Raw)).Project.PropertyGroup.ToolsVersion
    $programs = (Get-Item "$packages\microsoft.windows.sdk.buildtools\$newest\bin\*\x64").FullName

    Publish-Program $Version $work
    $package = "$work\app"

    # Windows finds the picture for each size through an index, and that is made from a folder with nothing else in it.
    & "$PSScriptRoot\icon.ps1" -Logos "$work\pictures\Assets"
    $config = "$work\index.xml"
    Invoke-Checked { & "$programs\makepri.exe" createconfig /cf $config /dq en-US /pv 10.0.0 /o }
    $index = [xml](Get-Content $config -Raw)
    $split = $index.resources.SelectSingleNode('packaging')
    if ($split) { $index.resources.RemoveChild($split) | Out-Null } # or each scaling would get an index of its own, for a package of its own
    $index.Save($config)

    $manifest = [xml](Get-Content 'build/store/AppxManifest.xml' -Raw)
    $manifest.Package.Identity.Version = "$Version.0" # the Store wants a 0 at the end
    if ($Name) { $manifest.Package.Identity.Name = $Name }
    if ($Publisher) { $manifest.Package.Identity.Publisher = $Publisher }
    $manifest.Save("$package\AppxManifest.xml")

    Invoke-Checked { & "$programs\makepri.exe" new /pr "$work\pictures" /cf $config /mn "$package\AppxManifest.xml" /of "$package\resources.pri" /o }
    Move-Item "$work\pictures\Assets" $package

    New-Item -ItemType Directory -Force $Output | Out-Null
    $file = "$Output\PocketVisualizer-$Version.msix"
    Invoke-Checked { & "$programs\makeappx.exe" pack /d $package /p $file /o }
    "$file, as $($manifest.Package.Identity.Name) of $($manifest.Package.Identity.Publisher)"
}
finally {
    Pop-Location
    Remove-Work $work
}
