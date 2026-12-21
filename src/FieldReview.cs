using System.Diagnostics;
using System.Text;

partial class Live {
 static Task<FocusMatch> LocateField(nint window,string app,bool caret,Func<bool> valid,Action denied,
                                    CancellationToken token,Action<nint,int[]> prepare=null){
  var timer=Stopwatch.StartNew();
  bool compat=Profiles.Rule(Local.Current,app)?.Mode=="compat";
  bool sensitive=Profiles.SensitiveHost(app);
  bool universal=Profiles.Compatible(Local.Current,app)&&(!sensitive||compat);
  return FocusAcquisition.Find(valid,
    ()=>GetForegroundWindow()==window?(universal?TargetFocusOrWindow(window):TargetFocus()):0,
    (h,n)=>{
     Action<int[]> hint=prepare!=null&&n==1&&!sensitive&&!compat?id=>prepare(h,id):null;
     var exact=EditorTarget.Read(caret,h,n,writableHint:hint);
     if(exact!=null||!universal)return exact;
     if(EditorTarget.IsHardBlocked(window,h)){denied();return null;}
     if(EditorTarget.IsFastFallback(window,h)||n>=3&&timer.ElapsedMilliseconds>=60&&(compat||KnownEditor(app)))
      return EditorTarget.TryFallback(window,h);
     return null;
    },token);
 }
 // One shot. No recognition session, hooks, test keystrokes or saved report.
 static async Task<string> InspectField(){
  await Task.Delay(3000);
  nint window=GetForegroundWindow();
  if(window==0||OwnPanel(window))return "请重试，点击检测后切换到其他应用的输入框。";
  string app=AppName(window);
  if(Profiles.Blocked(Local.Current,app))return app+" · 应用规则已禁用听写";
  bool blocked=false;
  bool Valid()=>!blocked&&GetForegroundWindow()==window;
  Task<FocusMatch> Find()=>LocateField(window,app,false,Valid,()=>blocked=true,CancellationToken.None);
  var first=await Find();
  if(blocked)return app+" · 控件受保护或不可编辑";
  if(first.Editor==null)return app+" · 未找到稳定的可编辑输入框，请检查焦点和应用权限";
  await Task.Delay(110);
  var next=await Find();
  var t=next.Editor;
  if(!Valid()||t==null||next.Handle!=first.Handle||!first.Editor.SameAs(t))
   return app+" · 焦点发生变化，请停在同一输入框重试";
  return app+(t.Fallback?" · 兼容模式，仅追加":t.Search?" · 搜索框":" · 标准输入框")+
      (t.Selected?" · 选中文本":t.Composing?" · 输入法组词中":" · 焦点稳定")+" · 未试写";
 }
 static async Task<int> ReportField(){
  try{
   using var output=Console.OpenStandardOutput();
   if(output==Stream.Null)return 1;
   var message=await InspectField();
   await output.WriteAsync(Encoding.UTF8.GetBytes(message));return 0;
  }catch{return 1;}
 }
}
