[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$hccRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$publishDirectory = (Get-Content -LiteralPath (Join-Path $hccRoot 'artifacts\latest-publish.txt') -Raw).Trim()
if (![IO.Path]::GetFullPath($publishDirectory).StartsWith((Join-Path $hccRoot 'artifacts\publish-'), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Publish directory must be a generated app artifact in this workspace.'
}
if (!(Test-Path -LiteralPath (Join-Path $publishDirectory 'HccLongPhu.exe'))) { throw 'Run Build.ps1 -Publish first.' }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$releaseRoot = Join-Path $hccRoot "artifacts\release-$stamp"
if (Test-Path -LiteralPath $releaseRoot) { throw 'Release directory already exists.' }
[IO.Directory]::CreateDirectory($releaseRoot) | Out-Null
foreach ($mode in @('local', 'server')) {
    $destination = Join-Path $releaseRoot "HccLongPhu-$mode-win-x64"
    [IO.Directory]::CreateDirectory($destination) | Out-Null
    # Generated publish output only; retain native runtime and localization subdirectories.
    Get-ChildItem -LiteralPath $publishDirectory -File -Recurse |
        Where-Object { $_.Extension -in @('.exe','.dll','.json') -and $_.Name -ine 'cleanup-agent.json' } |
        ForEach-Object {
            $relative = [IO.Path]::GetRelativePath($publishDirectory, $_.FullName)
            $target = Join-Path $destination $relative
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
            Copy-Item -LiteralPath $_.FullName -Destination $target
        }
    Copy-Item -LiteralPath (Join-Path $hccRoot "appsettings.$mode.json") -Destination (Join-Path $destination 'appsettings.json')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'New-Shortcut.ps1') -Destination $destination
    Copy-Item -LiteralPath (Join-Path $hccRoot 'README.md') -Destination $destination
    if (Test-Path -LiteralPath (Join-Path $hccRoot 'QA.md')) {
        Copy-Item -LiteralPath (Join-Path $hccRoot 'QA.md') -Destination $destination
    }
    $manifest = Get-ChildItem -LiteralPath $destination -Recurse -File | Sort-Object FullName | ForEach-Object {
        '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), [IO.Path]::GetRelativePath($destination, $_.FullName)
    }
    Set-Content -LiteralPath (Join-Path $destination 'SHA256SUMS.txt') -Value $manifest -Encoding utf8
    Compress-Archive -LiteralPath $destination -DestinationPath "$destination.zip"
}
Write-Output $releaseRoot
