# Starts the widget. The C# source in src\ is compiled in memory; no .exe is made.
#   -Demo safe|fast|out   show sample numbers instead of your real limits
#   -ShortcutOnly         only write the shortcut (used by the installer)
#Requires -PSEdition Desktop
param([ValidateSet('safe', 'fast', 'out')][string]$Demo, [switch]$ShortcutOnly)
$ErrorActionPreference = 'Stop'

try {
    if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'This widget needs Windows 11.' }

    # Rewritten on every start, so it still works after the folder has moved.
    $link = Join-Path $PSScriptRoot 'taskbar-usage-ai.lnk'
    $s = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
    $s.TargetPath = "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
    $s.Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    $s.WorkingDirectory = $env:USERPROFILE
    $s.IconLocation = Join-Path $PSScriptRoot 'assets\icon.ico'
    $s.WindowStyle = 7
    $s.Description = 'Claude and Codex usage on the taskbar'
    $s.Save()
    $startup = Join-Path ([Environment]::GetFolderPath('Startup')) 'taskbar-usage-ai.lnk'
    if (Test-Path $startup) { Copy-Item $link $startup -Force }
    if ($ShortcutOnly) { return }

    $source = Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter *.cs | ForEach-Object { $_.FullName }
    Add-Type -Path $source -ReferencedAssemblies @(
        'System.Core', 'System.Net.Http', 'System.Web.Extensions', 'System.Xaml', 'System.Drawing', 'System.Windows.Forms',
        'WindowsBase', 'PresentationCore', 'PresentationFramework', 'UIAutomationClient', 'UIAutomationTypes')
    [TaskbarUsage.App]::Run($PSScriptRoot, $(if ($Demo) { $Demo } else { [NullString]::Value }))
}
catch {
    if ($ShortcutOnly) { throw }
    # The window is hidden, so say what went wrong in a message box.
    Add-Type -AssemblyName System.Windows.Forms
    [void][System.Windows.Forms.MessageBox]::Show("Taskbar Usage AI could not start.`n`n$($_.Exception.Message)", 'Taskbar Usage AI')
    exit 1
}
