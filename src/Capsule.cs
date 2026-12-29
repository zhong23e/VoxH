using System.Text.Json;

// Relative to the available travel, not the whole desktop. At the same
// size and DPI the double precision fractions round-trip to the same pixel.
sealed record CapsulePosition(string Display,double Horizontal,double Vertical) {
    static int Travel(int length,int window)=>Math.Max(0,length-window);
    public static CapsulePosition Capture(string device,Rectangle area,Size size,Point pt){
        double Fraction(int value,int max)=>max==0?0:Math.Clamp((double)value/max,0,1);
        return new(device,Fraction(pt.X-area.X,Travel(area.Width,size.Width)),
            Fraction(pt.Y-area.Y,Travel(area.Height,size.Height)));
    }
    public Point Restore(Rectangle area,Size size)=>new(
        area.X+(int)Math.Round(Horizontal*Travel(area.Width,size.Width)),
        area.Y+(int)Math.Round(Vertical*Travel(area.Height,size.Height)));
    public Options Apply(Options cfg)=>cfg with{Place=Placement.Custom,Pin=this,
        OffsetX=(int)Math.Round(Horizontal*100),OffsetY=(int)Math.Round(Vertical*100)};
    public static string FileName=>Path.Combine(Local.Home,"capsule.json");
    internal static CapsulePosition Read(string path){
        try {
            if(!File.Exists(path)||new FileInfo(path).Length>4096)return null;
            var p=JsonSerializer.Deserialize<CapsulePosition>(File.ReadAllBytes(path));
            return p is {Display.Length:>0 and <=128,Horizontal:>=0 and <=1,Vertical:>=0 and <=1}?p:null;
        }catch{return null;}
    }
    internal void Write(string path){
        var folder=Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        var temp=Path.Combine(folder.FullName,Guid.NewGuid().ToString("N")+".tmp");
        try {
            File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(this));
            File.Move(temp,path,true);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}

// The mouse hook records screen positions only. Rendering and disk I/O
// run when the UI thread dispatches the coalesced move or release.
partial class Indicator {
    sealed class Grip(Point down,Point origin,float dpi){
        public Point Last;
        public bool Moved,Queued,Released;
        public void Track(Point pt){
            Last=pt;
            Moved|=Math.Max(Math.Abs(pt.X-down.X),Math.Abs(pt.Y-down.Y))>=Math.Max(3,3*dpi);
        }
        public Point Proposed=>new(origin.X+Last.X-down.X,origin.Y+Last.Y-down.Y);
    }
    Grip grip;
    public bool Dragging=>grip!=null;
    internal Action<CapsulePosition> Dropped {get;set;}
    internal static bool OnPill(Point pt,Point top,float s,float width=W,GlassTheme theme=GlassTheme.Liquid,bool label=false){
        float height=BodyHeight(theme,label);
        double x=(pt.X-top.X)/s-X,y=(pt.Y-top.Y)/s-Y-(H-height)*.5,r=Radius(theme,height);
        double dx=x-Math.Clamp(x,r,width-r),dy=y-Math.Clamp(y,r,height-r);
        return dx*dx+dy*dy<=r*r;
    }
    bool Hover(Point p)=>plate!=null&&!closing&&OnPill(p,at,scale,plate.Width/scale-2*X,cfg.Theme,caption!=null);
    internal bool DragMessage(int msg,Point pt){
        if(msg==0x201){
            if(!Visible||!Hover(pt)||Dropped==null)return false;
            if(grip==null){grip=new(pt,at,scale);moving=false;destination=at;}
            return true;
        }
        if(grip is not {} drag||drag.Released||msg is not (0x200 or 0x202))return false;
        drag.Track(pt);
        drag.Released=msg==0x202;
        if(!drag.Queued&&(drag.Moved||drag.Released)){
            drag.Queued=true;
            BeginInvoke(()=>{if(grip==drag)DrawDrag(drag);});
        }
        // Do not swallow mouse movement. Only the paired button transitions.
        return drag.Released;
    }
    void DrawDrag(Grip drag){
        drag.Queued=false;
        if(plate==null||closing||drag!=grip)return;
        if(drag.Released)grip=null;
        if(!drag.Moved)return;
        var screen=Screen.FromPoint(drag.Last);
        var area=workArea=screen.WorkingArea;
        at=destination=Within(area,drag.Proposed,plate.Size);
        moving=false;resting=false;
        if(drag.Released){
            var pin=CapsulePosition.Capture(screen.DeviceName,area,plate.Size,at);
            cfg=pin.Apply(cfg);
            Dropped?.Invoke(pin);
        }
        Frame();
    }
    void EndGrip(){
        if(grip is {Released:true} released)DrawDrag(released);
        grip=null;
    }
}
