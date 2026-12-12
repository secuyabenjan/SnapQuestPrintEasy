$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$project = Join-Path $projectRoot 'SnapQuestPhotoPrint.csproj'
$publishDir = [IO.Path]::GetFullPath((Join-Path $projectRoot '..\outputs\publish'))
$installerDir = [IO.Path]::GetFullPath((Join-Path $projectRoot '..\outputs\installer'))
New-Item -ItemType Directory -Force -Path $publishDir,$installerDir | Out-Null
dotnet restore $project --ignore-failed-sources
dotnet publish $project -c Release --no-restore -o $publishDir
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
$iscc = @('C:\Program Files (x86)\Inno Setup 6\ISCC.exe','C:\Program Files\Inno Setup 6\ISCC.exe') | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($iscc) {
  & $iscc "/DPublishDir=$publishDir" "/O$installerDir" (Join-Path $projectRoot 'Installer\SnapQuestPhotoPrint.iss')
  if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compile failed.' }
} else {
  $iexpress = Join-Path $env:WINDIR 'System32\iexpress.exe'
  if (-not (Test-Path $iexpress)) { Write-Host 'Installer compiler not found. Published files and install scripts are ready.' }
  else {
    $stage = Join-Path $installerDir 'stage'
    $fullStage = [IO.Path]::GetFullPath($stage);$fullInstaller = [IO.Path]::GetFullPath($installerDir)+[IO.Path]::DirectorySeparatorChar
    if (-not $fullStage.StartsWith($fullInstaller,[StringComparison]::OrdinalIgnoreCase)) { throw 'Installer staging path escaped the installer output directory.' }
    if (Test-Path $fullStage) { Remove-Item -LiteralPath $fullStage -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $stage | Out-Null
    Copy-Item -Path (Join-Path $publishDir '*') -Destination $stage -Recurse -Force
    Copy-Item (Join-Path $projectRoot 'Installer\Install.ps1') $stage
    Copy-Item (Join-Path $projectRoot 'Installer\Uninstall.ps1') $stage
    Copy-Item (Join-Path $projectRoot 'Installer\Setup.cmd') $stage
    $fileNames=Get-ChildItem -LiteralPath $stage -File | Sort-Object Name
    $fileSection=for($i=0;$i -lt $fileNames.Count;$i++){"%FILE$i%="}
    $nameSection=for($i=0;$i -lt $fileNames.Count;$i++){"FILE$i=`"$($fileNames[$i].Name)`""}
    $sedPath=Join-Path $installerDir 'SnapQuestPhotoPrint.sed'
    $sed=@"
[Version]
Class=IEXPRESS
SEDVersion=3
[Options]
PackagePurpose=InstallApp
ShowInstallProgramWindow=1
HideExtractAnimation=1
UseLongFileName=1
InsideCompressed=1
CAB_FixedSize=0
CAB_ResvCodeSigning=0
RebootMode=N
InstallPrompt=Install Snap Quest Photo Print?
DisplayLicense=
FinishMessage=Snap Quest Photo Print setup finished.
TargetName=%TargetName%
FriendlyName=%FriendlyName%
AppLaunched=cmd.exe /c Setup.cmd
PostInstallCmd=<None>
AdminQuietInstCmd=
UserQuietInstCmd=
SourceFiles=SourceFiles
[SourceFiles]
SourceFiles0=$stage\
[SourceFiles0]
$($fileSection -join "`r`n")
[Strings]
TargetName="$installerDir\SnapQuestPhotoPrint-Setup.exe"
FriendlyName="Snap Quest Photo Print Setup"
$($nameSection -join "`r`n")
"@
    Set-Content -LiteralPath $sedPath -Value $sed -Encoding ASCII
    & $iexpress /N /Q $sedPath
    if ($LASTEXITCODE -ne 0) { throw 'IExpress setup package creation failed.' }
    Compress-Archive -Path (Join-Path $publishDir '*') -DestinationPath (Join-Path $installerDir 'SnapQuestPhotoPrint-Portable.zip') -Force
  }
}
Write-Host "Published to $publishDir"
