using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Diagnostics;

static class Art {
 public static GraphicsPath Pill(RectangleF b,float r){
  var p=new GraphicsPath();float d=r*2;
  p.AddArc(b.Left,b.Top,d,d,180,90);p.AddArc(b.Right-d,b.Top,d,d,270,90);
  p.AddArc(b.Right-d,b.Bottom-d,d,d,0,90);p.AddArc(b.Left,b.Bottom-d,d,d,90,90);p.CloseFigure();return p;
 }
 public static Color C(int rgb,int alpha=255)=>Color.FromArgb(alpha,(rgb>>16)&255,(rgb>>8)&255,rgb&255);
 public static void Setup(Graphics g){
  g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
  g.PixelOffsetMode=PixelOffsetMode.HighQuality;
 }
 public static void Text(Graphics g,string text,float size,RectangleF box,Color color,bool bold=false,string family="Microsoft YaHei UI",StringAlignment align=StringAlignment.Center){
  using var font=new Font(family,size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
  using var brush=new SolidBrush(color);
  using var fmt=new StringFormat{LineAlignment=StringAlignment.Center,Alignment=align,FormatFlags=StringFormatFlags.NoWrap};
  g.DrawString(text,font,brush,box,fmt);
 }
 public static Bitmap Logo(int n,bool inverse=false){
  // One shared diagonal draws the V and the left upright of the H.
  // Oversample to preserve the counters in the tray.
  int side=Math.Max(n*2,384);
  using var vector=new Bitmap(side,side,PixelFormat.Format32bppPArgb);
  using(var g=Graphics.FromImage(vector)){
   Setup(g);g.ScaleTransform(side/64f,side/64f);
   // Expand the original mark about the center without changing the slant.
   g.TranslateTransform(32,32);g.ScaleTransform(1.18f,1.18f);g.TranslateTransform(-32,-32);
   using var ink=new SolidBrush(C(inverse?0xf5f5f5:0x252525));
   void Shape(params PointF[] points)=>g.FillPolygon(ink,points);
   Shape(new(7,16),new(16,16),new(20.25f,38),new(31.5f,16),new(40.5f,16),new(24,48),new(14.5f,48));
   Shape(new(29,28),new(46,28),new(44.5f,36),new(27,36));
   Shape(new(48,16),new(57,16),new(49,48),new(40,48));
  }
  using var output=new Bitmap(n,n,PixelFormat.Format32bppPArgb);
  using(var raster=Graphics.FromImage(output)){
  raster.InterpolationMode=InterpolationMode.HighQualityBicubic;
  raster.PixelOffsetMode=PixelOffsetMode.Half;
  raster.DrawImage(vector,new Rectangle(0,0,n,n),0,0,side,side,GraphicsUnit.Pixel);
  // Keep one exact ink color. Bicubic interpolation can introduce a fringe
  // on tiny diagonal strokes. Preserve its coverage as alpha only.
  }
  var inkColor=C(inverse?0xf5f5f5:0x252525);
  var result=new Bitmap(n,n,PixelFormat.Format32bppArgb);
  for(int y=0;y<n;y++)for(int x=0;x<n;x++){
   int alpha=output.GetPixel(x,y).A;
   if(alpha>0)result.SetPixel(x,y,Color.FromArgb(alpha,inkColor));
  }
  return result;
 }
 public static bool DarkTaskbar(){
  if(SystemInformation.HighContrast)return SystemColors.Window.GetBrightness()<.5f;
  try{
   var light=Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","SystemUsesLightTheme",1);
   return light is int mode&&mode==0;
  }catch{return false;}
 }
 public static Icon ShellMark(bool dark,int size){
  using var resource=typeof(Art).Assembly.GetManifestResourceStream(dark?"VoxH.inverse":"VoxH.graphite");
  using var icon=new Icon(resource,size,size);
  return (Icon)icon.Clone();
 }
 public static void IconFile(string file,bool inverse=false){
  int[] dims={16,20,24,28,32,36,40,48,64,72,80,96,128,256};using var output=new BinaryWriter(File.Create(file));output.Write((short)0);output.Write((short)1);output.Write((short)dims.Length);
  List<byte[]> parts=new();int offset=6+16*dims.Length;
  foreach(int n in dims){using var b=Logo(n,inverse);using var ms=new MemoryStream();b.Save(ms,ImageFormat.Png);var data=ms.ToArray();parts.Add(data);
   output.Write((byte)n);output.Write((byte)n);output.Write((short)0);output.Write((short)1);output.Write((short)32);output.Write(data.Length);output.Write(offset);offset+=data.Length;}
  foreach(var part in parts)output.Write(part);
 }
}
