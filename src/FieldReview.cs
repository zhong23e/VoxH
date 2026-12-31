using System.Diagnostics;
using System.Text;

partial class Live {
 // Timing hint only. Never reuse an element, focus handle, text or permission.
 static readonly Dictionary<string,bool> preferred=new(StringComparer.OrdinalIgnoreCase);
 static void RememberEditor(string app,bool fallback){
  if(string.IsNullOrEmpty(app)||Profiles.SensitiveHost(app))return;
  if(preferred.Count>=64)preferred.Clear();
  preferred[app]=fallback;
 }
 static bool CodexHost(string app)=>app.Equals("codex",StringComparison.OrdinalIgnoreCase)||
                                    app.Equals("chatgpt",StringComparison.OrdinalIgnoreCase);
 static int FieldBudget(string app)=>CodexHost(app)?2400:FocusAcquisition.Budget;
 static EditorTarget ReadCompatible(Session x)=>x.target.KuGouSearch?KuGouField(x.window,x.focus):
    x.target.ClawChat?ChatField(x.window,x.focus,false):
    x.target.Composer?ComposerField(x.window,x.focus):EditorTarget.TryFallback(x.window,x.focus);
 async Task<bool> ConfirmStart(Session x){
  bool Valid()=>session==x&&!x.stopped&&!sleeping&&!sessionLocked&&!exiting&&x.target.MatchesClick(chatClick);
  if(!Valid())return false;
  // A single browser or toolkit HWND may now host a password field.
  // Re-read the focused element before granting the transport any audio.
  var current=await FocusAcquisition.Reconfirm(x.window,x.focus,x.target,x.focusGap,Valid,GetForegroundWindow,
      ()=>ActiveEditor(x),()=>x.target.Fallback?ReadCompatible(x):EditorTarget.Read(false,x.focus,2,x.target));
  if(current==null||!Valid()||!Same(x))return false;
  x.focusGap=0;x.target=current;return true;
 }
 static EditorTarget ComposerField(nint window,nint focus){
  if(TargetFocus()!=focus||GetForegroundWindow()!=window)return null;
  Gui g=new(){size=System.Runtime.InteropServices.Marshal.SizeOf<Gui>()};
  bool caret=GetGUIThreadInfo(0,ref g)&&g.active==window&&g.focus==focus&&g.caret!=0&&g.rect.Height>g.rect.Y;
  return EditorTarget.TryFallback(window,focus,composer:true,caret:caret);
 }
 static EditorTarget KuGouField(nint window,nint focus){
  if(window!=focus)return null;
  Gui g=new(){size=System.Runtime.InteropServices.Marshal.SizeOf<Gui>()};
  if(!GetGUIThreadInfo(0,ref g)||g.active!=window||g.focus!=focus||g.caret!=focus||g.rect.Height<=g.rect.Y)return null;
  GetWindowThreadProcessId(window,out uint pid);
  return EditorTarget.ReadKuGou(focus,(int)pid);
 }
 static Task<FocusMatch> LocateField(nint window,string app,bool caret,Func<bool> valid,Action denied,
                                    CancellationToken token,Action<nint,int[]> prepare=null){
  var timer=Stopwatch.StartNew();
  bool compat=Profiles.Rule(Local.Current,app)?.Mode=="compat";
  bool sensitive=Profiles.SensitiveHost(app);
  bool codex=CodexHost(app),kugou=app.Equals("KuGou",StringComparison.OrdinalIgnoreCase);
  bool previousCompat=prepare!=null&&!sensitive&&preferred.GetValueOrDefault(app);
  bool universal=Profiles.Compatible(Local.Current,app)&&(!sensitive||compat);
  return FocusAcquisition.Find(valid,
    ()=>GetForegroundWindow()==window?(universal?TargetFocusOrWindow(window):TargetFocus()):0,
    (h,n,reject)=>{
     if(kugou&&universal&&window==h&&EditorTarget.IsKuGouWindow(h))return KuGouField(window,h);
     // Probe the clicked Flutter view before a generic UIA descendant
     // search can exhaust the budget during a composer redraw.
     if(universal&&ClawHost(app)&&chatClick is {} click&&click.View==h&&EditorTarget.InChatRow(h,click.Point)){
      // During a Flutter redraw the HWND can persist while the actual message
      // field vanishes. Never silently turn a clicked composer into generic input.
      var chat=ChatField(window,h,true);
      if(chat==null&&n>=5&&timer.ElapsedMilliseconds>=800&&EditorTarget.IsHardBlocked(window,h))reject();
      return chat;
     }
     Action<int[]> hint=prepare!=null&&n==1&&!sensitive&&!compat?id=>prepare(h,id):null;
     var exact=EditorTarget.Read(caret,h,n,writableHint:hint);
     if(exact!=null||!universal)return exact;
     if(ClawHost(app)||kugou){
      if(n>=5&&timer.ElapsedMilliseconds>=350&&EditorTarget.IsHardBlocked(window,h))reject();
      return null;
     }
     // A newly activated Chromium window can still report the old document
     // or a toolbar button. Retry without starting capture on that element.
     if(codex)return n>=3&&timer.ElapsedMilliseconds>=320?ComposerField(window,h):null;
     if(compat||KnownEditor(app)||EditorTarget.IsFastFallback(window,h)){
      if(n>=(previousCompat?2:3)&&timer.ElapsedMilliseconds>=(previousCompat?12:60)){
       var target=EditorTarget.TryFallback(window,h);
       if(target==null&&n>=5&&timer.ElapsedMilliseconds>=350&&EditorTarget.IsHardBlocked(window,h))reject();
       return target;
      }
     }
     return null;
    },token,FieldBudget(app),denied);
 }
 // Pump WinEvents during the switch to the target. No recognition session,
 // test keystrokes, low-level input hooks or saved report.
 static int RunFieldReport(){
  using var clicks=new ChatClicks();
  using var timer=new System.Windows.Forms.Timer{Interval=3000};
  int result=1;
  timer.Tick+=async (_,_)=>{
   timer.Stop();
   try{result=await ReportField();}finally{Application.ExitThread();}
  };
  timer.Start();Application.Run();return result;
 }
 static string MissingField(string app){
  if(!ClawHost(app)||!Profiles.Compatible(Local.Current,app))return Language.English?
    "Click inside a writable field or open Dictation pad from the tray.":"请点击可编辑的输入框，或右键托盘图标打开「听写草稿」。";
  var click=chatClick;
  if(click==null)return Language.English?"ClawChat · No click detected. Click inside the message box.":"ClawChat · 未收到输入框点击，请单击底部消息框中间。";
  if(!EditorTarget.InChatRow(click.View,click.Point))return Language.English?
   "ClawChat · Click the last line of the message, away from the buttons.":"ClawChat · 点击位置在消息文字区外，请点最后一行文字旁边。";
  Gui g=new(){size=System.Runtime.InteropServices.Marshal.SizeOf<Gui>()};
  if(!GetGUIThreadInfo(0,ref g)||g.focus!=click.View||g.capture!=0||(g.flags&30)!=0||g.caret!=0&&g.caret!=click.View)
   return Language.English?"ClawChat · Focus changed. Close any open menus and refocus the draft.":"ClawChat · 焦点已改变，请关闭弹层后点回草稿。";
  if(g.caret==0||g.rect.Location.IsEmpty)return Language.English?
   "ClawChat · No system caret. Click directly after the last word.":"ClawChat · 系统光标缺失，请点在最后一个字的右侧。";
  return Language.English?"ClawChat · Could not verify the editor and caret together.":"ClawChat · 系统光标和消息框未能匹配，已暂停听写。";
 }
 static async Task<string> InspectField(){
  nint window=GetForegroundWindow();
  if(window==0||OwnPanel(window))return "请重试，点击检测后切换到其他应用的输入框。";
  string app=AppName(window);
  if(app.Length==0)return Language.English?"Cannot verify the app.":"无法确认目标应用，请检查权限。";
  if(Profiles.Blocked(Local.Current,app))return app+" · 应用规则已禁用听写";
  bool blocked=false;
  bool Valid()=>!blocked&&GetForegroundWindow()==window;
  Task<FocusMatch> Find()=>LocateField(window,app,false,Valid,()=>blocked=true,CancellationToken.None);
  var first=await Find();
  if(blocked)return app+" · 控件受保护或不可编辑";
  if(first.Editor==null)return app+(ClawHost(app)&&Profiles.Compatible(Local.Current,app)
    ?" · 请重新检测，并在 3 秒内单击底部消息框的文字区域":" · 未找到稳定的可编辑输入框，请检查焦点和应用权限");
  await Task.Delay(110);
  var next=await Find();
  var t=next.Editor;
  if(!Valid()||t==null||next.Handle!=first.Handle||!first.Editor.SameAs(t))
   return app+" · 焦点发生变化，请停在同一输入框重试";
  return app+(t.ClawChat?" · 消息框，仅追加":t.KuGouSearch?" · 搜索框，仅追加":t.Fallback?" · 兼容模式，仅追加":t.Search?" · 搜索框":" · 标准输入框")+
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
