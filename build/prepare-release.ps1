<#
.SYNOPSIS
Checks whether a new version may be published, writes its list of changes, and returns the version before it ("" for the first one).
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Branch,
    [Parameter(Mandatory)][string]$Notes
)
$ErrorActionPreference = 'Stop'
$Notes = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Notes)
if ($Branch -ne 'main') { throw "New versions only come from the branch main, not from $Branch." }
if ($Version -notmatch '^(0|[1-9]\d{0,3})(\.(0|[1-9]\d{0,3})){2}$') { throw "'$Version' is not a version. It needs three numbers, such as 1.2.3." }

$last = git tag --list | Where-Object { $_ -match '^v\d+\.\d+\.\d+$' } | ForEach-Object { [version]$_.Substring(1) } | Sort-Object | Select-Object -Last 1
if ($last -and [version]$Version -le $last) { throw "$Version is not higher than the last version, $last." }

$changes = '- The first version for everyone'
if ($last) {
    git log --no-merges --format='- %s' "--output=$Notes" "v$last..HEAD" # into a file, because Windows PowerShell would garble some letters
    $changes = [IO.File]::ReadAllText($Notes).Trim()
}
if (-not $changes) { throw "Nothing has changed since $last." }
$text = @"
### Changes

$changes

### Which file?

- **Setup.exe** installs the program. Installed versions update themselves.
- **Portable.zip** works from any folder and updates itself too.
- The other files are only for the updates.

Windows shows a warning because the files are not signed. [What you can do and how to check them](https://github.com/RapTix1337/desktop-music-visualizer#windows-shows-a-warning)
"@
[IO.File]::WriteAllText($Notes, $text.Replace("`r", ''))
"$last"
