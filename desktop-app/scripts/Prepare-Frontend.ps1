[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$hccRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$repoRoot = [IO.Path]::GetFullPath((Join-Path $hccRoot '..'))
$sourceDirectory = Join-Path $hccRoot 'artifacts\frontend-desktop-source'
$files = @(
    'frontend/src/layouts/MainLayout/MainLayout.tsx',
    'frontend/src/layouts/MainLayout/MainLayout.module.css',
    'frontend/src/utils/desktopMode.ts',
    'frontend/src/pages/ChatPage/ChatPage.module.css',
    'frontend/src/components/chat/EmptyState/EmptyState.module.css',
    'frontend/src/components/chat/ChatInput/ChatInput.module.css'
)
foreach ($relative in $files) {
    $destination = Join-Path $sourceDirectory $relative
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoRoot $relative) -Destination $destination
}
Push-Location -LiteralPath $repoRoot
try {
    $tracked = $files | Where-Object { $_ -ne 'frontend/src/utils/desktopMode.ts' }
    $diff = & git diff --binary -- @tracked
    if ($LASTEXITCODE -ne 0) { throw 'Cannot prepare scoped frontend patch.' }
    $newFile = 'frontend/src/utils/desktopMode.ts'
    $lines = [IO.File]::ReadAllLines((Join-Path $repoRoot $newFile))
    $newDiff = @("diff --git a/$newFile b/$newFile", 'new file mode 100644', '--- /dev/null', "+++ b/$newFile", "@@ -0,0 +1,$($lines.Length) @@")
    $newDiff += $lines | ForEach-Object { '+' + $_ }
    [IO.File]::WriteAllText((Join-Path $sourceDirectory 'frontend-desktop-mode.patch'),
        (($diff + $newDiff) -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
} finally { Pop-Location }
@'
# Frontend desktop mode — chuẩn bị, chưa triển khai

Chỉ 6 file trong allowlist: shared MainLayout + session desktop mode + CSS Chat desktop.
Không đổi routes.constants.ts, Header/PublicNavigation, backend, Docker, BAT hoặc template.
Kiểm tra source/contract server và git apply --check trước khi áp dụng patch. Đối chiếu diff
với thay đổi đang có trên server; không ghi đè file chỉ vì tên khớp. Release frontend là bước
riêng, cần phê duyệt image/container chính xác sau kiểm tra. Không chạy Docker từ gói này.
Backup 5 file đang có và ghi nhận file desktopMode.ts mới; rollback bằng bản backup hoặc
patch reverse đã kiểm tra. Không reset/checkout cả repo. Gói không chứa .env/khóa/server docs.
'@ | Set-Content -LiteralPath (Join-Path $sourceDirectory 'README.md') -Encoding utf8
$hashes = $files | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash -LiteralPath (Join-Path $sourceDirectory $_) -Algorithm SHA256).Hash.ToLowerInvariant(), $_
}
Set-Content -LiteralPath (Join-Path $sourceDirectory 'SHA256SUMS.txt') -Value $hashes -Encoding utf8
Write-Output $sourceDirectory
