using System.Drawing.Imaging;
using System.Runtime.InteropServices;

partial class Indicator {
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(nint window,uint value);
    [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(nint window,out uint value);
    const uint ExcludeSelf=0x11;
    bool allowLens,excluded;
    LocalLens lens;
    void StartLens(){
        if(!allowLens||!cfg.Refraction||cfg.Theme!=GlassTheme.Liquid||caption!=null||
           !OperatingSystem.IsWindowsVersionAtLeast(10,0,19041)||SystemInformation.TerminalServerSession)return;
        try{
            // Without self exclusion even a small movement would feed the previous
            // frame back into the next one. Never sample in that case.
            if(!SetWindowDisplayAffinity(Handle,ExcludeSelf))return;
            excluded=true;
            if(!GetWindowDisplayAffinity(Handle,out uint value)||value!=ExcludeSelf){EndLens();return;}
            lens=new LocalLens(scale);
        }catch{EndLens();}
    }
    void EndLens(){
        lens?.Dispose();lens=null;
        if(excluded&&IsHandleCreated)SetWindowDisplayAffinity(Handle,0);
        excluded=false;
    }

    // One read in flight at most. Only the original 54 x 40 logical pixels
    // under the glass are requested. No captions, virtual-screen copies or I/O.
    internal sealed class LocalLens : IDisposable {
        readonly int width,height;
        readonly Size offset;
        readonly Tap[] taps;
        int[] input,latest;
        readonly int[] output;
        readonly Bitmap source;
        readonly Graphics reader;
        internal readonly Bitmap Image;
        Task<bool> pending;
        Point requested,sampled,shown;
        long started,next,stamp;
        volatile bool disposed;
        int failures;
        bool ready;
        internal bool Visible {get;private set;}
        internal bool Bright {get;private set;}
        internal Point Origin(Point at)=>at+offset;
        internal bool Failed=>failures>=3;
        // A tap samples a bilinear neighbourhood. Precompute the optical field
        // once per DPI, not once per microphone frame.
        readonly record struct Tap(int Index,int Fx,int Fy,int Alpha);
        internal LocalLens(float scale){
            width=(int)Math.Round(W*scale);height=(int)Math.Round(H*scale);
            offset=new((int)Math.Round(X*scale),(int)Math.Round(Y*scale));
            input=new int[width*height];latest=new int[input.Length];output=new int[input.Length];taps=new Tap[input.Length];
            float radius=height*.5f;
            for(int j=0;j<height;j++)for(int i=0;i<width;i++){
                float x=i+.5f,y=j+.5f;
                float dx=x-Math.Clamp(x,radius,width-radius),dy=y-radius;
                float length=MathF.Sqrt(dx*dx+dy*dy);
                float depth=radius-length;
                if(depth<=0)continue;
                // Flat centre, steep convex lip. Apply Snell's law at the rolled
                // edge, then add modest magnification through the centre.
                float u=Math.Clamp(1-depth/(radius*.46f),0,1);
                float slope=u*u*u/MathF.Pow(Math.Max(.001f,1-u*u*u*u),.75f);
                float theta=MathF.Atan(slope);
                float angle=theta-MathF.Asin(MathF.Sin(theta)/1.48f);
                float bend=radius*.76f*MathF.Tan(angle)/Math.Max(length,1);
                float sx=Math.Clamp(i-(x-width*.5f)*.072f-dx*bend,0,width-1.001f);
                float sy=Math.Clamp(j-dy*(.072f+bend),0,height-1.001f);
                int ix=(int)sx,iy=(int)sy;
                taps[j*width+i]=new(iy*width+ix,(int)((sx-ix)*256),(int)((sy-iy)*256),
                    (int)(255*Math.Clamp(depth,0,1)));
            }
            Image=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
            source=new Bitmap(width,height,PixelFormat.Format32bppRgb);
            reader=Graphics.FromImage(source);
        }
        static int MixRgb(int a,int b,int weight){
            // Eight-bit interpolation in two lanes; ignore input alpha.
            const uint rb=0xff00ff,green=0xff00;
            uint l=(uint)(256-weight),r=(uint)weight;
            return (int)(((((uint)a&rb)*l+((uint)b&rb)*r)>>8&rb)|
                         ((((uint)a&green)*l+((uint)b&green)*r)>>8&green));
        }
        static int Warp(ReadOnlySpan<int> samples,int width,int index,int fx,int fy){
            int a=MixRgb(samples[index],samples[index+1],fx);
            int b=MixRgb(samples[index+width],samples[index+width+1],fx);
            return MixRgb(a,b,fy);
        }
        internal bool Refract(ReadOnlySpan<int> samples,Span<int> result,int dx=0,int dy=0){
            int luminance=0,count=0;
            for(int k=0;k<taps.Length;k++){
                var t=taps[k];
                if(t.Alpha==0){result[k]=0;continue;}
                // Keep the moving lens registered to screen coordinates. Leave
                // newly uncovered pixels transparent until their own read arrives.
                int index=t.Index;
                if(dx!=0||dy!=0){
                    int sx=index%width+dx,sy=index/width+dy;
                    if((uint)sx>=width-1||(uint)sy>=height-1){result[k]=0;continue;}
                    index=sy*width+sx;
                }
                int rgb=Warp(samples,width,index,t.Fx,t.Fy);
                if(t.Alpha<255)rgb=MixRgb(0,rgb,t.Alpha);
                result[k]=(t.Alpha<<24)|rgb;
                int x=k%width,y=k/width;
                if(x>width/4&&x<width*3/4&&y>height/4&&y<height*3/4){
                    luminance+=((rgb>>16)*54+((rgb>>8)&255)*183+(rgb&255)*19)>>8;
                    count++;
                }
            }
            return luminance>count*(Bright?143:170);
        }
        bool Read(){
            try{
                if(disposed)return false;
                reader.CopyFromScreen(requested,Point.Empty,source.Size,CopyPixelOperation.SourceCopy);
                var bits=source.LockBits(new(Point.Empty,source.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
                try{Marshal.Copy(bits.Scan0,input,0,input.Length);}
                finally{source.UnlockBits(bits);}
                reader.Clear(Color.Black);
                return !disposed;
            }catch{Array.Clear(input);return false;}
        }
        internal bool Refresh(Point at,long now,bool idle){
            var origin=Origin(at);
            bool changed=false;
            if(pending?.IsCompleted==true){
                bool ok=pending.IsCompletedSuccessfully&&pending.Result;
                pending=null;
                failures=ok?0:failures+1;
                if(ok&&now-started<160){
                    (input,latest)=(latest,input);
                    ready=true;changed=true;sampled=requested;stamp=started;
                }
                Array.Clear(input);
            }
            int dx=origin.X-sampled.X,dy=origin.Y-sampled.Y;
            if(ready&&(now-stamp>=170||Math.Abs(dx)>width/4||Math.Abs(dy)>height/4)){
                ready=false;Array.Clear(latest);
            }
            if(ready&&(changed||shown!=origin)){
                Bright=Refract(latest,output,dx,dy);
                var data=Image.LockBits(new(Point.Empty,Image.Size),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
                try{Marshal.Copy(output,0,data.Scan0,output.Length);}
                finally{Image.UnlockBits(data);}
                Array.Clear(output);shown=origin;changed=true;
            }
            changed|=Visible!=ready;Visible=ready;
            if(!Failed&&pending==null&&(now>=next||requested!=origin&&now-started>=16)){
                requested=origin;started=now;next=now+(idle?80:32);
                pending=Task.Run(Read);
            }
            return changed;
        }
        void ClearSource(){
            reader.Dispose();source.Dispose();Array.Clear(output);Array.Clear(input);
        }
        public void Dispose(){
            if(disposed)return;
            disposed=true;
            Image.Dispose();Array.Clear(latest);
            if(pending is {IsCompleted:false})_ =pending.ContinueWith(_=>ClearSource(),TaskScheduler.Default);
            else ClearSource();
        }
    }
}
