using System.Runtime.InteropServices;
using static UiaIds;

partial class Live {
 // Flutter's IME marker can stay at the start of the line after text is
 // appended. Use it to identify the region, never as a text offset.
 internal sealed record ChatWrite(int Window,int Pid,Rectangle View,int Dpi,uint Time);
 internal sealed record ChatClick(nint View,Point Point,uint Time,bool TextCursor=false,ChatWrite LastWrite=null,bool Submitted=false){
  public bool Recent(uint now)=>unchecked(now-Time)<=30000;
  public bool Continuing(nint window,int pid,Rectangle view,uint dpi,uint now)=>LastWrite is {} last&&
      last.Window==(int)window&&last.Pid==pid&&last.View==view&&last.Dpi==dpi&&unchecked(now-last.Time)<=60000;
  // When Enter ends a session after a real write, carry only the verified
  // location into the next probe, never the text or the old session identity.
  public ChatClick AfterSend(nint window,uint now){
   if(LastWrite is not {} last||window==0||last.Window!=(int)window||
      unchecked(now-last.Time)>60000)return null;
   if(Submitted)return this;
   return this with{Time=now,TextCursor=false,Submitted=true};
  }
 }
 static volatile ChatClick chatClick;
 // Invalidate an in-flight restore even when a click or a round trip to
 // another window ends back on the same child handle.
 static int focusChanges;
 static bool ClawHost(string app)=>app.Equals("ClawChat",StringComparison.OrdinalIgnoreCase);
 // Keep a confirmed field across ordinary typing. Shortcuts, focus traversal
 // and selection gestures can move to another control without changing HWND.
 static bool LeavesChat(int key,bool command,bool shift)=>command||key is 9 or 13 or 27 or >=112 and <=135||
    shift&&key is >=33 and <=40;
 static ChatClick AfterChatKey(ChatClick click,int key,bool ctrl,bool altOrWin,bool shift,bool injected,nint front,uint now){
  if(key==13&&!injected&&!altOrWin&&!shift)return click.AfterSend(front,now);
  return LeavesChat(key,ctrl||altOrWin,shift)?null:click;
 }
 static bool OnSendArrow(ChatClick click,Point point,nint window,uint now){
  if(click?.LastWrite is not {} last||last.Dpi<=0||last.Window!=(int)window||
     unchecked(now-last.Time)>60000||click.Submitted)return false;
  double scale=last.Dpi/96d;
  return Math.Abs(last.View.Right-point.X-38*scale)<=10*scale&&
         Math.Abs(last.View.Bottom-point.Y-30*scale)<=10*scale;
 }
 internal sealed class ChatPress {
  nint view;
  Point origin;
  bool beam;
  ChatClick prior;
  public void Begin(nint h,Point pt,bool text,ChatClick previous=null){
   view=h;origin=pt;beam=text;
   prior=previous?.View==h?previous:null;
  }
  public void Clear(){view=0;prior=null;}
  public ChatClick End(nint h,Point pt,bool text,uint time,uint dpi){
   var down=view;var previous=prior;Clear();
   if(h==0||down!=h||dpi==0)return null;
   int tolerance=(int)Math.Ceiling(7*dpi/96d);
   if(Math.Abs(pt.X-origin.X)>tolerance||Math.Abs(pt.Y-origin.Y)>tolerance)return null;
   if(previous?.LastWrite is {} last&&last.Dpi==dpi){
    // Only the send arrow, never the adjacent menu/emoji buttons.
    if(OnSendArrow(previous,origin,last.Window,time)&&OnSendArrow(previous,pt,last.Window,time))
     return previous.AfterSend(last.Window,time);
   }
   return new(h,pt,time,beam||text,previous?.LastWrite);
  }
 }
 static bool ForgetChatWindow(nint owner,nint reported,nint actual,Session active)=>
    owner!=0&&reported!=owner&&actual!=owner&&
    !(active is {started:true,stopped:false,target.ClawChat:true}&&active.window==owner);
 sealed class ChatClicks:IDisposable {
  readonly Live engine;
  delegate void WinEvent(nint hook,uint kind,nint h,int obj,int child,uint thread,uint time);
  [DllImport("user32")]static extern nint SetWinEventHook(uint first,uint last,nint mod,WinEvent cb,uint pid,uint thread,uint flags);
  [DllImport("user32")]static extern bool UnhookWinEvent(nint h);
  const uint Foreground=3,CaptureStart=8,CaptureEnd=9;
  readonly WinEvent callback;
  readonly nint capture,foreground;
  readonly ChatPress press=new();
  nint owner;
  public ChatClicks(Live live=null){
   engine=live;
   callback=Changed;
   foreground=SetWinEventHook(Foreground,Foreground,0,callback,0,0,0);
   if(foreground!=0)capture=SetWinEventHook(CaptureStart,CaptureEnd,0,callback,0,0,0);
  }
  void Changed(nint hook,uint kind,nint h,int obj,int child,uint thread,uint time){
   if(kind==Foreground||kind==CaptureStart)Interlocked.Increment(ref focusChanges);
   if(kind==Foreground){
    // WinEvents are queued. A notification about a background window
    // may arrive after the original window is already active again.
    var active=engine?.session;
    var front=GetForegroundWindow();
    if(active is {started:true,stopped:false}&&(h!=active.window||front!=active.window)){
     if(active.choosing!=null)engine.Cut(active,reason:RunEnd.Focus);
     else PauseForFocus(active);
    }
    if(ForgetChatWindow(owner,h,front,active)){chatClick=null;press.Clear();owner=0;}
    return;
   }
   if(h==0||!EditorTarget.FlutterView(h))return;
   var root=EditorTarget.ChatRoot(h);
   if(root==0||root!=GetForegroundWindow())return;
   if(engine?.session is {started:true,stopped:false} recording&&recording.window!=root)return;
   if(kind==CaptureStart){
    var previous=chatClick;chatClick=null;press.Clear();
    owner=root;
    if(EditorTarget.ChatPointer(h,out var start,out bool text))press.Begin(h,start,text,previous);
    return;
   }
   if(owner!=root||!EditorTarget.ChatPointer(h,out var pt,out bool beam)){press.Clear();return;}
   var click=press.End(h,pt,beam,time,EditorTarget.ChatDpi(h));
   if(click==null||owner!=GetForegroundWindow())return;
   var app=AppName(owner);
   // The Flutter focus and cursor can arrive after mouse-up. Validate both
   // in the normal acquisition loop, not once inside this event callback.
   if(ClawHost(app)&&Profiles.Compatible(Local.Current,app))
    chatClick=EditorTarget.InChatRow(h,click.Point)?click:click with{LastWrite=null};
  }
  public void Dispose(){
   if(capture!=0)UnhookWinEvent(capture);
   if(foreground!=0)UnhookWinEvent(foreground);
   chatClick=null;
  }
 }
 static EditorTarget ChatField(nint window,nint focus,bool starting){
  var click=chatClick;
  if(click==null||click.View!=focus)return null;
  Gui g=new(){size=Marshal.SizeOf<Gui>()};
  if(!GetGUIThreadInfo(0,ref g)||g.active!=window||g.focus!=focus||(g.flags&30)!=0||g.capture!=0)return null;
  if(g.caret!=0&&g.caret!=focus)return null;
  var caret=g.caret==0?Point.Empty:g.rect.Location;
  GetWindowThreadProcessId(window,out uint pid);
  GetWindowThreadProcessId(focus,out uint child);
  if(pid==0||child!=pid)return null;
  var target=EditorTarget.ReadChat(window,focus,(int)pid,caret,click,starting);
  return chatClick==click?target:null;
 }
}

sealed partial record EditorTarget {
 [StructLayout(LayoutKind.Sequential)]struct CursorInfo{public int size,flags;public nint cursor;public Point point;}
 [DllImport("user32")]static extern bool GetCursorInfo(ref CursorInfo info);
 [DllImport("user32")]static extern nint LoadCursorW(nint module,nint id);
 [DllImport("user32")]static extern uint GetDpiForWindow(nint h);
 internal static bool FlutterView(nint h)=>WindowClass(h)=="FLUTTERVIEW";
 internal static nint ChatRoot(nint h)=>GetAncestor(h,2);
 internal static uint ChatDpi(nint h)=>GetDpiForWindow(h);
 internal static bool ChatPointer(nint h,out Point point,out bool text){
  CursorInfo info=new(){size=Marshal.SizeOf<CursorInfo>()};
  text=GetCursorInfo(ref info)&&info.flags==1&&info.cursor!=0&&info.cursor==LoadCursorW(0,32513);
  return GetCursorPos(out point)&&WindowFromPoint(point)==h;
 }
 internal bool ClawChat=>Fallback&&Id is [-26,..];
 internal bool MatchesClick(Live.ChatClick click)=>!ClawChat||click!=null&&Id[3]==(int)click.View&&Id[4]==(int)click.Time;
 internal Live.ChatClick AfterChatWrite(Live.ChatClick click,uint now){
  if(!ClawChat||!MatchesClick(click))return click;
  return click with{Submitted=false,LastWrite=new(Id[2],Id[1],new(Id[5],Id[6],Id[7],Id[8]),Id[9],now)};
 }
 internal static EditorTarget ReadChat(nint window,nint focus,int pid,Point caret,Live.ChatClick click,bool starting){
  if(!FlutterView(focus)||WindowClass(window)!="FLUTTER_RUNNER_WIN32_WINDOW"||
     GetAncestor(focus,2)!=window||NativeBlocked(window,focus)||!GetWindowRect(focus,out var rect))return null;
  var view=Rect(rect);
  var el=SharedEditor(Client.GetFocusedElementBuildCache(Cache),focus);
  if(el==null||el.CurrentProcessId!=pid)return null;
  var native=el.CurrentNativeWindowHandle;
  if(native!=0&&native!=focus)return null;
  var editor=FromCached(el);
  if(editor==null)return null;
  return ChatIdentity(window,pid,view,GetDpiForWindow(focus),caret,click,starting,unchecked((uint)Environment.TickCount),editor);
 }
 // A click identifies the message area, not an editable control. Rebind a
 // verified UIA editor on each check, retaining its runtime ID across multiline
 // expansion. A replacement at the same location must stop the old session.
 internal static EditorTarget BindChatEditor(EditorTarget region,Rectangle view,Live.ChatClick click,EditorTarget editor){
  if(region is not {ClawChat:true}||!region.MatchesClick(click)||
     editor is not {Selected:false,Composing:false,Search:false,Fallback:false,Id.Length:>0}||
     editor.Bounds==view||!view.Contains(editor.Bounds)||!editor.Bounds.Contains(click.Point)||
     !region.Bounds.IntersectsWith(editor.Bounds))return null;
  return region with{Id=[..region.Id,..editor.Id],Bounds=editor.Bounds};
 }
 // Relative to FLUTTERVIEW in device-independent pixels. Keep the search
 // field, conversation list and right-hand action buttons out of the box.
 internal static bool InChatRow(nint h,Point pt)=>GetWindowRect(h,out var r)&&InChatRow(Rect(r),GetDpiForWindow(h),pt);
 internal static bool InChatRow(Rectangle view,uint dpi,Point pt){
  if(dpi==0||!view.Contains(pt))return false;
  int Px(int n)=>(int)Math.Round(n*dpi/96d);
  int bottom=view.Bottom-pt.Y;
  return view.Height>=Px(300)&&pt.X>=view.Left+Px(398)&&pt.X<view.Right-Px(142)&&bottom>=Px(8)&&bottom<=Px(52);
 }
 internal static EditorTarget ChatIdentity(nint window,int pid,Rectangle view,uint dpi,Point caret,Live.ChatClick click,bool starting,uint now,
    EditorTarget editor=null){
  if(window==0||pid<=0||click==null||click.View==0||!InChatRow(view,dpi,click.Point))return null;
  int Px(int n)=>(int)Math.Round(n*dpi/96d);
  var box=Rectangle.FromLTRB(view.Left+Px(398),view.Bottom-Px(145),view.Right-Px(142),view.Bottom-Px(4));
  var position=new Point(view.Left+caret.X,view.Top+caret.Y);
  int fromBottom=view.Bottom-click.Point.Y;
  // After a write, Flutter can hide the IME marker. A short-lived receipt
  // contains only window geometry. It never overrides a conflicting caret.
  bool continuing=click.Continuing(window,pid,view,dpi,now);
  if(click.Submitted&&!continuing)return null;
  if(caret.IsEmpty){
   // Flutter sometimes supplies neither an IME marker nor an I-beam. The same
   // recent click must then be inside the verified focused control itself.
   if(fromBottom<Px(12)||fromBottom>Px(48)||!continuing&&((!click.TextCursor&&editor==null)||starting&&!click.Recent(now)))return null;
  }else if(!box.Contains(position)||starting&&!continuing&&view.Bottom-position.Y>Px(80))return null;
  var region=new EditorTarget([-26,pid,(int)window,(int)click.View,(int)click.Time,view.X,view.Y,view.Width,view.Height,(int)dpi],
     box,Fallback:true);
  return editor==null?region:BindChatEditor(region,view,click,editor);
 }
}
