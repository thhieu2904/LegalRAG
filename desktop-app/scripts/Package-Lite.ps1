# Builds the lite edition: citizen app, admin app and pages in one zip. No Docker, no data folder.
[CmdletBinding()]
param([string]$PasswordFile, [switch]$SkipFrontend)
$ErrorActionPreference = 'Stop'
$hccRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$frontend = [IO.Path]::GetFullPath((Join-Path $hccRoot '..\frontend'))
if (!$PasswordFile) { $PasswordFile = Join-Path $hccRoot '..\docs\operations.local\hcc-lite-mat-khau-goc.txt' }
# The shipped password is the last line of a file outside git. Only its hash enters the package.
$password = Get-Content -LiteralPath $PasswordFile -Encoding utf8 | Where-Object { $_.Trim() } | Select-Object -Last 1
if (!$password -or $password.Trim().Length -lt 8) { throw 'The shipped password needs at least 8 characters.' }
$salt = [Security.Cryptography.RandomNumberGenerator]::GetBytes(16)
$hash = [Security.Cryptography.Rfc2898DeriveBytes]::Pbkdf2($password.Trim().Normalize(), $salt, 600000, [Security.Cryptography.HashAlgorithmName]::SHA256, 32)

if (!$SkipFrontend) {
    Push-Location -LiteralPath $frontend
    try { & npm run build:lite; if ($LASTEXITCODE -ne 0) { throw 'Frontend build failed.' } } finally { Pop-Location }
}
$env:NUGET_PACKAGES = Join-Path $hccRoot '.packages'
$release = Join-Path $hccRoot ('artifacts\lite-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
$target = Join-Path $release 'HCC'
foreach ($item in @(@('HccLongPhu.csproj', $target), @('QuanTri\HccQuanTri.csproj', (Join-Path $target 'HeThong')))) {
    $project = Join-Path $hccRoot $item[0]
    & dotnet restore $project --runtime win-x64 --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    & dotnet publish $project --configuration Release --runtime win-x64 --self-contained true --no-restore --output $item[1]
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
}
Get-ChildItem -LiteralPath $target -Recurse -File | Where-Object { $_.Extension -in '.pdb', '.xml' -or $_.Name -like 'appsettings*.json' -or $_.Name -eq 'cleanup-agent.json' } | Remove-Item
Copy-Item -LiteralPath (Join-Path $hccRoot 'Lite\appsettings.json'), (Join-Path $hccRoot 'Lite\HUONG-DAN.txt') -Destination $target
Copy-Item -LiteralPath (Join-Path $frontend 'dist-lite') -Destination (Join-Path $target 'Web') -Recurse
[ordered]@{ salt = [Convert]::ToBase64String($salt); hash = [Convert]::ToBase64String($hash); iterations = 600000 } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $target 'HeThong\mat-khau-goc.json') -Encoding utf8NoBOM
Get-ChildItem -LiteralPath $target -Recurse -File | Sort-Object FullName | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), [IO.Path]::GetRelativePath($target, $_.FullName)
} | Set-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt') -Encoding utf8
Compress-Archive -LiteralPath $target -DestinationPath (Join-Path $release 'HCC-ban-nhe.zip')
Write-Output $release
