[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory=$true)][string]$AppDirectory,
    [string]$DesktopDirectory = [Environment]::GetFolderPath('DesktopDirectory')
)
$ErrorActionPreference = 'Stop'
$hccDirectory = (Resolve-Path -LiteralPath $AppDirectory).Path
$exePath = Join-Path $hccDirectory 'HccLongPhu.exe'
$configPath = Join-Path $hccDirectory 'appsettings.json'
if (!(Test-Path -LiteralPath $exePath -PathType Leaf) -or !(Test-Path -LiteralPath $configPath -PathType Leaf)) {
    throw 'App EXE/configuration missing. Select the actual unpacked app folder.'
}
if (!(Test-Path -LiteralPath $DesktopDirectory -PathType Container)) { throw 'Desktop directory does not exist.' }
$shortcutPath = Join-Path (Resolve-Path -LiteralPath $DesktopDirectory).Path 'Trung tâm HCC Long Phú.lnk'
if (Test-Path -LiteralPath $shortcutPath) {
    $shell = New-Object -ComObject WScript.Shell
    $existing = $shell.CreateShortcut($shortcutPath)
    if ($existing.TargetPath -ne $exePath) { throw 'A shortcut with this name already points elsewhere; it was preserved.' }
    Write-Output "Existing app shortcut preserved: $shortcutPath"
    return
}
if ($PSCmdlet.ShouldProcess($shortcutPath, 'Create HCC app shortcut with embedded icon')) {
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($shortcutPath)
    $shortcut.TargetPath = $exePath
    $shortcut.WorkingDirectory = $hccDirectory
    $shortcut.IconLocation = "$exePath,0"
    $shortcut.Description = 'Trung tâm HCC Long Phú'
    $shortcut.WindowStyle = 3
    $shortcut.Save()
    Write-Output "Created: $shortcutPath"
}
