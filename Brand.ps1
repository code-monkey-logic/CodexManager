# run with pwsh -STA
Add-Type -AssemblyName PresentationCore,WindowsBase
$visual = [Windows.Media.DrawingVisual]::new()
$d = $visual.RenderOpen()
$b=[Windows.Media.LinearGradientBrush]::new()
$b.StartPoint=[Windows.Point]::new(0.25,0)
$b.EndPoint=[Windows.Point]::new(0.75,1)
$b.GradientStops.Add([Windows.Media.GradientStop]::new([Windows.Media.ColorConverter]::ConvertFromString("#5ad3ff"),0))
$b.GradientStops.Add([Windows.Media.GradientStop]::new([Windows.Media.ColorConverter]::ConvertFromString("#1685ff"),0.48))
$b.GradientStops.Add([Windows.Media.GradientStop]::new([Windows.Media.ColorConverter]::ConvertFromString("#3355eb"),1))
$d.DrawRoundedRectangle($b,$null,[Windows.Rect]::new(4,4,248,248),60,60)
$d.DrawGeometry([Windows.Media.Brushes]::White,$null,[Windows.Media.Geometry]::Parse("M50 90 A12 12 0 0 1 67 73 L120 122 Q127 129 120 137 L67 185 A12 12 0 0 1 50 167 L92 129Z M136 164 H197 A12 12 0 0 1 197 188 H136 A12 12 0 0 1 136 164"))
$d.Close()
$output=[IO.File]::Create("$PSScriptRoot\Desktop\Assets\Manager.ico")
$writer=[IO.BinaryWriter]::new($output)
$sizes=@(16,24,32,48,64,128,256)
$writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$sizes.Count)
$arr=@()
$offset=6+16*$sizes.Count
foreach($s in $sizes){
 $rt=[Windows.Media.Imaging.RenderTargetBitmap]::new($s,$s,96*$s/256,96*$s/256,[Windows.Media.PixelFormats]::Pbgra32)
 $rt.Render($visual)
 $enc=[Windows.Media.Imaging.PngBitmapEncoder]::new()
 $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($rt))
 $stream=[IO.MemoryStream]::new(); $enc.Save($stream)
 $arr+=,($stream.ToArray())
 $writer.Write([byte]($s%256));$writer.Write([byte]($s%256)); $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]32); $writer.Write([int]$stream.Length);$writer.Write([int]$offset);$offset+=$stream.Length
 if ($s -eq 256) {[IO.File]::WriteAllBytes("$PSScriptRoot\Desktop\Assets\Brand.png",$stream.ToArray())}
}
foreach($a in $arr){$writer.Write([byte[]]$a)}
$writer.Close()
