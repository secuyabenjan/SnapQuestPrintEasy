$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $projectRoot 'SnapQuestPhotoPrint.csproj'
$out = [IO.Path]::GetFullPath((Join-Path $projectRoot 'outputs\verification'))
New-Item -ItemType Directory -Force -Path $out | Out-Null
$buildDir = Join-Path $projectRoot 'outputs\build'
dotnet build $project -c Release -o $buildDir
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
$exe = Join-Path $buildDir 'Snap Quest Photo Print.exe'
$version = ([string]([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version).Trim()
if ((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -ne $version) { throw "The exe does not carry version $version." }
$geom = Join-Path $out 'geometry-checks.json'
$p = Start-Process -FilePath $exe -ArgumentList @('--verify-geometry',"`"$geom`"") -Wait -PassThru
if ($p.ExitCode -ne 0) { Get-Content $geom; throw 'Geometry checks failed.' }
$p = Start-Process -FilePath $exe -ArgumentList @('--verify-export',"`"$out`"") -Wait -PassThru
if ($p.ExitCode -ne 0) { Get-Content (Join-Path $out 'export-checks.json'); throw 'Export checks failed.' }
$p = Start-Process -FilePath $exe -ArgumentList @('--verify-ui',"`"$out`"") -Wait -PassThru
if ($p.ExitCode -ne 0) { Get-Content (Join-Path $out 'ui-checks.json'); throw 'Screen checks failed.' }
if (Get-Command pdfinfo -ErrorAction SilentlyContinue) {
  $info = pdfinfo (Join-Path $out 'mixed-size-proof.pdf') | Out-String
  if ($info -notmatch '595\.276 x 841\.89 pts \(A4\)') { throw "PDF page size did not validate as A4:`n$info" }
}
Write-Host "Geometry and PDF verification passed. Results: $out"
