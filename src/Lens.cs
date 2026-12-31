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
  var size=FaceSize(theme);
  var b=new Bitmap((int)Math.Ceiling((size.Width+2*X)*s)+extra,(int)Math.Ceiling((H+40)*s),PixelFormat.Format32bppPArgb);
  if(theme==GlassTheme.Hidden)return b;
  float height=BodyHeight(theme,font!=null);
  var r=new RectangleF(X,Y+(H-height)*.5f,size.Width+extra/s,height);
  bool glass=theme==GlassTheme.Liquid,dark=glass||DarkPlate(theme);
  if(glass)GlassSurface(b,r,s,font!=null);
  using var g=Graphics.FromImage(b);Art.Setup(g);g.ScaleTransform(s,s);
  if(!glass){
   float radius=Radius(theme,height);
   for(int i=9;i>0;i--){
    var q=r;q.Offset(0,2.0f);q.Inflate(i*.9f,i*.84f);
    using var shadow=Art.Pill(q,radius+i*.84f);
    using var shade=new SolidBrush(Art.C(0x090c11,(int)(1+11*Math.Pow(1-i/10d,2))));
    g.FillPath(shade,shadow);
   }
   using var pill=Art.Pill(r,radius);
   if(Styled(theme))DrawPlate(g,pill,r,s,theme);
   else{
    var wash=r;wash.Inflate(2,2);
    using var fill=new LinearGradientBrush(wash,
        dark?Art.C(0x333436,246):Art.C(0xffffff),dark?Art.C(0x232426,246):Art.C(0xf4f4f5),90f);
    g.FillPath(fill,pill);
    using var rim=new LinearGradientBrush(wash,
        Art.C(0xffffff,dark?56:236),dark?Art.C(0xffffff,23):Art.C(0x222731,38),90f);
    using var pen=new Pen(rim,Math.Max(.7f,1/s));
    g.DrawPath(pen,pill);
   }
  }
  if(font!=null){
   g.ResetTransform();
   using var brush=new SolidBrush(Art.C(dark?0xf3f4f6:0x22252a));
   using var format=new StringFormat{LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap};
   g.DrawString(caption,font,brush,new RectangleF((X+size.Width)*s,Y*s,extra,H*s),format);
  }
  return b;
 }
 static float BodyHeight(GlassTheme theme,bool label)=>Math.Max(FaceSize(theme).Height,label?26:0);
 float glassLevel;

 // Signed distance to a rounded lens. Bake the rolled edge, its opposing
 // highlights and the soft contact shadow directly into premultiplied alpha.
 // This optical layer can stand alone or sit over the live refraction layer.
 static void GlassSurface(Bitmap b,RectangleF r,float scale,bool label){
  static float Sat(float v)=>Math.Clamp(v,0,1);
  static float Lobe(float x)=>1/(1+x*x);
  static int Pack(float a,float r,float g,float b){
   int k=(int)(255*Sat(a)+.5f);
   return (k<<24)|((int)(r*k+.5f)<<16)|((int)(g*k+.5f)<<8)|(int)(b*k+.5f);
  }
  var bits=b.LockBits(new(0,0,b.Width,b.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
  try{
   int stride=bits.Stride/4;
   int[] pixels=new int[stride*b.Height];
   float radius=r.Height*.5f;
   for(int row=0;row<b.Height;row++){
    float y=(row+.5f)/scale-r.Y-radius;
    for(int col=0;col<b.Width;col++){
     float px=(col+.5f)/scale;
     float x=px-Math.Clamp(px,r.Left+radius,r.Right-radius);
     float m=MathF.Sqrt(x*x+y*y),d=radius-m;
     float cover=Sat(.5f+d*scale);
     float shadowD=Math.Max(0,MathF.Sqrt(x*x+(y-3)*(y-3))-radius);
     if(shadowD>13)continue;
     float shadow=.22f*Sat(1-shadowD/13)*Lobe(shadowD*.26f)*(1-cover);
     if(cover==0){
      pixels[row*stride+col]=Pack(shadow,.02f,.025f,.05f);
      continue;
     }
     float light=-(.64f*x+.768f*y)/Math.Max(1,m);
     float spec=MathF.Pow(Math.Abs(light),5);
     float edge=Lobe((d-.55f)*1.8f);
     float bevel=Lobe((d-2.1f)*.88f);
     float focus=Lobe((d-3.6f)*.68f)*Sat(-light);
     float reflection=Sat(edge*(.28f+.8f*spec)+.52f*focus+.11f*Sat(-y/radius));
     float tint=Sat((label?.65f:.16f)+.24f*bevel+.06f*Sat(y/radius));
     float a=reflection+tint*(1-reflection);
     float alpha=a*cover+shadow;
     float shine=reflection*cover/Math.Max(.001f,alpha);
     pixels[row*stride+col]=Pack(alpha,.05f+.95f*shine,.075f+.925f*shine,.105f+.895f*shine);
    }
   }
   System.Runtime.InteropServices.Marshal.Copy(pixels,0,bits.Scan0,pixels.Length);
  }finally{b.UnlockBits(bits);}
 }
 static void GlassShine(Graphics g,ReadOnlySpan<float> h,bool label){
  float shift=(h[1]+h[2]-8)*.64f;
  using var p=new Pen(Art.C(0xffffff,205),1.08f){StartCap=LineCap.Round,EndCap=LineCap.Round};
  g.DrawArc(p,X+1.2f,Y+1.2f,H-2.4f,H-2.4f,207+shift,31);
  if(!label){
   p.Color=Art.C(0xf1fbff,158);
   g.DrawArc(p,X+W-H+2.5f,Y+2.5f,H-5,H-5,40-shift,29);
  }
 }
 internal static double Ease(double t){
  t=Math.Clamp(t,0,1);return t*t*(3-2*t);
 }
 // The preview supplies a mock signal, while normal recording uses the
 // live envelopes. Silence brings the four input bands back to rest.
 internal static float Wave(int i,float volume,double t,Meter mic=null){
  float gain=Math.Clamp((volume-.038f)*1.28f,0,1);
  double band=mic==null?.55+.40*Math.Cos((t-.24)*10.5+(i-1)*1.67):mic.Band(i);
  double shape=Vp.WAVE_PEAKS[i]*(i is 0 or 3?.78:1);
  return 4+(float)(18*shape*gain*(.36+.64*band));
 }
}
