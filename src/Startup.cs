using System.Runtime.InteropServices;
static class Startup {
 public static string Link=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"VoxH.lnk");
 public static bool Enabled=>File.Exists(Link);
 public static bool Matches(){
  if(!Enabled)return false;
  dynamic ws=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));dynamic l=ws.CreateShortcut(Link);
  try{return string.Equals((string)l.TargetPath,Bridge.EnginePath,StringComparison.OrdinalIgnoreCase)&&(string)l.Arguments=="/quiet";}
  finally{Marshal.ReleaseComObject(l);Marshal.ReleaseComObject(ws);}
 }
 public static void Set(bool enabled){
  if(Enabled&&!Matches())throw new IOException("Existing shortcut belongs to another app.");
  if(enabled==Enabled)return;
  if(!enabled){File.Delete(Link);return;}
  dynamic ws=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));dynamic l=ws.CreateShortcut(Link);
  try{
   l.TargetPath=Bridge.EnginePath;l.Arguments="/quiet";l.WorkingDirectory=AppContext.BaseDirectory;
   l.IconLocation=Bridge.EnginePath+",0";l.Description="VoxH · 登录后静默启动，Win + H 听写";l.Save();
  }finally{Marshal.ReleaseComObject(l);Marshal.ReleaseComObject(ws);}
  if(!Matches())throw new IOException("Startup link verification failed.");
 }
}
