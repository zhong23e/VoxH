using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using static Art;

partial class Live {
 [STAThread]static int Main(string[] args) {
  if(args.Contains("/inspect-field")){
   ApplicationConfiguration.Initialize();
   return RunFieldReport();
  }
  bool restarted=false;
  if(args.Length==0||args.Any(a=>a.StartsWith("--velo")||a.StartsWith("--squirrel"))||args.Contains("/quiet")||args.Contains("/recover")){
   Velopack.VelopackApp.Build()
     .SetAutoApplyOnStartup(!Bridge.Check(Bridge.Ready)&&!Bridge.Check(Bridge.Settings))
     .OnRestarted(_=>restarted=true)
     .OnBeforeUninstallFastCallback(_=>{try{if(Startup.Matches())Startup.Set(false);}catch{}})
     .Run();
  }
  if(args.Contains("/drag-test")||args.Contains("/drag-read")){
   ApplicationConfiguration.Initialize();
   return Indicator.DragChecks(args.Contains("/drag-read"));
  }
  if(args.Contains("/mark-test")){
   for(int i=0;i<2;i++)foreach(int n in new[]{16,20,24,32,48,64}){
    using var icon=ShellMark(i==1,n);
    using var bmp=icon.ToBitmap();
    if(bmp.Width!=n||bmp.Height!=n||bmp.GetPixel(0,0).A!=0)return 15;
    int fill=0;
    for(int y=0;y<n;y++)for(int x=0;x<n;x++){
     var c=bmp.GetPixel(x,y);
     if(c.A==255&&Math.Abs(c.R-(i==1?245:37))<=3&&c.R==c.G&&c.G==c.B)fill++;
    }
    if(fill<n*n/10)return 16;
   }
   File.WriteAllText("mark-test.txt","12 icon render checks passed. Tray: "+(DarkTaskbar()?"#F5F5F5":"#252525"));
   return 0;
  }
  if(args.Contains("/compare-sample"))return ModelTrial.Start().GetAwaiter().GetResult();
  if(args.Contains("/v5-test")||args.Contains("/soak-test"))return FiveChecks.Run(args.Contains("/soak-test")).GetAwaiter().GetResult();
  if(args.Contains("/interaction-test"))return InteractionChecks().GetAwaiter().GetResult();
  if(args.Contains("/finish-playback"))return FinishPlayback.Run().GetAwaiter().GetResult();
  if(args.Contains("/hybrid-test"))return HybridChecks.Run().GetAwaiter().GetResult();
  if(args.Contains("/motion-preview")){ApplicationConfiguration.Initialize();return Indicator.Preview();}
  if(args.Contains("/art"))return Sheet();
  if(args.Contains("/tray-preview"))return TrayMenu.RenderPreview();
  if(args.Contains("/network-test"))return Connection.Benchmark().GetAwaiter().GetResult();
  if(args.Contains("/controls-test")){ApplicationConfiguration.Initialize();return CorrectionLayoutCheck()?EditorTarget.ControlsTest():30001;}
  if(args.Contains("/antigravity-test"))return EditorTarget.AntigravityTest();
  if(args.Contains("/providers-test"))return ProviderChecks.Run().GetAwaiter().GetResult();
  if(args.Contains("/route-bench"))return RouteBench.Run().GetAwaiter().GetResult();
  if(args.Contains("/protocol-test")){
   try{return ProtocolChecks.Run().WaitAsync(TimeSpan.FromSeconds(9)).GetAwaiter().GetResult();}
   catch{return 99;}
  }
  if(args.Contains("/test"))return Test();
  if(args.Contains("/glass-test")) {
   ApplicationConfiguration.Initialize();
   using var overlay=new Indicator();
   var target=GetForegroundWindow();var meter=new Meter();
   overlay.Start(target,new(),meter);
   for(int i=0;i<28;i++){
    meter.Level=(float)Math.Abs(Math.Sin(i*.45));
    if(i==4)overlay.State(Phase.Listening);
    if(i==16)overlay.State(Phase.Editing);
    if(i==22)overlay.State(Phase.Finishing);
    Application.DoEvents();Thread.Sleep(48);
   }
   overlay.Hide();
   return overlay.Presented>=12?0:14;
  }
  if(args.Contains("/check-key")){try{return Local.ReadKey().Length>7?0:2;}catch{return 1;}}
  if(args.Contains("/health"))return Bridge.Check(Bridge.Ready)?(Bridge.Check(Bridge.Active)?2:0):1;
  PrepareRecovery(args);
  using var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ZhongVoice_ShowSettings");
  using var mutex=new Mutex(true,@"Local\ZhongVoice_1",out bool first);
  if(!first){if(!args.Contains("/quiet"))signal.Set();return 0;}
  ApplicationConfiguration.Initialize();
  using var live=new Live();
  using var clicks=new ChatClicks(live);
  var listener=ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>{
    try{if(!live.IsDisposed)live.BeginInvoke(live.Settings);}catch(InvalidOperationException){}
  },null,Timeout.Infinite,false);
  if(!restarted&&!args.Contains("/quiet"))live.BeginInvoke(live.Settings);
  live.CheckRelease(false);
  Application.Run();listener.Unregister(null);return 0;
 }
 static int Sheet() {
  using var sample=new Bitmap(1360,158+144*Indicator.Styles.Length);using var g=Graphics.FromImage(sample);Setup(g);
  g.Clear(C(0x18191b));
  using var logo=Logo(76,true);g.DrawImage(logo,42,30,42,42);
  Art.Text(g,"VoxH",27,new(90,28,88,43),Color.White,true,"Segoe UI");
  Art.Text(g,"5.0.1",15,new(181,33,52,38),C(0xff9c70),true,"Segoe UI");
  Art.Text(g,"悬浮栏  /  2 倍预览",17,new(828,27,225,47),C(0xb1b5bd),false,"Microsoft YaHei UI",StringAlignment.Far);
  string[] titles={"连接中","千问云端","本地离线","等你编辑","停止听写","设备异常"};
  Phase[] phases=[Phase.Connecting,Phase.Listening,Phase.Offline,Phase.Editing,Phase.Finishing,Phase.Error];
  for(int k=0;k<6;k++)Art.Text(g,titles[k],17,new(178+k*190,82,190,42),C(0xbec1c8));
  for(int row=0;row<Indicator.Styles.Length;row++){
   var (theme,name)=Indicator.Styles[row];
   int y=132+row*144;
   using var card=Pill(new(40,y,1280,132),23f);
   using var backdrop=new LinearGradientBrush(new Rectangle(40,y,1280,132),
        C(row==0?0xbad9d1:row==1?0xf5e4db:0x31373f),C(row==0?0x8ca4bf:row==1?0xc3cedb:0x222328),12f);
   g.FillPath(backdrop,card);
   Art.Text(g,name,19,new(44,y,151,132),C(row>=2?0xe8ebf0:0x1b252d),true);
   for(int k=0;k<6;k++){
    using var plate=Indicator.Base(2,theme);
    using(var f=Graphics.FromImage(plate))Indicator.Content(f,2,1,k==4?.36:.24,phases[k],theme);
    g.DrawImageUnscaled(plate,273+k*190-plate.Width/2,y+66-72);
   }
  }
  sample.Save("Glass.png",ImageFormat.Png);return 0;
 }
}
