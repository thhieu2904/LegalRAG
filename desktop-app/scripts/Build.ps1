[CmdletBinding()]
param([switch]$Publish, [switch]$UpdateLock)
$ErrorActionPreference = 'Stop'
$hccRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$env:DOTNET_CLI_HOME = Join-Path $hccRoot '.cli-home'
$env:NUGET_PACKAGES = Join-Path $hccRoot '.packages'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $hccRoot '.nuget-http'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:MSBuildEnableWorkloadResolver = 'false'
Push-Location -LiteralPath $hccRoot
try {
    & (Join-Path $PSScriptRoot 'Build-Icon.ps1')
    $restoreArgs = @('restore', 'HccLongPhu.csproj', '--runtime', 'win-x64')
    if ((Test-Path -LiteralPath 'packages.lock.json') -and !$UpdateLock) { $restoreArgs += '--locked-mode' }
    & dotnet @restoreArgs
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    & dotnet build HccLongPhu.csproj --configuration Release --runtime win-x64 --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    if ($Publish) {
        $publishDirectory = Join-Path $hccRoot ('artifacts\publish-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
        if (Test-Path -LiteralPath $publishDirectory) { throw 'Publish directory already exists; run again with a new timestamp.' }
        & dotnet publish HccLongPhu.csproj --configuration Release --runtime win-x64 --self-contained true --no-restore --output $publishDirectory
        if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
        Set-Content -LiteralPath (Join-Path $hccRoot 'artifacts\latest-publish.txt') -Value $publishDirectory -Encoding utf8
        Write-Output "Fresh publish: $publishDirectory"
    }
} finally { Pop-Location }
