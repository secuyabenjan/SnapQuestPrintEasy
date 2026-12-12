$ErrorActionPreference = 'Stop'
$runtime = (& dotnet --list-runtimes 2>$null | Out-String)
if ($LASTEXITCODE -ne 0 -or $runtime -notmatch 'Microsoft\.WindowsDesktop\.App 10\.') {
  Add-Type -AssemblyName PresentationFramework
  [System.Windows.MessageBox]::Show('Install the .NET 10 Desktop Runtime, then run setup again. The installer works offline and does not download runtimes.','Snap Quest Photo Print setup','OK','Information') | Out-Null
  exit 1
}
$install = Join-Path $env:LOCALAPPDATA 'Programs\Snap Quest Photo Print'
$start = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Snap Quest Photo Print'
New-Item -ItemType Directory -Force -Path $install,$start | Out-Null
$source = Split-Path -Parent $MyInvocation.MyCommand.Path
Get-ChildItem -LiteralPath $source -Force | Where-Object Name -NotIn @('Install.ps1','Setup.cmd','SnapQuestPhotoPrint.sed') | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $install -Recurse -Force }
$exe = Join-Path $install 'Snap Quest Photo Print.exe'
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut((Join-Path $start 'Snap Quest Photo Print.lnk'));$shortcut.TargetPath=$exe;$shortcut.WorkingDirectory=$install;$shortcut.Save()
$desktop = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'Snap Quest Photo Print.lnk'));$desktop.TargetPath=$exe;$desktop.WorkingDirectory=$install;$desktop.Save()
$uninstall = Join-Path $install 'Uninstall.ps1'
Copy-Item (Join-Path $source 'Uninstall.ps1') $uninstall -Force
$key='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SnapQuestPhotoPrint'
New-Item -Path $key -Force | Out-Null
Set-ItemProperty $key DisplayName 'Snap Quest Photo Print'
Set-ItemProperty $key DisplayVersion (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
Set-ItemProperty $key Publisher 'SnapQuest'
Set-ItemProperty $key InstallLocation $install
Set-ItemProperty $key UninstallString "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$uninstall`""
Start-Process $exe
