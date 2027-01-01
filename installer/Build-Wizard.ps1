param([string]$Wix='wix.exe',[string]$AppExe='artifacts\portable\DualWave.exe',[string]$OutDir='artifacts\wizard')
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot\.."
$exe=(Resolve-Path $AppExe).Path
if ((Get-Item $exe).VersionInfo.ProductVersion -ne '0.3.0') {throw 'Expected DualWave 0.3.0'}
$out=(New-Item -ItemType Directory -Force $OutDir).FullName
$temp=(New-Item -ItemType Directory -Force 'artifacts\wizard-obj').FullName
Add-Type -AssemblyName System.Drawing
$bmp=[Drawing.Bitmap]::new(1640,344,[Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g=[Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode='AntiAlias'
$g.TextRenderingHint='AntiAliasGridFit'
$bg=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,1640,344),[Drawing.Color]::FromArgb(12,18,40),[Drawing.Color]::FromArgb(46,38,124),12.0)
$g.FillRectangle($bg,0,0,1640,344)
foreach($i in 0..38){
 $p=$i/38
 $pen=[Drawing.Pen]::new([Drawing.Color]::FromArgb(195,[int](50+142*$p),[int](218-106*$p),255),2.1)
 $pts=foreach($x in 0..260){
    $t=$x/260
    $y=180+134*[Math]::Sin(8*$t+1.9*$p)*[Math]::Sin(3.6*$t)+78*($p-0.5)
    [Drawing.PointF]::new(690+4*$x,$y)
 }
 $g.DrawLines($pen,[Drawing.PointF[]]$pts)
 $pen.Dispose()
}
$icon=[Drawing.Icon]::new((Resolve-Path 'src\DualWave.App\DualWave.ico').Path,128,128)
$g.DrawIcon($icon,[Drawing.Rectangle]::new(90,108,128,128))
$font=[Drawing.Font]::new('Segoe UI Semibold',78,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
$g.DrawString('DualWave',$font,[Drawing.Brushes]::White,237,90)
$sub=[Drawing.Font]::new('Segoe UI',32,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
$light=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(173,205,255))
$g.DrawString('0.3.0    /    Windows x64',$sub,$light,248,191)
$banner=Join-Path $temp 'Wave.bmp'
$bmp.Save($banner,[Drawing.Imaging.ImageFormat]::Bmp)
foreach($obj in $light,$sub,$font,$icon,$bg,$g,$bmp){$obj.Dispose()}
& $Wix build installer/Wizard.wxs -arch x64 -d "AppExe=$exe" -d "Banner=$banner" -cc "$temp\cab" -intermediateFolder "$temp\work" -pdbtype none -o "$out\DualWave-Setup.msi"
if ($LASTEXITCODE) {throw 'WiX build failed'}
