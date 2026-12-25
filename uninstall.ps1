# Removes Taskbar Usage AI, its shortcuts and its settings. Your Claude and Codex logins are not touched.
$ErrorActionPreference = 'Stop'
$id = 'taskbar-usage-ai'
Set-Location $env:TEMP

$quit = $null
if ([Threading.EventWaitHandle]::TryOpenExisting("$id.quit", [ref]$quit)) { [void]$quit.Set(); $quit.Dispose(); Start-Sleep 2 }

$paths = @(
    (Join-Path ([Environment]::GetFolderPath('Programs')) 'Taskbar Usage AI.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Startup')) "$id.lnk"),
    (Join-Path $env:APPDATA $id),
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$id",
    (Join-Path $env:LOCALAPPDATA "Programs\$id"))
foreach ($path in $paths) { if (Test-Path $path) { Remove-Item $path -Recurse -Force } }
Write-Host 'Taskbar Usage AI was removed.'
