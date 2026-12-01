[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('check', 'postgres', 'up', 'status', 'stop', 'frontend', 'build-frontend', 'test-policy')]
    [string]$Action
)

$ErrorActionPreference = 'Stop'
$qaRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$qaRuntime = Join-Path $PSScriptRoot '.runtime'
$env:COMPOSE_DISABLE_ENV_FILE = '1'
$qaCompose = @('compose', '--project-name', 'legalrag-cleanup-qa', '--file', (Join-Path $PSScriptRoot 'compose.yml'))

function Invoke-QACompose {
    param([string[]]$Arguments)
    & docker @qaCompose @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Cleanup QA Docker command failed ($LASTEXITCODE)." }
}

switch ($Action) {
    'check' { Invoke-QACompose -Arguments @('config', '--quiet') }
    'postgres' { Invoke-QACompose -Arguments @('up', '-d', '--wait', '--wait-timeout', '180', 'postgres') }
    'up' { Invoke-QACompose -Arguments @('up', '-d', '--build', '--wait', '--wait-timeout', '180') }
    'status' { Invoke-QACompose -Arguments @('ps', '--all') }
    'stop' { Invoke-QACompose -Arguments @('stop') }
    { $_ -in 'frontend', 'build-frontend' } {
        & node (Join-Path $PSScriptRoot 'vite.mjs') $Action
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
    'test-policy' {
        $qaDotnetHome = Join-Path $qaRuntime 'dotnet-home'
        New-Item -ItemType Directory -Path $qaDotnetHome -Force | Out-Null
        $env:DOTNET_CLI_HOME = $qaDotnetHome
        $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
        $env:DOTNET_NOLOGO = '1'
        $env:NUGET_PACKAGES = Join-Path $qaDotnetHome 'packages'
        $env:NUGET_HTTP_CACHE_PATH = Join-Path $qaDotnetHome 'http-cache'
        $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
        $env:TMP = $qaDotnetHome
        $env:TEMP = $qaDotnetHome
        & dotnet build (Join-Path $qaRoot 'desktop-app/Tests/PolicyTests.csproj') --artifacts-path (Join-Path $qaRuntime 'dotnet') "-p:RestoreSources=$qaDotnetHome" '-p:NuGetAudit=false'
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        & dotnet (Join-Path $qaRuntime 'dotnet/bin/PolicyTests/debug/PolicyTests.dll')
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
}
