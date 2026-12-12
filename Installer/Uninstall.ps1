$install = Join-Path $env:LOCALAPPDATA 'Programs\Snap Quest Photo Print'
$start = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Snap Quest Photo Print'
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Snap Quest Photo Print.lnk'
Add-Type -AssemblyName PresentationFramework
if ([System.Windows.MessageBox]::Show('Remove Snap Quest Photo Print? Local jobs and settings will be kept.','Uninstall Snap Quest Photo Print','YesNo','Question') -ne 'Yes') { exit 0 }
Remove-Item -LiteralPath $desktop -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $start -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $install -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SnapQuestPhotoPrint' -Recurse -Force -ErrorAction SilentlyContinue
