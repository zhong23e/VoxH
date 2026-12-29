using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

enum Phase { Connecting, Listening, Editing, Finishing, Offline, Error, Waiting }

partial class Indicator:Form {
    [StructLayout(LayoutKind.Sequential,Pack=1)]struct Blend {public byte op,flags,alpha,format;}
    [StructLayout(LayoutKind.Sequential)]struct Dib {
        public int size,width,height;public ushort planes,bits;public uint compression,bytes;
        public int xRes,yRes;public uint colors,important;
    }
    [DllImport("user32")]static extern bool UpdateLayeredWindow(nint wnd,nint dst,ref Point pt,ref Size sz,nint src,ref Point origin,uint key,ref Blend blend,uint flags);
    [DllImport("gdi32")]static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")]static extern nint CreateDIBSection(nint dc,ref Dib desc,uint usage,out nint ptr,nint file,uint offset);
    [DllImport("gdi32")]static extern nint SelectObject(nint dc,nint obj);
    [DllImport("gdi32")]static extern bool DeleteObject(nint obj);
    [DllImport("gdi32")]static extern bool DeleteDC(nint dc);
    [DllImport("user32")]static extern uint GetDpiForWindow(nint h);
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20|0x80000;return p;}}
    readonly System.Windows.Forms.Timer timer=new(){Interval=32};
    readonly Stopwatch watch=new();
    readonly float[] heights=new float[Vp.WAVE_N];
    Options cfg;
    Meter meter;
    Phase phase;
    string caption;
    Rectangle workArea,lastInput,lastCursor;
    bool composingNow;
    double changed;
    float scale,level;
    bool resting,closing;
    double dismissed;
    Bitmap plate,frame;
    Graphics canvas;
    nint dc,bmp,saved;
    Point at,from,destination;
    double moveAt,lastFrame;
    Color ink;
    bool moving;
    public int Presented;
    public Indicator(){
        FormBorderStyle=FormBorderStyle.None;TopMost=true;ShowInTaskbar=false;
        StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
        timer.Tick+=(_,_)=>Frame();
        VisibleChanged+=(_,_)=>{if(!Visible)ReleaseSurface();};
    }
    static Color Ink(Phase mode,GlassTheme theme){
        if(Styled(theme))return StyleInk(mode,theme);
        if(theme==GlassTheme.Liquid&&mode is Phase.Listening or Phase.Offline or Phase.Waiting)
            return Art.C(mode==Phase.Offline?0xe1f6ff:0xffffff);
        bool night=theme is GlassTheme.Night or GlassTheme.Liquid;
        return Art.C(mode switch{
            Phase.Offline=>night?0x94c4ff:0x285993,
            Phase.Error=>night?0xffa093:0xb33728,
            Phase.Connecting=>night?0xb8babd:0x747980,
            Phase.Editing=>night?0xc6bceb:0x635688,
            Phase.Finishing=>night?0xaaaeb4:0x747980,
            _=>night?0xf8f8fa:0x1d2025
        });
    }
    static Color Mix(Color a,Color b,double amount){
        int Fade(int u,int v)=>(int)Math.Round(u+(v-u)*amount);
        return a.IsEmpty?b:Color.FromArgb(Fade(a.R,b.R),Fade(a.G,b.G),Fade(a.B,b.B));
    }
    public static void Content(Graphics g,float s,float volume,double t,Phase mode,GlassTheme theme,
            float[] smooth=null,Meter mic=null,double dt=.025,Color ink=default,float[] history=null,int seconds=12,bool label=false,bool lightSurface=false){
        if(theme==GlassTheme.Hidden)return;
        Art.Setup(g);g.ScaleTransform(s,s);
        using var fill=new SolidBrush(ink.IsEmpty?Ink(mode,theme):ink);
        if(mode is Phase.Waiting or Phase.Offline or Phase.Error){
            using var pen=new Pen(fill,1.45f){StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round};
            float x=X+FaceSize(theme).Width-9,y=Y+H/2;
            if(theme==GlassTheme.Liquid){
                using var backing=new SolidBrush(lightSurface?Art.C(0xffffff,118):Art.C(0x05091a,80));
                g.FillEllipse(backing,x-6.5f,y-6.5f,13,13);
            }
            if(mode==Phase.Waiting)g.DrawArc(pen,x-3,y-3,6,6,(float)(t*240%360),240);
            else if(mode==Phase.Offline){
                g.DrawRectangle(pen,x-3.5f,y-3,7,5);
                g.DrawLine(pen,x-2,y+4,x+2,y+4);
            }else{g.DrawLine(pen,x,y-4,x,y);g.FillEllipse(fill,x-1,y+2,2,2);}
        }
        Span<float> levels=stackalloc float[Vp.WAVE_N];
        for(int i=0;i<Vp.WAVE_N;i++){
            float h=mode switch{
                Phase.Listening or Phase.Offline or Phase.Waiting=>Wave(i,volume,t,mic),
                Phase.Error=>i is 0 or 3?10:4,
                Phase.Editing=>i is 1 or 2?9:4,
                Phase.Connecting=>4+3.4f*(float)Math.Pow(Math.Max(0,Math.Sin(t*7-i*.99)),3),
                _=>4
            };
            if(smooth!=null){
                float prev=smooth[i];
                double time=h>prev?.027:.068;
                h=(float)(prev+(h-prev)*(1-Math.Exp(-dt/time)));
                if(Math.Abs(h-4)<.08f)h=4;
                smooth[i]=h;
            }
            levels[i]=h;
        }
        if(Styled(theme)){
            DrawSignal(g,mode,theme,levels,fill,history,seconds);
            return;
        }
        if(theme==GlassTheme.Liquid)GlassShine(g,levels,label);
        for(int i=0;i<Vp.WAVE_N;i++){
            float h=levels[i];
            float x=X+Vp.PAD_LEFT+i*(Vp.WAVE_BAR_W+Vp.WAVE_BAR_GAP);
            RectangleF bar=new(x,Y+(H-h)/2f,Vp.WAVE_BAR_W,h);
            if(theme==GlassTheme.Liquid){
                var outline=bar;outline.Inflate(.85f,.85f);outline.Offset(0,.55f);
                using var shade=new SolidBrush(lightSurface?Art.C(0xffffff,140):Art.C(0x080c16,105));
                using var shape=Art.Pill(outline,outline.Width*.5f);
                g.FillPath(shade,shape);
            }
            if(h<=4.01f)g.FillEllipse(fill,bar);
            else{using var path=Art.Pill(bar,2);g.FillPath(fill,path);}
        }
    }
    static Point Within(Rectangle area,Point pt,Size size) =>
        new(Math.Clamp(pt.X,area.Left,Math.Max(area.Left,area.Right-size.Width)),
            Math.Clamp(pt.Y,area.Top,Math.Max(area.Top,area.Bottom-size.Height)));
    internal static Point Position(Rectangle area,Rectangle input,float s,Size bitmap,Options cfg=null,Rectangle cursor=default) {
        cfg??=new();
        int px=area.Left+(area.Width-bitmap.Width)/2;
        int py=area.Bottom-(int)((Y+H+Vp.BOTTOM_OFFSET)*s);
        if(cfg.Place==Placement.Custom&&cfg.Pin!=null)return cfg.Pin.Restore(area,bitmap);
        if(cfg.Place==Placement.Custom)
            return Within(area,new(area.Left+(area.Width-bitmap.Width)*cfg.OffsetX/100,
                area.Top+(area.Height-bitmap.Height)*cfg.OffsetY/100),bitmap);
        bool caret=cfg.Place==Placement.Caret&&!cursor.IsEmpty&&area.IntersectsWith(cursor);
        var anchor=caret?cursor:input;
        if(!anchor.IsEmpty&&area.IntersectsWith(anchor)) {
            anchor=Rectangle.Intersect(area,anchor);
            var body=new Rectangle(px+(int)(X*s),py+(int)(Y*s),bitmap.Width-(int)(2*X*s),(int)(H*s));
            if(cfg.Place!=Placement.Bottom)px=anchor.Left+(anchor.Width-bitmap.Width)/2;
            anchor.Inflate((int)(10*s),(int)(10*s));
            if(cfg.Place!=Placement.Bottom||anchor.IntersectsWith(body)) {
                int above=anchor.Top-(int)((Y+H+3)*s);
                int below=anchor.Bottom-(int)((Y-3)*s);
                if(above>=area.Top)py=above;
                else if(below+bitmap.Height<=area.Bottom)py=below;
                else {
                    int right=anchor.Right-(int)(X*s);
                    int left=anchor.Left-bitmap.Width+(int)(X*s);
                    px=right+bitmap.Width<=area.Right?right:left>=area.Left?left:area.Right-bitmap.Width;
                }
            }
        }
        return Within(area,new(px,py),bitmap);
    }
    [DllImport("user32")]static extern nint MonitorFromPoint(Point p,uint flags);
    [DllImport("shcore")]static extern int GetDpiForMonitor(nint monitor,int type,out uint x,out uint y);
    static (Rectangle area,float scale) Display(nint handle,Rectangle input,Rectangle caret,Options cfg){
        var anchor=!caret.IsEmpty?caret:input;
        var screen=cfg.Pin is {} pin&&cfg.Place==Placement.Custom
            ? Screen.AllScreens.FirstOrDefault(d=>d.DeviceName==pin.Display)??Screen.PrimaryScreen??Screen.FromHandle(handle)
            : anchor.IsEmpty?Screen.FromHandle(handle):Screen.FromRectangle(anchor);
        var work=screen.WorkingArea;
        uint dpi=GetDpiForWindow(handle);
        try{
            var monitor=MonitorFromPoint(new Point(work.X+work.Width/2,work.Y+work.Height/2),2);
            if(GetDpiForMonitor(monitor,0,out uint inferred,out _)==0)dpi=inferred;
        }catch{}
        return (work,Math.Clamp(dpi/96f,1f,3f)*(cfg.Compact?.8f:1f));
    }
    internal static Point AvoidPointer(Rectangle area,Point pt,Size bitmap,float s,Point mouse,Rectangle input){
        var body=new Rectangle(pt.X+(int)(X*s),pt.Y+(int)(Y*s),bitmap.Width-(int)(2*X*s),(int)(H*s));
        body.Inflate((int)(9*s),(int)(9*s));
        if(!body.Contains(mouse))return pt;
        int dx=body.Width+(int)(10*s),dy=(int)((H+28)*s);
        foreach(var offset in new[]{new Point(dx,0),new Point(-dx,0),new Point(0,-dy),new Point(0,dy)}){
            var moved=body;moved.Offset(offset);
            var dest=new Point(pt.X+offset.X,pt.Y+offset.Y);
            if(!moved.Contains(mouse)&&!moved.IntersectsWith(input)&&area.Contains(new Rectangle(dest,bitmap)))return dest;
        }
        return pt;
    }
    Point Locate(Rectangle area,Rectangle input,Rectangle caret){
        var p=Position(area,input,scale,plate.Size,cfg,caret);
        return cfg.Place==Placement.Custom?p:AvoidPointer(area,p,plate.Size,scale,Cursor.Position,input);
    }
    public void Dismiss(){
        lens?.Dispose();lens=null;
        EndGrip();
        if(!Visible||canvas==null||!cfg.Motion){Hide();return;}
        closing=true;dismissed=watch.Elapsed.TotalSeconds;resting=false;
        timer.Interval=16;timer.Start();
    }
    void ReleaseSurface() {
        EndLens();
        grip=null;timer.Stop();watch.Reset();closing=false;meter=null;caption=null;
        ReleaseBacking();
    }
    void ReleaseBacking(){
        canvas?.Dispose();canvas=null;frame?.Dispose();frame=null;
        if(dc!=0&&saved!=0)SelectObject(dc,saved);
        if(bmp!=0)DeleteObject(bmp);
        if(dc!=0)DeleteDC(dc);
        saved=dc=bmp=0;plate?.Dispose();plate=null;
    }
    // Reuse the native surface until the caption or display scale changes.
    void MakeSurface() {
        var d=new Dib{size=40,width=plate.Width,height=-plate.Height,planes=1,bits=32};
        dc=CreateCompatibleDC(0);
        bmp=CreateDIBSection(dc,ref d,0,out var ptr,0,0);
        if(dc==0||bmp==0||ptr==0)throw new InvalidOperationException();
        saved=SelectObject(dc,bmp);
        frame=new Bitmap(plate.Width,plate.Height,plate.Width*4,PixelFormat.Format32bppPArgb,ptr);
        canvas=Graphics.FromImage(frame);
    }
    internal static float SizeAt(double pop,double exit)=>(float)(1-.095*Math.Pow(1-pop,3)-.065*Ease(exit));
    void Frame() {
        if(canvas==null)return;
        try {
            var elapsed=watch.Elapsed.TotalSeconds;
            double exit=closing?Math.Clamp((elapsed-dismissed)/.115,0,1):0;
            if(exit>=1){Hide();return;}
            double dt=Math.Clamp(elapsed-lastFrame,.004,.07);lastFrame=elapsed;
            if(moving){
                double u=Ease((elapsed-moveAt)/.095);
                at=new((int)Math.Round(from.X+(destination.X-from.X)*u),(int)Math.Round(from.Y+(destination.Y-from.Y)*u));
                if(u>=1)moving=false;
            }
            level=Math.Max(meter.Level,level*(float)Math.Exp(-dt/.047));
            bool still=phase is Phase.Finishing or Phase.Error or Phase.Editing;
            bool traceMoving=cfg.Theme==GlassTheme.Track&&cfg.Motion&&AdvanceTrace(elapsed);
            int second=cfg.Theme==GlassTheme.Record?(int)(Volatile.Read(ref meter.Bytes)/32000):0;
            bool reframed=false;
            if(lens!=null&&!closing&&caption==null){
                try{
                    reframed=lens.Refresh(at,Environment.TickCount64,resting&&!moving&&!Dragging);
                    if(lens.Failed){EndLens();reframed=true;}
                }catch{EndLens();reframed=true;}
            }
            if(!reframed&&!moving&&!traceMoving&&second==lastSecond&&resting&&(still||level<.038f)&&elapsed-changed>.24)return;
            lastSecond=second;
            PaintFrame(elapsed,exit,dt);
            resting=!closing&&elapsed>.22&&(still||phase is (Phase.Listening or Phase.Offline)&&
                heights.All(v=>v==4)&&(cfg.Theme!=GlassTheme.Liquid||glassLevel<.015f));
            timer.Interval=!cfg.Motion?(lens!=null?40:200):closing||moving||Dragging||elapsed<.19?16:resting?40:18;
            var sz=frame.Size;var zero=Point.Empty;
            var blend=new Blend{alpha=cfg.Motion?OpacityAt(elapsed,exit):(byte)255,format=1};
            if(UpdateLayeredWindow(Handle,0,ref at,ref sz,dc,ref zero,0,ref blend,2))Presented++;
        }catch{Hide();ReleaseSurface();}
    }
    static byte OpacityAt(double elapsed,double exit)=>(byte)((42+213*Ease(Math.Min(1,elapsed/.105)))*(1-Ease(exit)));
    void PaintFrame(double elapsed,double exit,double dt){
            canvas.ResetTransform();
            canvas.CompositingMode=CompositingMode.SourceCopy;
            double pop=cfg.Motion?Math.Min(1,elapsed/.16):1;
            float factor=SizeAt(pop,exit);
            canvas.Clear(Color.Transparent);
            float swell=0;
            if(cfg.Theme==GlassTheme.Liquid&&cfg.Motion&&caption==null&&ActiveSignal(phase)){
                glassLevel+=(level-glassLevel)*(float)(1-Math.Exp(-dt/.102));
                swell=glassLevel<.015f?0:glassLevel;
            }
            if(factor!=1||swell>0){
                float cx=plate.Width*.5f,cy=(Y+H/2)*scale;
                canvas.TranslateTransform(cx,cy);
                canvas.ScaleTransform(factor*(1+.054f*swell),factor*(1-.034f*swell));
                canvas.TranslateTransform(-cx,-cy);
            }
            bool refracted=lens is {Visible:true}&&caption==null&&!closing;
            if(refracted){
                var offset=lens.Origin(Point.Empty);
                canvas.DrawImage(lens.Image,offset.X,offset.Y,lens.Image.Width,lens.Image.Height);
                canvas.CompositingMode=CompositingMode.SourceOver;
            }
            if(factor!=1||swell>0)canvas.DrawImage(plate,0,0,plate.Width,plate.Height);
            else canvas.DrawImageUnscaled(plate,0,0);
            canvas.CompositingMode=CompositingMode.SourceOver;
            double time=phase==Phase.Connecting&&cfg.BuiltInOffline()?0:cfg.Motion?elapsed-changed:.22;
            bool lightSurface=refracted&&lens.Bright;
            var color=Ink(phase,lightSurface?GlassTheme.Frost:cfg.Theme);
            ink=Mix(ink,color,cfg.Motion?1-Math.Exp(-dt/.045):1);
            Content(canvas,scale,cfg.Motion?level:.72f,time,phase,cfg.Theme,cfg.Motion?heights:null,
                cfg.Motion&&meter.Bytes>0?meter:null,dt,ink,cfg.Motion?trace:null,lastSecond,caption!=null,lightSurface);
            canvas.Flush(FlushIntention.Sync);
    }
    public void Start(nint handle,Options options,Meter mic,Rectangle input=default,Rectangle cursor=default,bool allowLens=false) {
        ReleaseSurface();
        if(options.Theme==GlassTheme.Hidden)return;
        try{
            cfg=options;meter=mic;phase=Phase.Connecting;
            this.allowLens=allowLens;
            var (area,dpi)=Display(handle,input,cursor,cfg);
            scale=dpi;workArea=area;lastInput=input;lastCursor=cursor;composingNow=false;
            plate=Base(scale,cfg.Theme);MakeSurface();
            at=destination=Locate(area,input,cursor);ink=Color.Empty;moving=false;lastFrame=0;
            Bounds=new Rectangle(at,plate.Size);
            StartLens();
            watch.Restart();lastSecond=0;lastSample=0;Array.Clear(trace);glassLevel=0;changed=0;level=0;resting=false;Array.Fill(heights,4f);
            Frame();
            if(canvas!=null){if(!Visible)Show();if(cfg.Motion||cfg.Theme==GlassTheme.Record||lens!=null)timer.Start();}
        }catch{Hide();ReleaseSurface();}
    }
    // IMEs do not consistently expose their candidate popup. Reserve a
    // short area around the composing caret only for the duration of composition.
    internal static Point AvoidCandidate(Rectangle area,Point pin,Size size,float scale,Rectangle caret){
        if(caret.IsEmpty||!area.IntersectsWith(caret))return pin;
        var zone=Rectangle.FromLTRB(caret.Left-(int)(55*scale),caret.Top-(int)(8*scale),
            caret.Right+(int)(390*scale),caret.Bottom+(int)(105*scale));
        if(!zone.IntersectsWith(new Rectangle(pin,size)))return pin;
        int y=zone.Top-size.Height;
        if(y<area.Top)y=zone.Bottom;
        return Within(area,new Point(pin.X,y),size);
    }
    public void Follow(nint handle,Rectangle input,Rectangle cursor,bool composing=false) {
        if(plate==null||closing||Dragging)return;
        var (area,dpi)=Display(handle,input,cursor,cfg);
        if(Math.Abs(scale-dpi)>.02f){
            var current=phase;var text=caption;
            Start(handle,cfg,meter,input,cursor,allowLens);composingNow=composing;State(current,text);return;
        }
        workArea=area;lastInput=input;lastCursor=cursor;composingNow=composing;
        // Keep a stationary target under the pointer so it can be grabbed.
        if(!composing&&cfg.Place!=Placement.Custom&&area.Contains(at)&&new Rectangle(at,plate.Size).Contains(Cursor.Position)){
            moving=false;destination=at;return;
        }
        var next=Locate(area,input,cursor);
        if(composing)next=AvoidCandidate(area,next,plate.Size,scale,cursor);
        int distance=Math.Abs(next.X-destination.X)+Math.Abs(next.Y-destination.Y);
        if(distance>3) {
            from=at;destination=next;moveAt=watch.Elapsed.TotalSeconds;
            moving=cfg.Motion&&distance<185*scale&&area.Contains(at);
            if(!moving)at=next;
            resting=false;Frame();
        }
    }
    public void State(Phase next,string text=null) {
        if(canvas==null||closing)return;
        if(string.IsNullOrWhiteSpace(text))text=null;
        if(caption!=text&&!Dragging){
            try{
                ReleaseBacking();
                caption=text;
                if(caption!=null){lens?.Dispose();lens=null;}
                else if(excluded){StartLens();if(lens!=null)timer.Start();}
                plate=Base(scale,cfg.Theme,caption);MakeSurface();
                at=Locate(workArea,lastInput,lastCursor);
                if(composingNow)at=AvoidCandidate(workArea,at,plate.Size,scale,lastCursor);
                destination=at;moving=false;Bounds=new Rectangle(at,plate.Size);
            }catch{Hide();ReleaseSurface();return;}
        }else if(phase==next)return;
        phase=next;changed=watch.Elapsed.TotalSeconds;resting=false;Frame();
    }
    protected override void Dispose(bool disposing){if(disposing){ReleaseSurface();timer.Dispose();}base.Dispose(disposing);}
}
