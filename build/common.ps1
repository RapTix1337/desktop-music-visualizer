# What pack.ps1 and pack-store.ps1 share. Both work from the folder of the project.

function Invoke-Checked([scriptblock]$command) {
    & $command
    if ($LASTEXITCODE -ne 0) { throw "This has failed: $command" }
}

<# Builds the program into the folder "app" of the work folder, and checks its licences. #>
function Publish-Program([string]$version, [string]$work) {
    # Many files instead of a single one, or every update would have to replace everything.
    # ContinuousIntegrationBuild keeps the folders of this computer, which may contain a name, out of the program.
    Invoke-Checked {
        dotnet publish src/MusicVisualizer.App -c Release -r win-x64 --self-contained -p:Version=$version -p:ContinuousIntegrationBuild=true `
            --artifacts-path "$work\build" -o "$work\app"
    }
    & "$PSScriptRoot\check-notices.ps1" "$work\app"
}

function Remove-Work([string]$work) {
    # For a moment something may still hold a file. That must not make finished packages look like a failure.
    for ($try = 1; $try -le 10 -and (Test-Path $work); $try++) {
        if ($try -gt 1) { Start-Sleep -Milliseconds 500 }
        Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $work) { Write-Warning "$work is still in use. It can be deleted later." }
}
