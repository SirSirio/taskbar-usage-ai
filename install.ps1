# Installs or updates Taskbar Usage AI for the current user. No administrator rights needed.
#   irm https://raw.githubusercontent.com/SirSirio/taskbar-usage-ai/main/install.ps1 | iex
# From a downloaded copy it installs that copy; otherwise it downloads the latest release.
param([switch]$NoStart)

& {
    param($here, $noStart)
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    $id = 'taskbar-usage-ai'
    $dir = Join-Path $env:LOCALAPPDATA "Programs\$id"
    if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'This widget needs Windows 11.' }

    $temp = $null
    try {
        if ($here -and (Test-Path (Join-Path $here 'src\App.cs'))) { $from = $here }
        else {
            Write-Host 'Downloading...'
            [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
            $temp = Join-Path ([IO.Path]::GetTempPath()) "$id-$([guid]::NewGuid().ToString('N'))"
            New-Item -ItemType Directory $temp | Out-Null
            Invoke-WebRequest "https://github.com/SirSirio/$id/releases/latest/download/$id.zip" -OutFile "$temp\app.zip" -UseBasicParsing
            Expand-Archive "$temp\app.zip" "$temp\app"
            $from = "$temp\app"
        }

        # Close a running copy before replacing its files.
        $quit = $null
        if ([Threading.EventWaitHandle]::TryOpenExisting("$id.quit", [ref]$quit)) { [void]$quit.Set(); $quit.Dispose(); Start-Sleep 2 }

        if ($from -ne $dir) {
            New-Item -ItemType Directory $dir -Force | Out-Null
            foreach ($old in 'src', 'assets') { if (Test-Path "$dir\$old") { Remove-Item "$dir\$old" -Recurse -Force } }
            foreach ($item in 'src', 'assets', "$id.ps1", 'install.ps1', 'uninstall.ps1', 'README.md', 'LICENSE') { Copy-Item "$from\$item" $dir -Recurse -Force }
        }

        $ps = "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
        & $ps -NoProfile -ExecutionPolicy Bypass -File "$dir\$id.ps1" -ShortcutOnly
        if ($LASTEXITCODE) { throw 'Could not create the shortcut.' }
        Copy-Item "$dir\$id.lnk" (Join-Path ([Environment]::GetFolderPath('Programs')) 'Taskbar Usage AI.lnk') -Force

        # Entry in Settings > Apps > Installed apps.
        $key = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$id"
        New-Item $key -Force | Out-Null
        $values = @{
            DisplayName = 'Taskbar Usage AI'; Publisher = 'SirSirio'; DisplayIcon = "$dir\assets\icon.ico"; InstallLocation = $dir
            URLInfoAbout = "https://github.com/SirSirio/$id"
            UninstallString = "`"$ps`" -NoProfile -ExecutionPolicy Bypass -File `"$dir\uninstall.ps1`""
        }
        foreach ($name in $values.Keys) { Set-ItemProperty $key $name $values[$name] }
        foreach ($name in 'NoModify', 'NoRepair') { Set-ItemProperty $key $name 1 -Type DWord }

        if (-not $noStart) { Start-Process "$dir\$id.lnk" }
        Write-Host 'Installed. The widget appears on the taskbar in about 10 seconds.' -ForegroundColor Green
        Write-Host 'Click it for details and settings. Next time, start it from the Start menu: Taskbar Usage AI.'
    }
    finally { if ($temp -and (Test-Path $temp)) { Remove-Item $temp -Recurse -Force } }
} $PSScriptRoot $NoStart
