Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

function New-Scene([string]$path,[int]$w,[int]$h,[bool]$portrait) {
  $bmp = [System.Drawing.Bitmap]::new($w,$h)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
  $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $sky = [System.Drawing.Drawing2D.LinearGradientBrush]::new([System.Drawing.Rectangle]::new(0,0,$w,$h),[System.Drawing.Color]::FromArgb(255,60,118,154),[System.Drawing.Color]::FromArgb(255,241,180,126),90)
  $g.FillRectangle($sky,0,0,$w,$h)
  $sun = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(220,255,218,155))
  $g.FillEllipse($sun,[int]($w*.66),[int]($h*.2),[int]($h*.18),[int]($h*.18))
  $mount = [System.Drawing.Drawing2D.GraphicsPath]::new()
  $mount.AddPolygon([System.Drawing.Point[]]@([System.Drawing.Point]::new(0,[int]($h*.72)),[System.Drawing.Point]::new([int]($w*.28),[int]($h*.25)),[System.Drawing.Point]::new([int]($w*.48),[int]($h*.66)),[System.Drawing.Point]::new([int]($w*.72),[int]($h*.31)),[System.Drawing.Point]::new($w,[int]($h*.73)),[System.Drawing.Point]::new($w,$h),[System.Drawing.Point]::new(0,$h)))
  $g.FillPath([System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255,41,77,77)),$mount)
  $hill = [System.Drawing.Drawing2D.LinearGradientBrush]::new([System.Drawing.Rectangle]::new(0,[int]($h*.65),$w,[int]($h*.35)),[System.Drawing.Color]::FromArgb(255,42,92,71),[System.Drawing.Color]::FromArgb(255,20,48,42),90)
  $g.FillEllipse($hill,[int](-$w*.2),[int]($h*.64),[int]($w*1.5),[int]($h*.65))
  $water = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(65,212,229,216))
  for($i=0;$i -lt 22;$i++){ $yy=[int]($h*.75+$i*$h*.009); $xx=[int]($w*(.08+($i%5)*.12)); $ww=[int]($w*(.2+($i%4)*.08)); $g.FillRectangle($water,$xx,$yy,$ww,[Math]::Max(2,[int]($h*.003))) }
  $font = [System.Drawing.Font]::new('Segoe UI', [Math]::Max(22,[int]($w*.028)), [System.Drawing.FontStyle]::Bold)
  $brush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(225,255,250,232))
  $g.DrawString('SAMPLE PHOTO',$font,$brush,[System.Drawing.PointF]::new([int]($w*.06),[int]($h*.07)))
  $g.Dispose()
  $bmp.Save($path,[System.Drawing.Imaging.ImageFormat]::Jpeg)
  $bmp.Dispose()
}

New-Scene (Join-Path $root 'sample-portrait.jpg') 1200 1800 $true
New-Scene (Join-Path $root 'sample-landscape.jpg') 1800 1200 $false
