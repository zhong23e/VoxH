partial class Indicator {
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool GetWindowRect(nint handle,out Rectangle bounds);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern nint GetForegroundWindow();
    // Dispatch synthetic coordinates to the actual layered window. No hook or microphone.
    internal static int DragChecks(bool reopen){
        const string path="capsule-fixture.json",report="drag-results.txt",expected="drag-expected.txt";
        if(!reopen)File.WriteAllText(report,"");
        void Check(bool ok,string test){
            if(!ok)throw new InvalidOperationException(test);
            File.AppendAllText(report,"PASS "+test+Environment.NewLine);
        }
        try{
            var screen=Screen.PrimaryScreen;
            var area=screen.WorkingArea;
            var field=new Rectangle(area.X+12,area.Y+12,100,20);
            using var ui=new Indicator();
            int writes=0;
            ui.Dropped=pin=>{pin.Write(path);writes++;};
            var opt=new Options(Motion:false,Chime:false,Place:Placement.Custom,OffsetX:20,OffsetY:30);
            Point Center()=>ui.at+new Size((int)((X+W/2f)*ui.scale),(int)((Y+H/2f)*ui.scale));
            string Pixel(){var pt=ui.at;return $"{pt.X},{pt.Y}";}
            bool AtPixel()=>GetWindowRect(ui.Handle,out var bounds)&&bounds.Location==ui.at;
            void Open(Options options){
                ui.Start(0,options,new Meter(),field);
                ui.State(Phase.Listening);
                Check(GetForegroundWindow()!=ui.Handle&&AtPixel()&&ui.Visible&&ui.Presented>0&&(ui.CreateParams.ExStyle&0x08000020)==0x08000020,"nonactivating window with transparent hit test");
            }
            if(reopen){
                var saved=CapsulePosition.Read(path);
                Check(saved!=null&&saved.Display==screen.DeviceName,"fresh process read monitor");
                Open(saved.Apply(new Options(Motion:false)).Normalize());
                Check(File.ReadAllText(expected)==Pixel(),"fresh process restored exact pixel");
                ui.Hide();
                Open((saved with{Display="disconnected"}).Apply(opt));
                Check(ui.at==saved.Restore(area,ui.plate.Size),"missing display falls back to primary");
                ui.Hide();
                return 0;
            }
            File.WriteAllText(path,"{");
            Check(CapsulePosition.Read(path)==null,"malformed file ignored");
            new CapsulePosition("d",1.2,0).Write(path);
            Check(CapsulePosition.Read(path)==null,"invalid offset ignored");
            var left=new Rectangle(-3840,-201,3840,2130);
            var size=new Size(135,115);
            var random=new Random(213);
            for(int i=0;i<1000;i++){
                var pt=new Point(random.Next(left.X,left.Right-size.Width+1),random.Next(left.Y,left.Bottom-size.Height+1));
                var loc=CapsulePosition.Capture("d",left,size,pt);
                if(loc.Restore(left,size)!=pt||!area.Contains(new Rectangle(loc.Restore(area,size),size)))throw new Exception("roundtrip");
            }
            Check(true,"1000 negative-origin and resized desktop positions");
            foreach(float factor in new[]{.8f,1f,1.25f,1.5f,1.75f,2f,3f}){
                foreach(var (theme,_) in Styles){
                    using var plate=Base(factor,theme);
                    var loc=CapsulePosition.Capture("d",area,size,new Point(area.Right,area.Bottom));
                    var corner=loc.Restore(area,plate.Size);
                    var face=FaceSize(theme);
                    bool Hit(float x,float y)=>OnPill(corner+new Size((int)((X+x)*factor),(int)((Y+H/2f+y)*factor)),
                        corner,factor,face.Width,theme);
                    Check(area.Contains(new Rectangle(corner,plate.Size))&&Hit(face.Width/2f,0)&&Hit(face.Width-3,0)&&
                        !Hit(face.Width+3,0)&&!Hit(face.Width/2f,face.Height/2+3),"scaled hit test and placement "+factor+" "+theme);
                }
            }
            foreach(var (theme,_) in Styles){
                Open(opt with{Theme=theme,Motion=true});
                int first=ui.Presented;
                ui.meter.Level=.92f;ui.meter.Bytes=64000;
                ui.State(Phase.Offline);ui.Frame();
                Check(ui.Visible&&ui.Presented>first&&
                      (theme!=GlassTheme.Record||ui.lastSecond==2)&&
                      (theme!=GlassTheme.Track||ui.trace[^1]>0)&&
                      (theme!=GlassTheme.Liquid||ui.glassLevel>0),"voice update "+theme);
                ui.State(Phase.Finishing,"已停麦，正在收尾");
                Check(ui.Visible&&ui.plate.Width>FaceSize(theme).Width*ui.scale,"caption "+theme);
                ui.Hide();
            }
            Open(opt);
            var start=ui.at;
            var c=Center();
            Check(!ui.DragMessage(0x201,start)&&!ui.DragMessage(0x201,Point.Empty)&&!ui.DragMessage(0x20a,c),"outside, shadow and wheel pass through");
            Check(ui.DragMessage(0x201,c)&&ui.DragMessage(0x202,c+new Size(1,1)),"paired light click absorbed");
            Application.DoEvents();
            Check(writes==0&&!ui.Dragging&&ui.at==start,"click does not pin");
            Check(ui.DragMessage(0x201,c)&&ui.Dragging,"grab");
            var shift=new Size(131,63);
            Check(!ui.DragMessage(0x200,c+shift),"pointer movement not blocked");
            Application.DoEvents();
            ui.Follow(0,field,field);
            Check(AtPixel()&&ui.at==start+shift&&writes==0,"live movement without focus tracking or disk writes");
            var delta=new Size(167,79);
            Check(ui.DragMessage(0x202,c+delta),"release outside original bounds");
            Application.DoEvents();
            ui.Follow(0,field,field);
            Check(writes==1&&ui.at==start+delta&&ui.cfg.Pin==CapsulePosition.Read(path),"last point saved once and held");
            ui.Dismiss();
            Check(!ui.DragMessage(0x201,c+delta),"hidden capsule passes through");
            Open(CapsulePosition.Read(path).Apply(opt));
            Check(ui.at==start+delta,"same process reopen");
            ui.Dismiss();
            Open(opt with{Motion=true,Compact=true,Theme=GlassTheme.Night});
            c=Center();
            Check(ui.DragMessage(0x201,c)&&ui.DragMessage(0x202,area.Location),"compact grab to screen edge");
            ui.Dismiss();Application.DoEvents();
            Check(writes==2&&CapsulePosition.Read(path).Restore(area,size)==area.Location,"clamp and flush on immediate stop");
            ui.Hide();
            Open(opt with{Place=Placement.Bottom});
            c=Center();
            var target=new Point(area.X+area.Width/3,area.Y+area.Height/3);
            Check(ui.DragMessage(0x201,c)&&ui.DragMessage(0x202,target),"drag from automatic mode");
            Application.DoEvents();
            ui.Follow(0,field,field);
            Check(writes==3&&ui.cfg.Place==Placement.Custom&&Center()==target,"auto follow replaced by fixed position");
            File.WriteAllText(expected,Pixel());
            ui.Hide();
            return 0;
        }catch(Exception e){File.AppendAllText(report,"FAIL "+e);return 91;}
    }
}
