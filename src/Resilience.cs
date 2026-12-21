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
 void SetRoute(RecognitionMode mode){
  if(session!=null||Bridge.Check(Bridge.Settings)){Tip("请先结束听写并关闭设置，再切换模式。");return;}
  if(mode==RecognitionMode.Offline&&!Local.Current.LocalServer&&!Local.Available()){Tip("未找到离线模型，请检查 Offline 文件夹。");return;}
  try{Local.Save(Local.Current with{Mode=mode});ApplySettings(true);}
  catch{Tip("切换失败，请检查设置。");}
 }
 readonly ToolStripMenuItem privacy=new("仅本地识别");
 void RouteLabel(){
  privacy.Checked=Local.Current.Mode==RecognitionMode.Offline;
  privacy.Text=privacy.Checked?"仅本地识别  ·  点击恢复自动":"仅本地识别";
 }
}
