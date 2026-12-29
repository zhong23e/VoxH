using System.Drawing.Drawing2D;
using static Art;

partial class Indicator {
    // All faces share a centre line and the same vertical margin for placement and DPI changes.
    internal static readonly (GlassTheme Theme,string Label)[] Styles=[
        (GlassTheme.Liquid,"液态玻璃"),(GlassTheme.Frost,"柔雾白"),(GlassTheme.Night,"石墨黑"),
        (GlassTheme.Record,"录音计时"),(GlassTheme.Level,"电平表"),(GlassTheme.Track,"声轨"),(GlassTheme.Slim,"细线")
    ];
    internal static Size FaceSize(GlassTheme theme)=>theme switch{
        GlassTheme.Record=>new(78,28),GlassTheme.Level=>new(82,28),
        GlassTheme.Track=>new(76,30),GlassTheme.Slim=>new(62,18),_=>new(W,H)
    };
    static float Radius(GlassTheme theme,float height)=>theme switch{
        GlassTheme.Level=>7,GlassTheme.Track=>8,_=>height/2
    };
    internal static bool Styled(GlassTheme theme)=>theme is GlassTheme.Record or GlassTheme.Level or GlassTheme.Track or GlassTheme.Slim;
    static bool DarkPlate(GlassTheme theme)=>theme is GlassTheme.Night or GlassTheme.Record or GlassTheme.Slim or GlassTheme.Level;
    static bool ActiveSignal(Phase phase)=>phase is Phase.Listening or Phase.Offline or Phase.Waiting;
    static Color StyleInk(Phase mode,GlassTheme theme){
        bool dark=DarkPlate(theme);
        return C(mode switch {
            Phase.Error=>dark?0xff7661:0xb82032,
            Phase.Editing=>dark?0xcbbaff:0x542681,
            Phase.Connecting or Phase.Finishing=>dark?0xaaa9a8:0x767574,
            _=>dark?0xf6f5f0:0x232323
        });
    }
    static void DrawPlate(Graphics g,GraphicsPath path,RectangleF r,float scale,GlassTheme theme){
        int color=theme switch{
            GlassTheme.Record=>0x111111, GlassTheme.Level=>0x282926,
            GlassTheme.Track=>0xfffcf4, _=>0x161719
        };
        using var surface=new SolidBrush(C(color));
        g.FillPath(surface,path);
        using var edge=new Pen(DarkPlate(theme)?C(0xffffff,65):C(0x231e17,50),1/scale);
        g.DrawPath(edge,path);
        if(theme==GlassTheme.Level){
            using var inset=Art.Pill(new(r.X+4,r.Y+5,r.Width-8,r.Height-10),3);
            using var rubber=new SolidBrush(C(0x10110f));
            g.FillPath(rubber,inset);
        }
    }

    const int Samples=24;
    readonly float[] trace=new float[Samples];
    long lastSample;
    int lastSecond;
    bool AdvanceTrace(double elapsed){
        long tick=(long)(elapsed*22);
        int n=(int)Math.Clamp(tick-lastSample,0,Samples);
        bool wasActive=n>0&&Array.Exists(trace,static v=>v>0);
        if(n>0){
            Array.Copy(trace,n,trace,0,Samples-n);
            Array.Clear(trace,Samples-n,n);
            lastSample=tick;
        }
        trace[^1]=Math.Max(trace[^1],Math.Clamp((level-.04f)*1.15f,0,1));
        return wasActive||Array.Exists(trace,static v=>v>0);
    }
    static void DrawSignal(Graphics g,Phase mode,GlassTheme theme,ReadOnlySpan<float> h,
                           SolidBrush ink,float[] history,int seconds){
        bool mark=mode is Phase.Waiting or Phase.Offline or Phase.Error;
        float right=X+FaceSize(theme).Width-(mark?17:7), y=Y+H/2;
        bool live=ActiveSignal(mode);
        float peak=Math.Clamp((Math.Max(Math.Max(h[0],h[1]),Math.Max(h[2],h[3]))-4)/16,0,1);
        switch(theme){
        case GlassTheme.Record:{
            // Count recorded PCM, so changing route or waiting for a reply does not reset the clock.
            float x=X+(mark?12:15);
            using var lamp=new SolidBrush(live?C(0xff463e):ink.Color);
            float r=3.2f+peak*1.05f;
            g.FillEllipse(lamp,x-r,y-r,2*r,2*r);
            using var font=new Font("Consolas",seconds>=6000?12:14,FontStyle.Bold,GraphicsUnit.Pixel);
            using var fmt=new StringFormat(StringFormat.GenericTypographic){Alignment=StringAlignment.Center,
                LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap};
            g.DrawString($"{seconds/60:00}:{seconds%60:00}",font,ink,new PointF(x+28,y+.35f),fmt);
            break;
        }
        case GlassTheme.Level:{
            int count=mark?14:17;
            int lit=1+(int)MathF.Round((count-1)*peak);
            using var led=new SolidBrush(ink.Color);
            for(int i=0;i<count;i++){
                var color=!live?ink.Color:i>=count-2?C(0xff5730):i>=count-5?C(0xffb13b):C(0xd7ef91);
                led.Color=i<lit?color:Color.FromArgb(40,color);
                g.FillRectangle(led,X+8+i*4,y-5,2.5f,10);
            }
            break;
        }
        case GlassTheme.Track:{
            float step=(right-X-9)/Samples;
            using var stroke=new Pen(ink,Math.Min(1.55f,step*.62f));
            for(int i=0;i<Samples;i++){
                // Only the settings sample and the non-animated fallback use a synthetic trace.
                float v=history!=null?history[i]:peak*(.39f+.28f*MathF.Cos(i*.73f)+.26f*MathF.Sin(i*2.43f));
                float half=.6f+Math.Max(0,v)*9.7f;
                float x=X+7+step*i;
                g.DrawLine(stroke,x,y-half,x,y+half);
            }
            using var needle=new Pen(live?C(0xe24a24):ink.Color,1.45f);
            g.DrawLine(needle,right-1,y-10,right-1,y+10);
            break;
        }
        case GlassTheme.Slim:{
            float x=(X+7+right)/2;
            using var line=new Pen(ink,1.45f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            using var p=new GraphicsPath();
            p.AddLine(X+7,y,x-12,y);
            p.AddBezier(x-12,y,x-7,y,x-9,y+(h[0]-4)*.37f,x-6,y+(h[0]-4)*.37f);
            p.AddBezier(x-6,y+(h[0]-4)*.37f,x-4,y,x-4,y-(h[1]-4)*.31f,x-2,y-(h[1]-4)*.31f);
            p.AddBezier(x-2,y-(h[1]-4)*.31f,x,y-peak*3,x,y+(h[2]-4)*.36f,x+3,y+(h[2]-4)*.36f);
            p.AddBezier(x+3,y+(h[2]-4)*.36f,x+6,y+peak*2,x+5,y-(h[3]-4)*.42f,x+8,y-(h[3]-4)*.42f);
            p.AddBezier(x+8,y-(h[3]-4)*.42f,x+10,y,x+10,y,x+12,y);
            p.AddLine(x+12,y,right,y);
            g.DrawPath(line,p);
            break;
        }
        }
    }
}
