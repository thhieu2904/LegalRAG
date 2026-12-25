# Builds the lite edition as one installer, CaiDat-HCC.exe. No Docker, no data inside.
[CmdletBinding()]
param([string]$PasswordFile, [string]$InnoSetup, [switch]$SkipFrontend)
$ErrorActionPreference = 'Stop'
$hccRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$frontend = [IO.Path]::GetFullPath((Join-Path $hccRoot '..\frontend'))
if (!$PasswordFile) { $PasswordFile = Join-Path $hccRoot '..\docs\operations.local\hcc-lite-mat-khau-goc.txt' }
if (!$InnoSetup) { $InnoSetup = Join-Path $hccRoot 'artifacts\inno-setup-7.1.1\ISCC.exe' }
if (!(Test-Path -LiteralPath $InnoSetup)) { throw 'Inno Setup 7 is needed; pass the path of ISCC.exe with -InnoSetup.' }
# The shipped password is the last line of a file outside git. Only its hash enters the package.
$password = Get-Content -LiteralPath $PasswordFile -Encoding utf8 | Where-Object { $_.Trim() } | Select-Object -Last 1
if (!$password -or $password.Trim().Length -lt 8) { throw 'The shipped password needs at least 8 characters.' }
$salt = [Security.Cryptography.RandomNumberGenerator]::GetBytes(16)
$hash = [Security.Cryptography.Rfc2898DeriveBytes]::Pbkdf2($password.Trim().Normalize(), $salt, 600000, [Security.Cryptography.HashAlgorithmName]::SHA256, 32)

$env:NUGET_PACKAGES = Join-Path $hccRoot '.packages'
$built = Get-Date
# The build time is the version, so two installers never share one. Each part must stay below 65536.
$version = '{0}.{1}.{2}.{3}' -f $built.Year, $built.Month, $built.Day, ($built.Hour * 100 + $built.Minute)

# A failing test stops here, before anything is packaged. The cleanup tests refuse to work under
# the Windows user folder, so they get a temporary folder of their own.
$windowsTemp = $env:TEMP, $env:TMP
$env:TEMP = $env:TMP = Join-Path $hccRoot 'artifacts\tmp-policy-tests'
[void](New-Item -ItemType Directory -Path $env:TEMP -Force)
try {
    & dotnet run --project (Join-Path $hccRoot 'Tests\PolicyTests.csproj') --configuration Release
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed; nothing was packaged.' }
} finally { $env:TEMP, $env:TMP = $windowsTemp }

if (!$SkipFrontend) {
    Push-Location -LiteralPath $frontend
    try { & npm run build:lite; if ($LASTEXITCODE -ne 0) { throw 'Frontend build failed.' } } finally { Pop-Location }
}
$release = Join-Path $hccRoot ('artifacts\lite-' + $built.ToString('yyyyMMdd-HHmmss'))
$target = Join-Path $release 'HCC'
$system = Join-Path $target 'HeThong'
[void](New-Item -ItemType Directory -Path $system -Force)
foreach ($item in @(@('HccLongPhu.csproj', 'HccLongPhu.exe', $target), @('QuanTri\HccQuanTri.csproj', 'HccQuanTri.exe', $system))) {
    $project = Join-Path $hccRoot $item[0]
    & dotnet restore $project --runtime win-x64 --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    & dotnet publish $project --configuration Release --runtime win-x64 --self-contained true --no-restore -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -p:DebugType=none "-p:Version=$version" --output (Join-Path $release 'build')
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    # One file per app; the WebView2 loader is the only library that stays outside.
    Copy-Item -LiteralPath (Join-Path $release "build\$($item[1])") -Destination $item[2]
    Copy-Item -LiteralPath (Join-Path $release 'build\WebView2Loader.dll') -Destination $system -Force
    Remove-Item -LiteralPath (Join-Path $release 'build') -Recurse
}
Copy-Item -LiteralPath (Join-Path $hccRoot 'Lite\appsettings.json'), (Join-Path $hccRoot 'Lite\HUONG-DAN.txt') -Destination $system
Copy-Item -LiteralPath (Join-Path $frontend 'dist-lite') -Destination (Join-Path $system 'Web') -Recurse
[ordered]@{ salt = [Convert]::ToBase64String($salt); hash = [Convert]::ToBase64String($hash); iterations = 600000 } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $system 'mat-khau-goc.json') -Encoding utf8NoBOM
Get-ChildItem -LiteralPath $target -Recurse -File | Sort-Object FullName | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), [IO.Path]::GetRelativePath($target, $_.FullName)
} | Set-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt') -Encoding utf8
& $InnoSetup /Qp "/DNguon=$target" "/DPhienBan=$version" "/O$release" (Join-Path $hccRoot 'Lite\CaiDat.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
Write-Output "Version $version" $release
