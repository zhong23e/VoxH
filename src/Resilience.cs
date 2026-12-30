using System.Runtime.InteropServices;
using System.Diagnostics;

partial class Live {
 [DllImport("shell32")]static extern int SHQueryUserNotificationState(out int state);
 [DllImport("kernel32",CharSet=CharSet.Unicode)]static extern int RegisterApplicationRestart(string commandLine,int flags);
 [DllImport("kernel32")]static extern int UnregisterApplicationRestart();
 static bool InGame(){
  try{return SHQueryUserNotificationState(out var state)>=0&&state==3;}catch{return false;}
 }
 // No resident watchdog. Restore a single clean engine after a managed crash.
 // The child waits for the parent mutex to disappear. Never restart capture.
 static long recoverAfter;
 static int restarting;
 static void SetupRestart(bool enabled){
  try{if(enabled)RegisterApplicationRestart("/quiet /recover",12);else UnregisterApplicationRestart();}catch{}
 }
 static void Crash(){
  if(!Local.Current.Recovery||Environment.TickCount64<recoverAfter||Interlocked.Exchange(ref restarting,1)!=0)return;
  try{
   Bridge.Launch(Environment.ProcessPath,$"/quiet /recover {Environment.ProcessId}");
   UnregisterApplicationRestart();
  }catch{}
 }
 static void PrepareRecovery(string[] args) {
  int recovery=Array.IndexOf(args,"/recover");
  if(recovery>=0) {
   recoverAfter=Environment.TickCount64+120000;
   if(recovery+1<args.Length&&int.TryParse(args[recovery+1],out int pid)&&pid!=Environment.ProcessId) {
    try{
     using var parent=Process.GetProcessById(pid);
     if(parent.MainModule?.FileName==Environment.ProcessPath)parent.WaitForExit(6000);
    }catch{}
   }
  }
  Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
  AppDomain.CurrentDomain.UnhandledException+=(_,_)=>Crash();
 }
 // Windows can drop a slow low-level hook without notice. Reinstall it every 30 s while idle.
 readonly System.Windows.Forms.Timer repair=new(){Interval=30000};
 void RefreshKeys(){
  if(session!=null||exiting||sessionLocked||sleeping||Mod()||Down(72)||Down(27)||heldKey!=0&&Down(heldKey))return;
  InstallShortcut();
 }
 bool temporaryLocal {
  get=>Connection.LocalOverride;
  set=>Connection.LocalOverride=value;
 }
 internal static Options EffectiveRoute(Options saved,bool local)=>local?saved with{
    Mode=RecognitionMode.Offline,Fast=false,WarmIdle=false,CloudFallback=false}:saved;
 static string ModeName(RecognitionMode mode)=>mode switch{
  RecognitionMode.Api=>Language.English?"Public API":"公网 API",
  RecognitionMode.Cloud=>Language.English?"Cloud only":"仅云端",
  RecognitionMode.Offline=>Language.English?"Local only":"仅本地",
  _=>Language.English?"Automatic":"自动切换"
 };
 string RouteAction()=>temporaryLocal?(Language.English?"Restore ":"恢复")+ModeName(Local.Current.Mode):
    Local.Current.Mode==RecognitionMode.Offline?(Language.English?"Switch recognition mode…":"切换识别方式…"):
    Language.English?"Local until restart":"临时仅本地 · 重启恢复";
 static bool CanUseRoute(Options next){
  if(next.UseServer()){
   try{LocalEndpoint.Validate(next);return true;}catch{return false;}
  }
  if(next.Mode==RecognitionMode.Offline)return Local.Available();
  return Profiles.Has(Profiles.Primary(next))||next.Mode==RecognitionMode.Auto&&Local.Available();
 }
 bool RouteIdle()=>session==null&&!exiting&&!sessionLocked&&!sleeping&&!Bridge.Check(Bridge.Settings);
 void ToggleLocal(){
  if(!RouteIdle()){Tip("请先结束听写并关闭设置，再切换模式。");return;}
  var saved=Local.Current;
  if(!temporaryLocal&&saved.Mode==RecognitionMode.Offline){
   // An explicitly saved local preference has no previous service. Only
   // change it after a direct choice, never by unchecking a privacy switch.
   var picker=new ContextMenuStrip{ShowImageMargin=false};
   foreach(var mode in new[]{RecognitionMode.Api,RecognitionMode.Cloud,RecognitionMode.Auto}){
    var next=saved with{Mode=mode};
    if(!CanUseRoute(next))continue;
    picker.Items.Add(ModeName(mode),null,(_,_)=>{
     if(!RouteIdle()||Local.Current!=saved||!CanUseRoute(next))return;
     try{Local.Save(next);ApplySettings(true);Tip(ModeName(mode));}
     catch{Tip("切换失败，请检查设置。");}
    });
   }
   picker.Items.Add(Language.English?"Settings…":"听写设置…",null,(_,_)=>Settings());
   picker.Closed+=(_,_)=>picker.Dispose();picker.Show(Cursor.Position);
   return;
  }
  bool local=!temporaryLocal;
  if(!CanUseRoute(EffectiveRoute(saved,local))){
   Tip(Language.English?"Service unavailable. Check settings.":"目标服务未配置或不可用，请先检查设置。");return;
  }
  nextLocal.Clear();
  temporaryLocal=local;
  updating?.Cancel();Connection.Invalidate();
  if(!local)Connection.Prepare();
  RouteLabel();Tip(local?(Language.English?"Local until restart":"临时仅本地，重启后恢复原设置。"):ModeName(saved.Mode));
 }
 readonly ToolStripMenuItem privacy=new("仅本地识别");
 void RouteLabel(){
  privacy.Checked=temporaryLocal||Local.Current.Mode==RecognitionMode.Offline;
  privacy.Text=RouteAction();
 }
}
