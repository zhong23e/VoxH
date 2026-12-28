using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

partial class Indicator {
 public const int W=Vp.PAD_LEFT+Vp.PAD_RIGHT+Vp.WAVE_N*Vp.WAVE_BAR_W+(Vp.WAVE_N-1)*Vp.WAVE_BAR_GAP,H=Vp.PILL_H_SINGLE;
 const int X=20,Y=16;
 public static Bitmap Base(float s,GlassTheme theme=GlassTheme.Liquid,string caption=null){
  // Render the short status into the cached plate once. No font, text layout or
  // extra window is needed on an animation frame or during normal dictation.
  using var font=string.IsNullOrEmpty(caption)?null:new Font("Microsoft YaHei UI",13*s,FontStyle.Regular,GraphicsUnit.Pixel);
  int extra=0;
  if(font!=null){
   using var probe=new Bitmap(1,1);
   using var measure=Graphics.FromImage(probe);Art.Setup(measure);
   extra=(int)Math.Ceiling(measure.MeasureString(caption,font).Width+15*s);
  }
  var b=new Bitmap((int)Math.Ceiling((W+2*X)*s)+extra,(int)Math.Ceiling((H+40)*s),PixelFormat.Format32bppPArgb);
  using var g=Graphics.FromImage(b);Art.Setup(g);g.ScaleTransform(s,s);
  var r=new RectangleF(X,Y,W+extra/s,H);
  if(theme==GlassTheme.Hidden)return b;
  bool dark=theme==GlassTheme.Night,opaque=theme==GlassTheme.Frost;
  // One hairline and a softly lifted neutral fill. Nothing is sampled
  // from the user's desktop.
  for(int i=9;i>0;i--){
   var q=r;q.Offset(0,2.0f);q.Inflate(i*.9f,i*.84f);
   using var shadow=Art.Pill(q,q.Height/2);
   using var shade=new SolidBrush(Art.C(0x090c11,(int)(1+11*Math.Pow(1-i/10d,2))));
   g.FillPath(shade,shadow);
  }
  using var pill=Art.Pill(r,H/2f);
  var wash=r;wash.Inflate(2,2);
  using var fill=new LinearGradientBrush(wash,
      dark?Art.C(0x333436,246):opaque?Art.C(0xffffff):Art.C(0xffffff,242),
      dark?Art.C(0x232426,246):opaque?Art.C(0xf4f4f5):Art.C(0xf5f6f8,210),90f);
  g.FillPath(fill,pill);
  using var rim=new LinearGradientBrush(wash,
      Art.C(0xffffff,dark?56:236),dark?Art.C(0xffffff,23):Art.C(0x222731,38),90f);
  using var pen=new Pen(rim,Math.Max(.7f,1/s));
  g.DrawPath(pen,pill);
  if(font!=null){
   g.ResetTransform();
   using var brush=new SolidBrush(Art.C(dark?0xf3f4f6:0x22252a));
   using var format=new StringFormat{LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap};
   g.DrawString(caption,font,brush,new RectangleF((X+W)*s,Y*s,extra,H*s),format);
  }
  return b;
 }
 internal static double Ease(double t){
  t=Math.Clamp(t,0,1);return t*t*(3-2*t);
 }
 // The preview supplies a mock signal, while normal recording uses the
 // live envelopes. A silent microphone always settles to four round dots.
 internal static float Wave(int i,float volume,double t,Meter mic=null){
  float gain=Math.Clamp((volume-.038f)*1.28f,0,1);
  double band=mic==null?.55+.40*Math.Cos((t-.24)*10.5+(i-1)*1.67):mic.Band(i);
  double shape=Vp.WAVE_PEAKS[i]*(i is 0 or 3?.78:1);
  return 4+(float)(18*shape*gain*(.36+.64*band));
 }
}
