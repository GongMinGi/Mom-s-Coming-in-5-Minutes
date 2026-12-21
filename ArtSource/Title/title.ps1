using namespace System.Windows
using namespace System.Windows.Media
using namespace System.Windows.Media.Imaging
param([string] $Fonts = (Join-Path $HOME Downloads), [switch] $LogoOnly, [double] $WideX=700,
      [double] $WideY=214, [double] $WideScale=.90)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore
$dir=Join-Path $PSScriptRoot '../../Assets/Title' -Resolve
$bold=[GlyphTypeface]::new([uri](Join-Path $Fonts 'CookieRun Bold.ttf'))
$black=[GlyphTypeface]::new([uri](Join-Path $Fonts 'CookieRun Black.ttf'))
$clock=[BitmapFrame]::Create([uri](Join-Path $PSScriptRoot 'Alarm.png'))
$bg=[BitmapFrame]::Create([uri](Join-Path $dir 'TitleBackground_Wide.png'))
function brush([string]$hex){ [SolidColorBrush]::new([ColorConverter]::ConvertFromString('#'+$hex)) }
function ink([string]$hex,$width){
    $pen=[Pen]::new((brush $hex),$width)
    $pen.LineJoin='Round';$pen.StartLineCap='Round';$pen.EndLineCap='Round'
    $pen
}
function ramp([string[]]$cols,[double[]]$stops){
    $b=[LinearGradientBrush]::new();$b.StartPoint=[Point]::new(.5,0);$b.EndPoint=[Point]::new(.5,1)
    for($i=0;$i -lt $cols.Length;$i++){
        $b.GradientStops.Add([GradientStop]::new([ColorConverter]::ConvertFromString('#'+$cols[$i]),$stops[$i]))
    };$b
}
function glyph($ch,$font,$size,$x,$top,$sx=1,$tilt=0){
    $id=$font.CharacterToGlyphMap[[int][char]$ch]
    if(!$id){throw "Missing glyph $ch"}
    $path=$font.GetGlyphOutline($id,$size,$size).Clone()
    $bb=$path.Bounds
    $tr=[Matrix]::Identity
    $tr.Translate(-$bb.X,-$bb.Y);$tr.Scale($sx,1)
    $tr.RotateAt($tilt,($bb.Width*$sx/2),($bb.Height/2))
    $tr.Translate($x,$top)
    $path.Transform=[MatrixTransform]::new($tr)
    $path
}
function shape($data,$fill,$edge=$null){$dc.DrawGeometry($fill,$edge,[Geometry]::Parse($data))}
function saveDrawing($layer,$w,$h,$name){
    [RenderOptions]::SetBitmapScalingMode($layer,[BitmapScalingMode]::HighQuality)
    $bitmap=[RenderTargetBitmap]::new($w,$h,96,96,[PixelFormats]::Pbgra32)
    $bitmap.Render($layer)
    $output=[PngBitmapEncoder]::new()
    $output.Frames.Add([BitmapFrame]::Create($bitmap))
    $stream=[IO.File]::Open((Join-Path $dir $name),[IO.FileMode]::Create)
    try{$output.Save($stream)} finally{$stream.Dispose()}
}
$line1=@(
    glyph '엄' $bold 201 0 0
    glyph '마' $bold 201 183 3
    glyph '오' $bold 201 394 2
    glyph '기' $bold 201 549 2
)
$line2=@(
    glyph '5' $black 395 3 213 1.062 -2
    glyph '분' $bold 238 227 198
    glyph '전' $bold 238 444 201
    glyph '!' $bold 238 660 201 1.22 6
)
$deep=brush '201431'
$night=brush '241B40'
$cream=brush 'FFF8DD'
$gold=brush 'FFBE24'
$snow=ramp @('FFFFFF','FFFFFF','E3E8F9') @(0,.82,1)
$red=ramp @('FF4937','FA2626','EE1422','D80D22') @(0,.39,.78,1)
$plate=ramp @('463461','302348','281A39') @(0,.5,1)
$visual=[DrawingVisual]::new()
$dc=$visual.RenderOpen()
if($LogoOnly){
    $dc.PushTransform([TranslateTransform]::new(853,215))
}else{
    $dc.PushTransform([TranslateTransform]::new($WideX,$WideY))
    $dc.PushTransform([ScaleTransform]::new($WideScale,$WideScale))
}
$dc.PushTransform([RotateTransform]::new(-8.5))
$tag='M -27,-29 L 147,-29 177,-49 176,-29 490,-29 538,-48 538,-29 751,-29 736,92 773,75 746,170 771,159 729,297 746,290 726,433 667,444 678,466 363,467 284,491 288,471 219,482 Q 185,544 66,541 L -22,539 -23,423 -43,437 -27,216 -42,226 -29,148 -40,152 Z'
$dc.PushTransform([TranslateTransform]::new(3,17))
shape $tag (brush '432344') (ink '1F1231' 27)
$dc.Pop()
shape $tag $gold (ink '201331' 31)
shape $tag $plate (ink 'FFBA24' 16)
shape 'M 55,-32 L 156,-32 165,-37 158,-27 51,-27 Z M 210,-32 L 454,-32 409,-27 204,-27 Z M 621,-32 L 754,-32 744,31 742,-22 Z' $cream
shape 'M 754,225 L 839,180 802,226 844,222 720,299 761,248 732,251 Z' $gold (ink '211635' 10)
shape 'M 773,143 L 820,115 785,162 763,174 Z M 789,298 L 826,301 779,322 757,318 Z' $cream (ink '241935' 8)
shape 'M -39,270 L -118,315 -76,319 -108,363 -22,303 -67,303 Z' $gold (ink '211635' 9)
$clock=[TransformedBitmap]::new($clock,[ScaleTransform]::new((470/$clock.PixelWidth),(470/$clock.PixelHeight)))
$dc.DrawImage($clock,[Rect]::new(-151,-162,235,235))
function drawLetters($paths,$color,$accent,$outer){
    $dc.PushTransform([TranslateTransform]::new(3,13))
    foreach($g in $paths){$dc.DrawGeometry($deep,(ink '180F2C' $outer),$g)}
    $dc.Pop()
    foreach($g in $paths){$dc.DrawGeometry($deep,(ink '1F152F' $outer),$g)}
    if($accent){
        foreach($g in $paths){$dc.DrawGeometry($cream,(ink 'FFF7DA' 13),$g)}
    }
    foreach($g in $paths){
        $dc.PushTransform([TranslateTransform]::new(0,4))
        $side=if($accent){'A50A25'}else{'A9A5CB'}
        $dc.DrawGeometry((brush $side),$null,$g)
        $dc.Pop()
        $dc.DrawGeometry($color,$null,$g)
    }
}
drawLetters $line1 $snow $false 25
drawLetters $line2 $red $true 33
$dc.PushClip($line2[0])
$dc.PushOpacity(.15)
for($row=0;$row -lt 12;$row++){
    $r=0.55+$row*.31
    for($k=-1;$k -lt 21;$k++){
        $dc.DrawEllipse((brush '78032C'),$null,[Point]::new(($k*11+($row%2)*5.5),(394+$row*10)),$r,$r)
    }
}
$dc.Pop();$dc.Pop()
$dc.PushOpacity(.7)
shape 'M 17,253 Q 8,228 24,226 L 96,224 Q 106,224 98,228 L 34,233 Q 22,233 21,251 Q 19,256 17,253 Z M 109,225 Q 114,222 124,224 Q 128,227 114,228 Q 108,228 109,225 Z' $cream
$dc.Pop()
$dc.Pop();$dc.Pop()
if(!$LogoOnly){$dc.Pop()}
$dc.Close()
$design=$visual.Drawing
function makeFrame([double]$scale,[string]$path){
    $frame=[DrawingVisual]::new()
    $c=$frame.RenderOpen()
    $c.PushTransform([ScaleTransform]::new($scale,$scale))
    $c.DrawImage($bg,[Rect]::new(0,0,2560,1440))
    $c.DrawDrawing($design);$c.Pop();$c.Close()
    saveDrawing $frame (2560*$scale) (1440*$scale) $path
}
if(!$LogoOnly){
    saveDrawing $visual 2560 1440 'TitleOverlay_Wide.png'
    makeFrame 1 'TitleScreen_Wide.png'
    return
}
$bounds=$design.Bounds
$logo=[DrawingVisual]::new()
$c=$logo.RenderOpen()
$c.PushTransform([ScaleTransform]::new(2,2))
$c.PushTransform([TranslateTransform]::new((12-$bounds.Left),(12-$bounds.Top)))
$c.DrawDrawing($design)
$c.Pop();$c.Pop();$c.Close()
saveDrawing $logo ([Math]::Ceiling(2*($bounds.Width+24))) ([Math]::Ceiling(2*($bounds.Height+24))) 'TitleLogo.png'
Write-Output "Logo bounds at 2560 x 1440  $bounds"
