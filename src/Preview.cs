using System.Drawing.Imaging;

// Offline design preview. Uses the same rendering and smoothing code as
// the live indicator and the short synthetic mono fixture from validation.
partial class Indicator {
    internal static int Preview(){
        if(!File.Exists("fixture.pcm"))return 2;
        byte[] pcm=File.ReadAllBytes("fixture.pcm");
        if(pcm.Length!=87360)return 3;
        Directory.CreateDirectory("Frames");
        using var ui=new Indicator();
        ui.cfg=new Options();ui.scale=2.5f;
        ui.plate=Base(ui.scale);
        ui.MakeSurface();
        ui.meter=new Meter();
        Array.Fill(ui.heights,4);
        var silence=new byte[640];
        for(int i=0;i<194;i++){
            double t=i*.02;
            int pos=(i-20)*640;
            if(pos>=0&&pos+640<=pcm.Length)ui.meter.Observe(pcm.AsSpan(pos,640),i*20);
            else ui.meter.Observe(silence,i*20);
            var state=i<18?Phase.Connecting:i<162?Phase.Listening:Phase.Finishing;
            if(state!=ui.phase){ui.changed=t;ui.phase=state;}
            double exit=Math.Clamp((t-3.42)/.115,0,1);
            ui.level=Math.Max(ui.meter.Level,ui.level*(float)Math.Exp(-.02/.047));
            ui.PaintFrame(t,exit,.02);
            using var frame=new Bitmap(360,204,PixelFormat.Format32bppPArgb);
            using var g=Graphics.FromImage(frame);
            g.Clear(Art.C(0x232427));
            using var attributes=new ImageAttributes();
            attributes.SetColorMatrix(new ColorMatrix(){Matrix33=OpacityAt(t,exit)/255f});
            var dest=new Rectangle((frame.Width-ui.frame.Width)/2,12,ui.frame.Width,ui.frame.Height);
            g.DrawImage(ui.frame,dest,0,0,ui.frame.Width,ui.frame.Height,GraphicsUnit.Pixel,attributes);
            frame.Save(Path.Combine("Frames",i.ToString("D3")+".png"),ImageFormat.Png);
        }
        return 0;
    }
}
