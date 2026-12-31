using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using static System.Runtime.InteropServices.Marshal;
partial class Live:Form{
 delegate nint Proc(int code,nint w,nint l);
 [DllImport("user32")]static extern nint SetWindowsHookExW(int id,Proc p,nint module,uint thread);
 [DllImport("user32")]static extern bool UnhookWindowsHookEx(nint h);
 [DllImport("kernel32")]static extern nint GetModuleHandleW(nint name);
 [DllImport("user32")]static extern nint CallNextHookEx(nint h,int code,nint w,nint l);
 [DllImport("user32")]static extern short GetAsyncKeyState(int k);
 [DllImport("user32")]static extern nint GetForegroundWindow();
 [DllImport("user32")]static extern bool GetGUIThreadInfo(uint thread,ref Gui g);
 [StructLayout(LayoutKind.Sequential)]struct Gui{public int size,flags;public nint active,focus,capture,menu,move,caret;public Rectangle rect;}
 [StructLayout(LayoutKind.Explicit,Size=40)]struct Input{
  [FieldOffset(0)]public uint type;[FieldOffset(8)]public ushort vk;[FieldOffset(10)]public ushort ch;
  [FieldOffset(12)]public uint flags;[FieldOffset(24)]public nuint tag;
 }
 [DllImport("user32")]static extern uint SendInput(uint count,Input[] keys,int size);
 // Random per process so other programs cannot mark their injected keys as ours.
 static readonly nuint InjectionTag=(nuint)(BitConverter.ToUInt64(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8))|1);
 static Input K(int vk,uint flags=0,char ch='\0')=>new Input{type=1,vk=(ushort)vk,flags=flags,ch=ch,tag=InjectionTag};
 static bool Down(int k)=>GetAsyncKeyState(k)<0;
 static nint TargetFocus(){
  nint window=GetForegroundWindow();
  if(window==0)return 0;
  Gui g=new(){size=SizeOf<Gui>()};
  if(GetGUIThreadInfo(0,ref g)){
   if((g.flags&30)!=0)return 0;
   if(g.focus!=0&&g.active==window)return g.focus;
  }
  uint thread=GetWindowThreadProcessId(window,out _);
  g=new(){size=SizeOf<Gui>()};
  return thread!=0&&GetGUIThreadInfo(thread,ref g)&&g.active==window&&(g.flags&30)==0?g.focus:0;
 }
 static nint TargetFocusOrWindow(nint window){
  if(window==0||GetForegroundWindow()!=window)return 0;
  nint f=TargetFocus();
  if(f!=0)return f;
  Gui g=new(){size=SizeOf<Gui>()};
  if(GetGUIThreadInfo(0,ref g)&&(g.flags&30)==0&&g.active==window)return window;
  uint thread=GetWindowThreadProcessId(window,out _);
  g=new(){size=SizeOf<Gui>()};
  return thread!=0&&GetGUIThreadInfo(thread,ref g)&&(g.flags&30)==0&&g.active==window?window:0;
 }
 // A missing child HWND is not evidence that focus moved to the parent.
 // Root-only targets can still use their original top-level handle.
 static nint ActiveEditor(Session x)=>x.target?.Fallback==true&&x.focus==x.window?
     TargetFocusOrWindow(x.window):TargetFocus();
 static bool Same(Session x)=>x.window==GetForegroundWindow()&&
  x.target?.MatchesClick(chatClick)!=false&&x.focus==ActiveEditor(x);
 static bool Other()=>Down(16)||Down(17)||Down(18);
 static bool Mod()=>Other()||Down(91)||Down(92);

 const string title="VoxH";
 readonly ToolStripMenuItem timing=new("首次上屏 · 暂无记录"){Enabled=false};
 readonly NotifyIcon tray=new();
 readonly ContextMenuStrip menu=new();
 TrayMenu trayPopup;
 readonly Proc key,mouse;
 readonly ShortcutPump shortcutPump;
 readonly System.Windows.Forms.Timer tick=new(){Interval=35};
 Icon brand;
 bool inverse;
 void UpdateTrayMark(){
  bool dark=Art.DarkTaskbar();
  int n=SystemInformation.SmallIconSize.Width;
  if(brand!=null&&dark==inverse&&brand.Width==n)return;
  var next=Art.ShellMark(dark,n);
  var old=brand;
  tray.Icon=next;brand=next;inverse=dark;
  old?.Dispose();
 }
 Indicator status;
 Phase? displayed;
 readonly Bridge bridge=new();
 readonly EventWaitHandle readyFlag,recordingFlag;
 DateTime keyStamp;
 [DllImport("user32")]static extern uint GetWindowThreadProcessId(nint hwnd,out uint process);
 static bool OwnPanel(nint handle){
  GetWindowThreadProcessId(handle,out uint pid);
  if(pid==0)return false;
  try{using var proc=Process.GetProcessById((int)pid);return proc.ProcessName=="VoxH.Settings";}catch{return false;}
 }
 volatile Session session;
 readonly NextLocal nextLocal=new();
 nint hook,mousehook;
 bool escapeHeld,installing,exiting,sessionLocked,sleeping;
 DictationKey shortcut=DictationKey.Parse(Local.Current.Shortcut);
 int heldKey;
 int win;
 [DllImport("user32")]static extern bool ClientToScreen(nint hwnd,ref Point pt);
 [DllImport("user32")]static extern int RegisterWindowMessageW([MarshalAs(UnmanagedType.LPWStr)]string msg);
 [DllImport("wtsapi32")]static extern bool WTSRegisterSessionNotification(nint hwnd,uint flags);
 [DllImport("wtsapi32")]static extern bool WTSUnRegisterSessionNotification(nint hwnd);
 readonly int explorerStarted=RegisterWindowMessageW("TaskbarCreated");
 static Rectangle Caret(Session x,bool composing=false) {
  if(!composing&&x.cfg.Place!=Placement.Caret)return Rectangle.Empty;
  Gui gui=new(){size=SizeOf<Gui>()};
  if(GetGUIThreadInfo(0,ref gui)&&gui.caret!=0&&gui.focus==x.focus) {
   // GUITHREADINFO gives a Win32 RECT: its last two integers are right and bottom.
   var pos=gui.rect.Location;
   int w=Math.Clamp(gui.rect.Width-gui.rect.X,1,120);
   int h=Math.Clamp(gui.rect.Height-gui.rect.Y,1,180);
   if(ClientToScreen(gui.caret,ref pos))return new Rectangle(pos,new(w,h));
  }
  return x.target?.Caret??Rectangle.Empty;
 }
 void Settings() {
  if(session!=null)Cancel();
  if(Bridge.Signal(Bridge.Activate))return;
  try{Bridge.Launch(Bridge.PanelPath);}
  catch{Tip("没有找到 VoxH.Settings.exe，听写仍可使用。");}
 }
 void ApplySettings(bool force=false){
  nextLocal.Clear();
  var previous=Local.Current;
  Local.Reload();Language.Reload();
  shortcut=DictationKey.Parse(Local.Current.Shortcut);
  if(!Local.Current.KeepHistory)ClearHistory();
  if(Local.Current.Mode==RecognitionMode.Offline||previous.Mode!=Local.Current.Mode)temporaryLocal=false;
  if(!Local.Current.AutoUpdate||Local.Current.Mode==RecognitionMode.Offline)updating?.Cancel();
  bool edited=previous.Binding()!=Local.Current.Binding();
  bool routeChanged=previous.AccountId!=Local.Current.AccountId||previous.Provider!=Local.Current.Provider||previous.Provider==CloudVendor.Custom&&edited;
  if(session!=null)Cancel();
  if(edited)Metrics.ResetCustom();
  if(force||previous.SpeechLanguage!=Local.Current.SpeechLanguage||routeChanged||!string.IsNullOrEmpty(previous.AccountId)||previous.Streaming!=Local.Current.Streaming||previous.Mode!=Local.Current.Mode||previous.Fast!=Local.Current.Fast||previous.WarmIdle!=Local.Current.WarmIdle||keyStamp!=Local.KeyStamp) {
   if(Local.Current.Mode==RecognitionMode.Offline&&session!=null)Cancel();
   keyStamp=Local.KeyStamp;Connection.Invalidate();
   if(Local.Current.Fast&&session==null)Connection.Prepare();
  }
  if(!Local.Current.Learn){candidates.Clear();review.Visible=false;}
  if(!Local.Current.Undo)DropUndo();
  if(!Local.Current.Rescue)ClearFragment();
  RouteLabel();SetupRestart(Local.Current.Recovery);
  Metrics.RefreshAccounts();
  if(Local.Current.SaveStats||previous.SaveStats)Metrics.Persist(Local.Current.SaveStats);
  bridge.Publish();
  if(Metrics.StorageError)Tip("统计文件写入失败，请检查本地权限。");
 }
 void PublishStats(){
  timing.Text=Metrics.Last?.Summary??"首次上屏 · 暂无记录";
  bridge.Publish();
 }
 public Live() {
  key=Keyboard;mouse=MouseEvent;
  var handle=Handle;
  shortcutPump=new(this);
  readyFlag=bridge.Flag(Bridge.Ready);recordingFlag=bridge.Flag(Bridge.Active);
  keyStamp=Local.KeyStamp;
  bridge.Listen(Bridge.Reload,this,()=>ApplySettings());bridge.Listen(Bridge.Clear,this,()=>{Metrics.Clear();ClearLog();});
  Metrics.Changed+=PublishStats;
  bridge.Listen("Language",this,Language.Reload);
  bridge.Listen("Practice",this,OpenPractice);
  WTSRegisterSessionNotification(handle,0);
  menu.Items.Add("VoxH  5.0.1    ·    Win + H").Enabled=false;
  menu.Items.Add(timing);
  menu.Items.Add(new ToolStripSeparator());
  RouteLabel();
  privacy.Click+=(_,_)=>ToggleLocal();
  review.Click+=(_,_)=>ReviewWord();
  menu.Items.Add(privacy);menu.Items.Add(review);
  menu.Items.Add("听写设置",null,(_,_)=>Settings());
  menu.Items.Add("重新连接 Win + H",null,(_,_)=>InstallShortcut(true));
  menu.Items.Add("退出听写引擎，恢复系统 Win + H",null,(_,_)=>Close());
  tray.BalloonTipClicked+=(_,_)=>{
   if(draftOfferUntil>Environment.TickCount64&&!sessionLocked&&!sleeping&&!exiting&&session==null){
    draftOfferUntil=0;OpenPractice();
   }
  };
  tray.DoubleClick+=(_,_)=>Settings();
  tray.MouseUp+=(_,e)=>{if(e.Button==MouseButtons.Right)ShowTrayMenu(Cursor.Position);};
  UpdateTrayMark();tray.Text=title+" · Win + H";tray.Visible=true;
  InstallShortcut();
  PublishStats();
  if(Local.LoadError is {} loadError)Tip(loadError);
  tick.Tick+=(_,_)=>CheckSession();
  forgetFragment.Tick+=(_,_)=>ClearFragment();
  expireUndo.Tick+=(_,_)=>DropUndo();
  repair.Tick+=(_,_)=>RefreshKeys();repair.Start();
  EditorTarget.Prime();
  _=Task.Run(Session.PrimeText);
  Connection.ObserveNetwork();
  SetupRestart(Local.Current.Recovery);
  Connection.Prepare();
 }
 void SafeBeginInvoke(Action action){
  if(exiting||IsDisposed||!IsHandleCreated)return;
  try{BeginInvoke(action);}catch(Exception e)when(e is InvalidOperationException or ObjectDisposedException){}
 }
 protected override void WndProc(ref Message m){
  if(!exiting&&readyFlag!=null&&m.Msg!=0) {
   // Settings, theme, high contrast, DPI, or a new taskbar. No polling.
   if(m.Msg is 0x1A or 0x31A or 0x15 or 0x2E0||m.Msg==explorerStarted)
    SafeBeginInvoke(()=>{if(!exiting)UpdateTrayMark();});
   bool changed=false;
   if(m.Msg==0x02B1&&m.WParam is 7 or 8) {sessionLocked=m.WParam==7;changed=true;}
   if(m.Msg==0x218&&m.WParam is 4 or 18) {sleeping=m.WParam==4;changed=true;}
   if(changed&&(sessionLocked||sleeping)) {nextLocal.Clear();Interlocked.Increment(ref cancelledStarts);queuedStart=null;chatClick=null;draftOfferUntil=0;ClearLog();ClearFragment();DropUndo();candidates.Clear();review.Visible=false;Cancel();ClearHistory();Connection.Suspend();}
   else if(changed||m.Msg==explorerStarted) {
    if(changed)Connection.Resume();
    SafeBeginInvoke(()=>{if(!exiting)InstallShortcut();});
   }
  }
  base.WndProc(ref m);
 }
 async void InstallShortcut(bool manual=false) {
  if(installing||exiting)return;
  installing=true;
  try{
   for(int i=0;i<4&&!IsDisposed;i++) {
    if(i>0)await Task.Delay(450*i);
    if(IsDisposed||exiting)return;
    var next=SetWindowsHookExW(13,key,GetModuleHandleW(0),0);
    if(next==0)continue;
    var previous=hook;hook=next;
    if(previous!=0)UnhookWindowsHookEx(previous);
    heldKey=0;escapeHeld=false;win=0;
    _=shortcutPump.Bind();
    tray.Text=title+" · Win + H";
    readyFlag.Set();
    if(manual)Tip("Win + H 已重新连接。");
    return;
   }
   tray.Text=title+Language.T(" · 快捷键连接失败");
   Tip("无法接管 Win + H，右键托盘图标可重新连接。");
  }finally{installing=false;}
 }
 protected override void SetVisibleCore(bool value)=>base.SetVisibleCore(false);
 protected override void OnFormClosed(FormClosedEventArgs e) {
  exiting=true;nextLocal.Clear();updating?.Cancel();Cancel();ClearLog();ClearHistory();ClearFragment();forgetFragment.Dispose();repair.Dispose();expireUndo.Dispose();Connection.StopObserving();
  SetupRestart(false);Interlocked.Exchange(ref restarting,1);Connection.Invalidate();WTSUnRegisterSessionNotification(Handle);
  shortcutPump.Dispose();
  if(hook!=0)UnhookWindowsHookEx(hook);
  Metrics.FlushPending();
  readyFlag.Reset();recordingFlag.Reset();Metrics.Changed-=PublishStats;bridge.Dispose();tray.Dispose();brand?.Dispose();menu.Dispose();trayPopup?.Dispose();status?.Dispose();tick.Dispose();
  Application.ExitThread();base.OnFormClosed(e);
 }
 void ShowTrayMenu(Point anchor){
  if(exiting)return;
  trayPopup??=new TrayMenu();
  bool offlineOnly=Local.Current.Mode==RecognitionMode.Offline;
  string modeText=Local.Current.Mode switch{RecognitionMode.Offline=>"仅本地",RecognitionMode.Cloud=>"仅云端",_=>"自动切换"};
  if(!offlineOnly)modeText+=" · "+Profiles.Name(Profiles.Primary(Local.Current));
  if(Local.Current.UseServer())modeText=Local.Current.PublicApi()?"公网 API":"本机服务";
  if(temporaryLocal)modeText=Language.English?"Temporary local":"临时仅本地";
  string detail=diagnostics.Last is {} prev?(Language.English?"Last ":"上次 ")+prev.Route+" · "+prev.Outcome:"就绪";
  var items=new List<TrayMenu.Entry>();
  if(temporaryLocal||offlineOnly||Local.Available()||Local.Current.LocalServer)items.Add(new(RouteAction(),0,ToggleLocal,Toggle:!offlineOnly,Checked:temporaryLocal));
  items.Add(new(Language.English?"Dictation diagnostics…":"听写诊断 · 最近 20 次…",3,ShowLog));
  if(CanUndoCorrection)items.Add(new(Language.English?"Undo last dictionary change…":"撤回上次词典修改…",1,UndoCorrection));
  if(fragment.Peek(Environment.TickCount64)!=null)items.Add(new(Language.English?"Recover into pad":"恢复未写入文字到草稿",1,RecoverIntoPad,Dot:true));
  if(review.Visible||candidates.Pending!=null)items.Add(new($"查看建议词条（{candidates.Size}）…",1,ReviewWord,Dot:true));
  if(!temporaryLocal&&Switchable().Count()>1)items.Add(new("切换语音账号…",3,SwitchAccount));
  if(Local.Current.KeepHistory&&history.Count>0)items.Add(new(Language.English?"Recent dictations…":"最近听写…",1,ShowHistory));
  items.Add(new(Language.English?"Dictation pad…":"听写草稿…",1,OpenPractice));
  items.Add(new("听写设置",2,Settings));
  items.Add(new(Language.English?"Check GitHub releases":"检查 GitHub 版本",3,()=>{
   if(session!=null)return;
   if(!Bridge.Signal("OpenUpdates"))try{Bridge.Launch(Bridge.PanelPath,"/updates");}catch{Tip("没有找到 VoxH.Settings.exe，听写仍可使用。");}
  }));
  if(Updates.Managed)items.Add(new(Language.English?"Check installation channel":"检查安装更新源",3,()=>CheckRelease(true)));
  items.Add(new("重新连接 Win + H",3,()=>InstallShortcut(true)));
  items.Add(new("退出并恢复系统 Win + H",4,Close,SeparatorBefore:true));
  trayPopup.Popup(anchor,"5.0.1",(Language.English?"Mode  ":"当前  ")+Language.T(modeText)+"\n"+Language.T(detail),items.Select(e=>e with{Text=Language.T(e.Text)}).ToList());
 }
 long draftOfferUntil;
 void Tip(string text){
  draftOfferUntil=0;
  if(!exiting)tray.ShowBalloonTip(2000,title,Language.T(text),ToolTipIcon.Info);
 }
 void OfferPad(string text){
  Tip(Language.T(text)+(Language.English?" Click to open Dictation pad.":" 点击此通知打开听写草稿。"));
  draftOfferUntil=Environment.TickCount64+12000;
 }
 void RecoverIntoPad(){
  if(session!=null||exiting||sleeping||sessionLocked||!Local.Current.Rescue)return;
  if(fragment.Peek(Environment.TickCount64) is not {} value)return;
  OpenPractice();
  if(practice?.Controls.OfType<TextBox>().FirstOrDefault() is not {} box)return;
  box.AppendText((box.TextLength==0?"":Environment.NewLine)+value);
  ClearFragment();box.Focus();
 }
 static bool MainClick(int message)=>message is 0x201 or 0x204;
 static bool IsStopKey(int k,bool stopOnBackspace,bool stopOnEnter)=>
    k==27||k==13&&stopOnEnter||k==8&&stopOnBackspace;
 enum EnterAction { Stop, Edit, NextMessage }
 static EnterAction EnterFor(Session x,bool injected,bool altOrWin,bool ctrl=false,bool shift=false,bool composing=false){
  if(injected||altOrWin||x is not {started:true,stopped:false,Finishing:false,target:not null,focusGap:0}
      ||x.restrictedInput||!x.CanWrite(x))return EnterAction.Stop;
  // A UIA composition can outlive its commit. Only trust it once, so a
  // second Enter immediately after picking a candidate can still send.
  if(!ctrl&&x.choosing==null&&(shift||composing||x.commitHint==0&&x.WaitForIme(x.target)))
   return EnterAction.Edit;
  return x.cfg.StopOnEnter?EnterAction.Stop:EnterAction.NextMessage;
 }
 static void ConfirmEdit(Session x){
  x.Protect(150);x.requireSameEditor=true;x.replacement=null;
  x.movedAt=x.lastTyped=Environment.TickCount64;
  x.HintCommit(x.lastTyped);ForgetCorrection(x);x.deleted.Clear();
  Recheck(x,55);
 }
 void StopForSend(Session x)=>Cut(x,settle:true,reason:x.written==0?RunEnd.EarlyStop:RunEnd.Written);
 static bool ConfirmMessage(Session x){
  if(x.Finishing||!x.CanWrite(x))return false;
  if(x.enterHeld){
   // Let the app repeat the key, but only split recognition once per press.
   x.Protect(150);x.requireSameEditor=true;Recheck(x,80);
   return true;
  }
  if(!x.NextMessage())return false;
  x.enterHeld=true;
  ForgetCorrection(x);
  x.ResetImeHint();
  x.movedAt=x.lastTyped=Environment.TickCount64;
  x.requireSameEditor=true;
  x.replacement=null;
  Recheck(x,80);
  return true;
 }
 object queuedStart;
 enum ShortcutAction {Start,CancelPending,Stop}
 static ShortcutAction ShortcutFor(bool queued,Session current)=>current is {stopped:false}?
    (current.started?ShortcutAction.Stop:ShortcutAction.CancelPending):queued?ShortcutAction.CancelPending:ShortcutAction.Start;
 void NotifyCancelledStart()=>SafeBeginInvoke(()=>Tip(Language.English?
  "The second shortcut cancelled dictation before it started.":"再次按下了快捷键，已取消本次听写启动。"));
 void Cut(Session x,bool settle=false,bool allowUndo=false,RunEnd reason=RunEnd.Cancelled) {
  if(x.stopped)return;
  if(!allowUndo||!x.started||x.Finishing)x.EndReason(reason);
  else if(x.written==0)x.EndReason(RunEnd.EarlyStop);
  x.CloseOutput(allowUndo,settle);
  SafeBeginInvoke(()=>{if(session==x)Cancel(settle);});
 }
 static void Recheck(Session x,int delay){
  x.verify=true;x.nextCheck=Environment.TickCount64+delay;
  x.checkVersion++;
 }
 nint MouseEvent(int code,nint w,nint l){
  if(code==0&&session is {} x&&!x.stopped){
   int message=(int)w;
   if(status!=null&&(message==0x201||status.Dragging&&message is (0x200 or 0x202))
       &&status.DragMessage(message,new Point(ReadInt32(l),ReadInt32(l,4))))return 1;
   if(x.choosing is {Released:false,DownAt:not null} gesture&&message is 0x200 or 0x202){
    var pt=new Point(ReadInt32(l),ReadInt32(l,4));
    if(message==0x202)ReleaseGesture(x,gesture,pt,(ReadInt32(l,12)&3)!=0);
    else if(!gesture.Near(pt))Cut(x,reason:RunEnd.Focus);
   }else if(MainClick(message)){
    physicalAction++;x.movedAt=Environment.TickCount64;ForgetCorrection(x);x.deleted.Clear();
    var pt=new Point(ReadInt32(l),ReadInt32(l,4));
    if(x.Finishing||x.target==null||x.focusGap!=0||GetForegroundWindow()!=x.window)Cut(x,reason:RunEnd.Focus);
    else if(message==0x201&&(ReadInt32(l,12)&3)==0&&(x.choosing!=null||x.target.Fallback||x.target.Outside(pt)||
       CheckSendTarget(x)&&x.target.Id[0]!=-19&&x.target.Bounds.Right-pt.X<=64*EditorTarget.ChatDpi(x.window)/96))
     BeginGesture(x,pt);
    else if(x.choosing!=null||x.target.Fallback||x.target.Outside(pt))Cut(x,reason:RunEnd.Focus);
    else{if(x.WaitForIme(x.target))x.HintCommit(Environment.TickCount64);x.Protect(120);Recheck(x,48);}
   }else if(message is 0x207 or 0x20b) {x.Protect(110);Recheck(x,45);}
   else if(message is 0x20a or 0x20e)x.nextCheck=Environment.TickCount64+45;
  }
  return CallNextHookEx(0,code,w,l);
 }
 [DllImport("imm32")]static extern nint ImmGetContext(nint hwnd);
 [DllImport("imm32")]static extern bool ImmReleaseContext(nint hwnd,nint context);
 [DllImport("imm32")]static extern int ImmGetCompositionStringW(nint context,uint index,nint buffer,uint bytes);
 static bool Composing(nint hwnd) {
  var c=ImmGetContext(hwnd);if(c==0)return false;
  try{return ImmGetCompositionStringW(c,8,0,0)>0;}finally{ImmReleaseContext(hwnd,c);}
 }
 nint Keyboard(int code,nint w,nint l){
  // KBDLLHOOKSTRUCT.flags: LLKHF_INJECTED=0x10, LLKHF_LOWER_IL_INJECTED=0x02, LLKHF_UP=0x80.
  int flags=code==0?ReadInt32(l,8):0;
  bool injected=(flags&0x12)!=0;
  if(code==0&&!(injected&&(nuint)ReadIntPtr(l,16)==InjectionTag)) {
   int k=ReadInt32(l);bool up=(flags&128)!=0;
   bool modifier=k is 16 or 17 or 18 or 91 or 92 or >=160 and <=165;
   if(!injected&&up&&k==13&&session!=null)session.enterHeld=false;
   if(!injected&&heldKey!=0&&k==heldKey){if(up)heldKey=0;return 1;}
   if(!up&&k==120&&session is {started:true,stopped:false} finishing&&finishing.cfg.FinishKey&&
      new DictationKey(120,true).Match(k,Down(17),Down(16),Down(18),Down(91)||Down(92),Down(165),injected)){
    heldKey=k;
    if(!finishing.Finishing&&finishing.Finish())Recheck(finishing,0);
    return 1;
   }
   if(k==119&&correctionHeld){if(up)correctionHeld=false;return 1;}
   if(!injected&&!up&&k==119&&Local.Current.CorrectionKey&&Down(17)&&Down(18)&&!Down(16)&&!Down(91)&&!Down(92)){
    correctionHeld=true;queuedStart=null;
    var window=GetForegroundWindow();var focus=TargetFocus();
    if(session is {} running)Cut(running,reason:RunEnd.Editing);
    SafeBeginInvoke(()=>TeachWord(window,focus));return 1;
   }
   if(k==86&&restoreHeld){if(up)restoreHeld=false;return 1;}
   if(k==8&&undoHeld){if(up)undoHeld=false;return 1;}
   // Our own correction events carry InjectionTag and skip this block. Keys injected
   // by other programs still reach here, but they cannot toggle dictation with Win+H.
   var enter=EnterAction.Stop;
   if(k==13&&!up&&session is {stopped:false,started:true} typing&&
      (typing.choosing is {Released:true}?typing.window==GetForegroundWindow():Same(typing))){
    enter=EnterFor(typing,injected,Down(18)||Down(91)||Down(92),Down(17),Down(16),
       !injected&&typing.choosing==null&&Composing(typing.focus));
   }
   bool continueEnter=enter!=EnterAction.Stop;
   bool stop=!up&&IsStopKey(k,k==8&&(session?.cfg.StopOnBackspace??Local.Current.StopOnBackspace),!continueEnter);
   if(stop){
    Interlocked.Increment(ref cancelledStarts);
    ClearFragment();
    if(queuedStart!=null){
     queuedStart=null;
     if(k==27){escapeHeld=true;return 1;}
    }
   }
   if(!up&&!modifier)physicalAction++;
   if(!up&&!injected&&k==86&&session==null&&Down(16)&&Down(17)&&Down(18)&&!Down(91)&&!Down(92)&&
      Local.Current.Rescue&&fragment.Peek(Environment.TickCount64)!=null){
     restoreHeld=true;int epoch=physicalAction,changes=Volatile.Read(ref focusChanges);nint window=GetForegroundWindow();
     SafeBeginInvoke(()=>RestoreFragment(window,epoch,changes));return 1;
   }
   if(!up&&k==8&&Down(17)&&Down(18)&&!Down(16)&&!Down(91)&&!Down(92)&&Local.Current.Undo) {
    var activeSession=session;
    var owned=activeSession==null?undo:Owned(activeSession);
    if(owned!=null&&SamePlace(owned)&&owned.Expires>Environment.TickCount64){
     undoHeld=true;int captured=physicalAction;
     SafeBeginInvoke(()=>UndoVoice(owned,activeSession,captured));return 1;
    }
   }
   if(!up&&!modifier&&undo!=null)DropUndo();
   if(!up&&!injected&&k==9&&!Down(17)&&!Down(18)&&!Down(91)&&!Down(92)&&
       session is {started:true,stopped:false,Finishing:false,target.Fallback:false} tabbing&&tabbing.cfg.FollowFields){
    BeginGesture(tabbing,null);
    return CallNextHookEx(0,code,w,l);
   }
   if(enter==EnterAction.Edit){
    ConfirmEdit(session);
    return CallNextHookEx(0,code,w,l);
   }
   if(continueEnter&&session.choosing is {Released:true} transition){
    // The host may already have processed a click/Tab. Never carry audio
    // buffered before this Enter into the newly confirmed field.
    session.HoldAudio();transition.Confirms++;session.Protect(150);
    return CallNextHookEx(0,code,w,l);
   }
   if(continueEnter&&session.choosing==null){
    // Keep the original click identity in Flutter. Only a fresh probe of the
    // same editor may resume writing after the app processes the real key.
    var activeTurn=session;
    var previous=activeTurn.historyText;
    ClearFragment();
    if(!ConfirmMessage(activeTurn))Cut(activeTurn,reason:RunEnd.Editing);
    else if(previous!=null&&Local.Current.KeepHistory)history.Add(previous);
    return CallNextHookEx(0,code,w,l);
   }
   // A verified Ctrl+Alt+Backspace undo was handled above. Pass normal
   // Backspace through once, after synchronously sealing this session.
   if(stop&&k!=27&&session is {} active){
    if(k==13)StopForSend(active);
    else Cut(active,reason:RunEnd.Editing);
   }
   if(k==27){
    if(escapeHeld){if(up)escapeHeld=false;return 1;}
    if(!up&&session is {} x){escapeHeld=true;Cut(x);return 1;}
   }
   if(!injected&&!up&&(k==72||k==shortcut.Key)){
    bool system=k==72&&!Other()&&(Down(91)^Down(92));
    if(system||shortcut.Match(k,Down(17),Down(16),Down(18),Down(91)||Down(92),Down(165),injected)) {
     if(session==null&&Local.Current.GameMode&&InGame())return CallNextHookEx(0,code,w,l);
     heldKey=k;
     if(system)win=Down(91)?91:92;
     nint pressed=GetForegroundWindow();
     if(edges.Accept(pressed,system?k:k+256,unchecked((uint)ReadInt32(l,12))))Toggle(pressed,unchecked((uint)ReadInt32(l,12)));
     return 1;
    }
   }
   if(!modifier&&session is {choosing:not null,stopped:false} selecting){
    if(!up){
     if(!injected&&!Mod()&&k is 8 or 32 or >=48 and <=90 or >=96 and <=111 or >=186 and <=222){
      selecting.Protect(150);selecting.lastTyped=Environment.TickCount64;
     }else Cut(selecting,reason:RunEnd.Editing);
    }
    return CallNextHookEx(0,code,w,l);
   }
   if(!up&&!modifier&&chatClick is {} click)
    chatClick=AfterChatKey(click,k,Down(17),Down(18)||Down(91)||Down(92),Down(16),injected,
        k==13?GetForegroundWindow():0,unchecked((uint)Environment.TickCount));
   if(up&&win==k&&win!=0){
    win=0;if(ReleaseWin(k))return 1;
   }
   if(!modifier&&session is {} current&&!current.stopped) {
    if(!up&&(current.Finishing||current.target?.ClawChat==true&&!current.target.MatchesClick(chatClick)||k==9||
       current.started&&(current.focusGap!=0||GetForegroundWindow()!=current.window||SwitchesWindow(k,Down(18),Down(91)||Down(92))))){
     Cut(current,reason:current.focusGap!=0||GetForegroundWindow()!=current.window||SwitchesWindow(k,Down(18),Down(91)||Down(92))||k==9?RunEnd.Focus:RunEnd.Editing);return CallNextHookEx(0,code,w,l);
    }
    // Manual edits, shortcuts and navigation seal the voice suffix. Never take over Ctrl+Z.
    bool navigate=k is 9 or 18 or >=33 and <=40 or 45 or 46 ||Down(17);
    if(!up&&navigate)current.movedAt=Environment.TickCount64;
    if(!up)current.BeforeKey(k,navigate);
    ManualEdit(current,k,up,navigate);
    current.Protect(navigate?170:150);
    if(!navigate)current.lastTyped=Environment.TickCount64;
    if(!up)current.ResetImeHint();
    if(up&&(k==13||!navigate&&(k==32||k is >=49 and <=57))&&current.WaitForIme(current.target))
        current.HintCommit(Environment.TickCount64);
    Recheck(current,navigate?60:80);
   }
  }
  return CallNextHookEx(0,code,w,l);
 }
 static bool SwitchesWindow(int key,bool alt,bool win)=>alt&&key is 9 or 27||win&&key is 9 or 68 or 77 or 76;
 static void PauseForFocus(Session x){
  x.requireSameEditor=true;
  Recheck(x,0); // also invalidates an asynchronous probe already in progress
 }
 static FocusDecision RecordingFocus(Session x,nint front,nint active,long now){
  // Reject a late provider reply even when the original HWND is already back.
  if(x.Finishing&&(front!=x.window||active!=x.focus))return FocusDecision.Stop;
  if(x.selectionMiss>0&&now-x.missingSince>=FocusAcquisition.RecordingGrace)return FocusDecision.Stop;
  var result=FocusAcquisition.Check(x.window,x.focus,front,active,now,ref x.focusGap,recording:true);
  if(result==FocusDecision.Wait&&!x.requireSameEditor)PauseForFocus(x);
  if(result==FocusDecision.Recheck){x.Protect();PauseForFocus(x);}
  return result;
 }
 bool GuardFocus(Session x){
  if(session!=x||x.stopped)return false;
  if(x.choosing is {} gesture){
   if(gesture.Expired(Environment.TickCount64)||GetForegroundWindow()!=x.window||x.mic.IsCancellationRequested)
    Cut(x,reason:RunEnd.Focus);
   return false;
  }
  nint front=GetForegroundWindow();
  nint active=front==x.window?ActiveEditor(x):0;
  switch(RecordingFocus(x,front,active,Environment.TickCount64)){
   case FocusDecision.Ready:case FocusDecision.Recheck:return true;
   case FocusDecision.Wait:return false;
   default:EndAfterFocusLoss(x);return false;
  }
 }
 void FinishTimeout(Session x){
  if(!Same(x)){EndAfterFocusLoss(x);return;}
  if(x.cfg.PublicApi()){x.apiIssue=17;x.providerFailed=true;}
  x.EndReason(RunEnd.TimedOut,x.apiIssue);
  if(!Interrupted(x))Tip(Language.English?"Final words timed out. Check the text.":"收尾超时，请核对最后几个字。");
  Cancel();
 }
 void CheckSession(){
  if(session is not {} x||x.stopped)return;
  if(!x.started){
   nint front=GetForegroundWindow();
   if(front!=0&&front!=x.window){x.EndReason(RunEnd.Focus,2);Cancel();return;}
   if(!x.loadingShown&&!x.cfg.BuiltInOffline()&&x.clock.ElapsedMilliseconds>=150&&x.cfg.Theme!=GlassTheme.Hidden){
    x.loadingShown=true;
    status??=new Indicator{Dropped=RememberCapsule};
    status.Start(x.window,x.cfg,x.meter);
    status.State(Phase.Connecting,Language.English?"Checking field":"正在确认输入框");
   }
   if(x.earlyHandle!=0&&FocusAcquisition.Check(x.window,x.earlyHandle,front,
       front==0?0:TargetFocus(),Environment.TickCount64,ref x.focusGap)==FocusDecision.Stop)EndAfterFocusLoss(x);
   return;
  }
  if(!GuardFocus(x))return;
  if(!x.startSound&&x.CanCue&&Same(x)){x.startSound=true;Cue.Play(true,x.cfg);}
  if(Interlocked.Exchange(ref x.notice,null) is {} note)Tip(note);
  if(x.mic.IsCancellationRequested){Cancel(true);return;}
  if(x.TimedOutFinishing&&x.clock.ElapsedMilliseconds>=x.finishStarted+x.finishBudget+200){
   // A transport that ignores cancellation cannot keep the capsule on screen.
   FinishTimeout(x);
   return;
  }
  CheckCorrection(x);
  if(!x.checking&&Environment.TickCount64>=Math.Max(x.nextCheck,x.edit.RequireFreshAfter))Verify(x);
  bool editing=Editing(x);
  Phase phase=x.muted||x.changingMic?Phase.Error:!x.startSound?Phase.Connecting:editing?Phase.Editing:
      x.switchedAt>0&&x.clock.ElapsedMilliseconds-x.switchedAt<260?Phase.Error:
      x.offline?Phase.Offline:x.cfg.PublicApi()?Phase.Listening:Volatile.Read(ref x.ready)==0?Phase.Connecting:x.WaitingForText?Phase.Waiting:Phase.Listening;
  if(!editing&&x.AtPause&&x.revision.PendingTail(x.pending,x.shown,Environment.TickCount64)
      &&phase is Phase.Listening or Phase.Offline)phase=Phase.Finishing;
  if(x.Finishing)phase=Phase.Finishing;
  string caption=x.Finishing?(Language.English?"Finishing":"已停麦，正在收尾"):
     x.muted?(Language.English?"Mic muted":"麦克风已静音"):
     x.changingMic?(Language.English?"Reopening mic":"恢复麦克风"):
     x.switchedAt>0&&x.clock.ElapsedMilliseconds-x.switchedAt<1400?SwitchCaption(x.handoff):
     x.apiStage==ApiStage.Uploading?(Language.English?"Uploading":"正在上传"):
     x.apiStage==ApiStage.Waiting?(Language.English?"Waiting for API":"等待转写结果"):
     x.WaitingForText?(Language.English?"Waiting for text":"等待识别结果"):
     !x.startSound&&!x.cfg.BuiltInOffline()&&x.clock.ElapsedMilliseconds>=300?(Language.English?"Opening mic":"正在打开麦克风"):"";
  status?.State(phase,caption);
  if(displayed!=phase){
   displayed=phase;
   tray.Text=title+" · "+Language.T(phase switch{Phase.Editing=>"等待编辑",Phase.Offline=>x.cfg.UseServer()?"本机服务":"本地离线",Phase.Waiting=>Language.English?"Waiting for speech results":"等待识别结果",Phase.Connecting=>"连接中",
       Phase.Finishing=>"正在写入尾字",
       Phase.Error=>x.muted?"麦克风已静音":x.changingMic?"正在恢复麦克风":"正在切换本地识别",_=>x.cfg.PublicApi()?"公网 API":x.cfg.Provider.Label()+"云端"});
  }
  if(!editing)Flush(x);
  else if(x.written==0&&x.pending!=null)x.blocked=true;
 }
 // Chromium may retain a committed UIA composition range. Only trust that hint
 // after manual key input. An actual IMM composition or selection has no timeout.
 bool Editing(Session x)=>x.target?.Selected==true||x.WaitForIme(x.target)||Environment.TickCount64<x.edit.ResumeAt||
    (Down(1)&&status?.Dragging!=true)||Down(2)||Down(4)||Mod()||Composing(x.focus);
 static bool RetryMissingEditor(Session x,EditorTarget observed,ChatClick click,long now){
  if(observed!=null||x.target==null||!x.target.MatchesClick(click))return false;
  if(x.selectionMiss==0)x.missingSince=now;
  long left=FocusAcquisition.RecordingGrace-(now-x.missingSince);
  if(left<=0)return false;
  x.requireSameEditor=true;
  Recheck(x,(int)Math.Min(left,Math.Min(150,32*++x.selectionMiss)));
  return true;
 }
 static bool MatchingProbe(Session x,EditorTarget current,ChatClick click)=>
    current!=null&&x.target.SameAs(current)&&current.MatchesClick(click);
 static void ProbeSucceeded(Session x,EditorTarget target){
  x.replacement=null;x.selectionMiss=0;x.missingSince=0;x.requireSameEditor=false;
  x.target=target;x.verify=false;
 }
 async void Verify(Session x){
  if(x.checking||x.stopped||session!=x)return;
  x.checking=true;
  int version=x.checkVersion;
  try{
   if(x.target?.Fallback==true){
    var fbCurrent=await FocusAcquisition.GatedRead(()=>ReadCompatible(x),420);
    if(session!=x||x.stopped)return;
    if(!GuardFocus(x))return;
    if(version!=x.checkVersion)return;
    if(RetryMissingEditor(x,fbCurrent,chatClick,Environment.TickCount64))return;
    if(!MatchingProbe(x,fbCurrent,chatClick)){EndAfterFocusLoss(x);return;}
    ProbeSucceeded(x,fbCurrent);
    x.lastChecked=Environment.TickCount64;
    x.nextCheck=x.lastChecked+220;
    bool fbComposing=Composing(x.focus);
    status?.Follow(x.window,fbCurrent.Bounds,Caret(x,fbComposing),fbComposing);
    Flush(x,true);
    return;
   }
   bool composing=Composing(x.focus)||x.WaitForIme(x.target);
   bool needCaret=x.cfg.Place==Placement.Caret||composing||Environment.TickCount64-x.lastTyped<1250;
   var current=await FocusAcquisition.GatedRead(()=>EditorTarget.Read(needCaret,x.focus,x.selectionMiss==0?0:x.selectionMiss+1,x.target),680);
   if(session!=x||x.stopped)return;
   if(!GuardFocus(x))return;
   if(version!=x.checkVersion)return;
   if(RetryMissingEditor(x,current,chatClick,Environment.TickCount64))return;
   if(x.requireSameEditor&&!MatchingProbe(x,current,chatClick)){EndAfterFocusLoss(x);return;}
   if(!x.target.SameAs(current)){
    if(!x.target.SameSlot(current)||Environment.TickCount64-x.movedAt<650){EndAfterFocusLoss(x);return;}
    // A renderer may replace its DOM node in place. Confirm twice, and
    // never backspace into the newly created editor.
    if(x.replacement==null){x.replacement=current;Recheck(x,40);return;}
    if(!x.replacement.SameAs(current)){EndAfterFocusLoss(x);return;}
    x.Protect();x.deleted.Clear();ForgetCorrection(x);
   }
   if(current.Offset>=0&&x.expectedOffset>=0&&current.Offset!=x.expectedOffset)x.Protect();
   x.expectedOffset=current.Offset;
   bool previousIme=x.WaitForIme(x.target);
   bool retired=previousIme&&x.RetireIme(current,Composing(x.focus),Environment.TickCount64);
   bool committed=retired||previousIme&&!x.WaitForIme(current);
   if(!current.Composing)x.ResetImeHint();
   if(committed||current.Selected||x.WaitForIme(current))x.Protect(70);
   ProbeSucceeded(x,current);
   x.lastChecked=Environment.TickCount64;
   x.nextCheck=x.lastChecked+(current.Selected||x.WaitForIme(current)?74:x.written==0&&x.clock.ElapsedMilliseconds<3800?115:210);
   if(committed)Recheck(x,55);
   composing=Composing(x.focus)||x.WaitForIme(current);
   status?.Follow(x.window,current.Bounds,Caret(x,composing),composing);
   Flush(x,true);
  }catch{
   if(session==x&&!x.stopped&&version==x.checkVersion){
    if(GuardFocus(x)&&version==x.checkVersion&&!RetryMissingEditor(x,null,chatClick,Environment.TickCount64))EndAfterFocusLoss(x);
   }
  }
  finally{x.checking=false;}
 }
 void Cancel(bool settle=false) {
  if(session is not {} x)return;
  if(x.target?.ClawChat==true&&chatClick?.View==x.focus&&GetForegroundWindow()!=x.window)chatClick=null;
  session=null;tick.Stop();recordingFlag.Reset();
  x.Stop(settle,fromUi:true);
  if(mousehook!=0){UnhookWindowsHookEx(mousehook);mousehook=0;}
  status?.Dismiss();
  if(!exiting&&!sessionLocked&&!sleeping&&Local.Current.KeepHistory&&x.historyText!=null){
   historyView?.Close();
   history.Add(x.historyText);
  }
  Remember(x);displayed=null;
  if(x.startSound&&!exiting)Cue.Play(false,x.cfg);
  tray.Text=title+" · Win + H";
 }
 async void ConfirmTail(Session x,string tail) {
  x.matching=true;
  int version=x.checkVersion;
  var target=x.target;
  string before=x.shown;
  string actual=null;
  try{
   actual=await FocusAcquisition.GatedRead(()=>target.Tail(x.focus,tail.Length),220);
  }catch{}finally{x.matching=false;}
  if(!x.CanWrite(session)||x.checkVersion!=version||x.shown!=before||!target.SameAs(x.target)||!Same(x))return;
  if(actual!=tail){x.Protect();Recheck(x,0);return;}
  // Tail just revalidated the focused editor and the collapsed selection.
  x.lastChecked=Environment.TickCount64;
  Flush(x,true,tail);
 }
 void Flush(Session x,bool confirmed=false,string checkedTail=null) {
  if(x.matching)return;
  if(x.checking&&!confirmed)return;
  if(undoing||!x.CanWrite(session)||x.verify||x.pending==null||x.pending==x.shown)return;
  if(!GuardFocus(x)||x.verify)return;
  if(Editing(x)){if(x.written==0)x.blocked=true;return;}
  // The HWND can stay unchanged while the focused editor changes. Only
  // Verify or a fresh, matching Tail read may authorize this edit.
  if(!confirmed||Environment.TickCount64-x.lastChecked>145) {
   x.nextCheck=Environment.TickCount64;
   if(!x.checking)Verify(x);
   return;
  }
  long now=Environment.TickCount64;
  if(x.PlanOutput(session,now) is not {} change)return;
  var (proposal,erase,add)=change;
  if(erase>80){x.Protect();return;}
  if(erase>0){
   var tail=x.OwnSuffix(erase);
   // A host may count a multi-code-unit grapheme as several backspaces.
   if(tail.Length!=erase){x.Protect();return;}
   if(x.target?.Fallback==true){
    // No verifiable suffix. Keep the actual text and only append new speech.
    x.Protect();return;
   }else if(checkedTail==null||!checkedTail.EndsWith(tail,StringComparison.Ordinal)){
    ConfirmTail(x,tail);return;
   }
  }
  if(add.Length>3000){x.shown=proposal;x.Protect();Tip("积压的文字过长，已跳过这一段。");return;}
  var events=new Input[(erase+add.Length)*2];
  int p=0;
  for(int i=0;i<erase;i++){events[p++]=K(8);events[p++]=K(8,2);}
  foreach(var c in add){events[p++]=K(0,4,c);events[p++]=K(0,6,c);}
  if(x.verify||!Same(x)||Mod()||!x.CanWrite(session)||Volatile.Read(ref pendingToggles)!=0)return;
  uint sent=SendInput((uint)events.Length,events,40);
  if(sent!=events.Length){
   x.partialWrite=sent>0;x.EndReason(RunEnd.Rejected,3);Bridge.Issue=3;bridge.Publish();
   // A partial batch could already have changed the editor. Replaying
   // even a suffix would risk duplicating text or splitting a grapheme.
   bool saved=CanRescueWrite(sent,erase,add)&&Interrupted(x);
   Cancel();
   if(!saved)Tip(sent==0?"写入失败。请确认目标窗口和 VoxH 的权限级别一致，并重新选中输入框。":
       Language.English?"Only some input events were accepted. Check the draft before continuing.":"部分写入未完成，请检查草稿后继续听写。");
   return;
  }
  if(x.target?.ClawChat==true&&add.Length>0)
   chatClick=x.target.AfterChatWrite(chatClick,unchecked((uint)Environment.TickCount));
  bool first=x.written==0;
  x.Wrote(proposal,erase,add,now);
  if(first&&add.Length>0)nextLocal.AfterWrite(x);
 }
 void RememberCapsule(CapsulePosition pin){
  if(session is {} x)x.cfg=pin.Apply(x.cfg);
  try{Local.PinCapsule(pin);}
  catch{Tip("胶囊已移动，但未能保存位置。请检查本地写入权限。");}
 }
 async void StartListening(nint pressed,long pressedDelay=0) {
  if(exiting||sleeping||sessionLocked||session!=null||teaching)return;
  DropUndo();draftOfferUntil=0;

  nint front=GetForegroundWindow();
  var x=new Session{window=pressed!=0?pressed:front,pressedDelay=pressedDelay};
  void Refuse(RunEnd cause,int code=0){x.EndReason(cause,code);RecordRun(x);x.Dispose();}
  if(pressed!=0&&front!=0&&front!=pressed){Refuse(RunEnd.Focus,2);return;}
  if(OwnPanel(x.window)){
   Tip("请在设置窗口以外的输入框中开始听写。");Refuse(RunEnd.NoField);return;
  }
  if(x.window==0){OfferPad("请先点击输入框，再按 Win + H。");Refuse(RunEnd.NoField);return;}
  string app=AppName(x.window);
  if(app.Length==0){Bridge.Issue=2;bridge.Publish();Tip(Language.English?"Cannot verify the app.":"无法确认目标应用，请检查权限。");Refuse(RunEnd.NoField,2);return;}
  if(Profiles.Blocked(Local.Current,app)){Bridge.Issue=1;bridge.Publish();Tip("已在此应用中停用听写。");Refuse(RunEnd.Protected,1);return;}
  x.routing=Profiles.RouteFor(EffectiveRoute(Local.Current,temporaryLocal),app);
  x.cfg=Profiles.Primary(x.routing);
  if(x.cfg.Mode==RecognitionMode.Offline&&!x.cfg.UseServer()&&!Local.Available()){
   Refuse(RunEnd.Configuration,12);Tip("当前为仅本地模式，请使用完整版，或在设置中手动选择云端。");Settings();return;
  }
  if(!x.cfg.UseServer()&&!Profiles.Has(x.cfg)&&(x.cfg.Mode==RecognitionMode.Cloud||!Local.Available())){Bridge.Issue=8;bridge.Publish();Refuse(RunEnd.Configuration,8);Settings();return;}
  session=x;mousehook=SetWindowsHookExW(14,mouse,GetModuleHandleW(0),0);
  if(mousehook==0){Cancel();Refuse(RunEnd.NoField,2);Tip("无法检查鼠标焦点，已停止听写。");return;}
  tick.Start();
  try {
   x.PrepareLocal(nextLocal);
   bool hardBlocked=false;
   bool StillHere(){
    nint current=GetForegroundWindow();
    return !hardBlocked&&session==x&&!x.stopped&&!sessionLocked&&!sleeping&&(current==0||current==x.window);
   }
   var profile=x.cfg.Devices is {Length:>0}
      ?Task.Run(()=>MicPreset.Find(x.routing,x.routing.CaptureId.Length>0?x.routing.CaptureId:CaptureDevice.DefaultId()))
      :null;
   var match=await LocateField(x.window,app,x.cfg.Place==Placement.Caret,StillHere,()=>hardBlocked=true,x.cancel.Token,
       (h,id)=>{
        SafeBeginInvoke(()=>{
         if(session!=x||x.started||x.stopped||x.target!=null||sessionLocked||sleeping||exiting||
            GetForegroundWindow()!=x.window||TargetFocus()!=h)return;
         x.BeginInput(h,id);
        });
       });
   if(session!=x||x.stopped||(match.Aborted&&!hardBlocked))return;
   x.focus=match.Handle;x.target=match.Editor;
   if(x.target==null){Bridge.Issue=hardBlocked?13:2;x.EndReason(hardBlocked?RunEnd.Protected:RunEnd.NoField,Bridge.Issue);bridge.Publish();Cancel();OfferPad(hardBlocked?"无法确认这是可编辑的非密码框，已停止听写。可使用托盘里的「听写草稿」。":MissingField(app));return;}
   if(!x.AcceptsTarget(x.focus,x.target)||!await ConfirmStart(x)){if(session==x&&!x.stopped)EndAfterFocusLoss(x);return;}
   x.lastChecked=Environment.TickCount64;x.nextCheck=x.lastChecked+115;
   if(profile!=null){
    try{if(await profile.WaitAsync(TimeSpan.FromMilliseconds(120)) is {} device){
      x.cfg=device.Apply(x.cfg);
      if(x.earlyHandle==0)x.activeDistance=x.cfg.MicMode;
    }}
    catch(TimeoutException){}
    if(!StillHere()||!await ConfirmStart(x)){if(session==x&&!x.stopped)EndAfterFocusLoss(x);return;}
   }
   x.inputApp=app;x.fieldDefaults=Profiles.InputHabits(x.cfg,app);
   ApplyFieldPolicy(x,x.target,x.focus);
   x.Command=(action,previous)=>{
    if(exiting||x.stopped||IsDisposed)return;
    int message=x.outputMessage;
    SafeBeginInvoke(()=>{if(x.choosing==null&&x.IsCurrentMessage(message))ApplyVoiceAction(x,action,previous);});
   };
   x.focusMs=x.clock.ElapsedMilliseconds;x.expectedOffset=x.target.Offset;
   ClearFragment();updating?.Cancel();x.started=true;recordingFlag.Set();Connection.BeginCapture();
   x.CaptureReady=()=>{
    SafeBeginInvoke(()=>{
     if(session!=x||!x.CanCue||x.startSound||!Same(x))return;
     x.startSound=true;Cue.Play(true,x.cfg);
    });
   };
   if(x.CanCue)x.CaptureReady(); // The device may have opened before the final focus check.
   var run=x.RunTransport((text,id,done)=>{
    if(exiting||IsDisposed)return;
    int message=x.outputMessage;
    SafeBeginInvoke(()=>{if(x.choosing==null&&x.IsCurrentMessage(message)&&x.Receive(session,text,id,done))Flush(x);});
   });
   tray.Text=title+Language.T(" · 录音中 · Esc 停止");
   if(x.cfg.Theme!=GlassTheme.Hidden){
    status??=new Indicator{Dropped=RememberCapsule};
    status.Start(x.window,x.cfg,x.meter,x.target.Bounds,Caret(x),allowLens:true);
   }
   await run;
   if(x.Finishing&&x.CanWrite(session)){
    // Give already dispatched final results a bounded UI pass with a fresh
    // focus check. Esc, typing, click or a different field wins immediately.
    Recheck(x,0);
    await Task.Yield();
    long until=Environment.TickCount64+650;
    while(x.CanWrite(session)&&x.pending!=null&&x.shown!=x.pending&&Environment.TickCount64<until){
     if(!Same(x)){EndAfterFocusLoss(x);return;}
     Flush(x);
     await Task.Delay(24);
    }
    if(x.CanWrite(session)&&!Same(x)){EndAfterFocusLoss(x);return;}
    if(x.CanWrite(session)&&x.pending!=null&&x.pending!=x.shown){
     x.EndReason(RunEnd.Pending);
     if(!Interrupted(x))x.Notice(Language.English?"Could not safely insert the last words. Check the text.":"未能安全写入尾字，请核对句尾。");
    }
   }
   // Device shutdown (silence or duration limit) is also a hard boundary.
   // Never wait for an IME, a selection or a delayed final transcript here.
   if(session==x&&!x.stopped&&Interlocked.Exchange(ref x.notice,null) is {} note)Tip(note);
   if(x.Finishing&&x.CanWrite(session)&&Same(x))x.CloseOutput(allowUndo:true);
  }catch(Exception ex)when(x.TimedOutFinishing&&ex is OperationCanceledException or LocalFailure or IOException){}
  catch(Exception ex){
   if(session==x&&!x.stopped){
    if(ex is LocalFailure||x.attemptedCloud&&!x.offline&&ex is not MicFailure)x.providerFailed=true;
    Bridge.Issue=x.FailureCode(ex);x.EndReason(ex is MicFailure?RunEnd.Device:RunEnd.Transport,Bridge.Issue);
    bridge.Publish();
    Interrupted(x);
    status?.State(Phase.Error);
    if(fragment.Peek(Environment.TickCount64)==null)Tip(ex switch {
    MicFailure or ProviderFailure or LocalFailure or FormatException=>ex.Message,
    SpeechResponseFailure=>Bridge.LastIssue+" · "+Bridge.Diagnosis(9,Language.English).advice,
    TimeoutException when x.stalledSend=>Bridge.LastIssue+" · "+Bridge.Diagnosis(10,Language.English).advice,
    TimeoutException when x.noTextTimeout=>Language.English?"Speech detected but no transcript. Check the service.":"检测到讲话但服务未返回文字，请检查识别服务。",
    OperationCanceledException or TimeoutException=>"连接等待超时，已停止录音。",
    System.Security.Cryptography.CryptographicException=>"无法读取本机密钥，请在设置中重新填写。",
    _=>"连接中断，已保留写入的内容。请检查网络后重试。"
   });}
  }finally{
   if(session==x&&x.TimedOutFinishing)FinishTimeout(x);
   if(x.finishStarted>0)x.settledAt=x.clock.ElapsedMilliseconds;
   if(session==x)Cancel();
   await x.EndInput();
   RecordRun(x);
   if(x.started&&!exiting){
    if(x.offline&&x.providerFailed&&x.cloudIssue>0&&x.localReady>0)Bridge.Issue=x.cloudIssue;
    else if(x.apiIssue!=0)Bridge.Issue=x.apiIssue;
    else if(x.rejected.Count>0&&!x.providerFailed&&x.ready>0)Bridge.Issue=6;
    foreach(var rejected in x.rejected)Metrics.Reject(rejected);
    if(x.written>0&&x.target!=null)RememberEditor(app,x.target.Fallback);
    Metrics.Record(x.Report(),x.cfg);
    Connection.EndCapture();
   }
   x.Dispose();
  }
 }
}
