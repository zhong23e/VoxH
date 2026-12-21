using System.Runtime.InteropServices;
using static UiaIds;

partial class Live {
 // Flutter keeps a 1px IME caret even when Tab moves to a button. Pair the
 // caret with an actual click in the same view. Never cache a UIA element.
 internal sealed record ChatClick(nint View,Point Point,uint Time,bool TextCursor=false){
  public bool Recent(uint now)=>unchecked(now-Time)<=5000;
 }
 static volatile ChatClick chatClick;
 static bool ClawHost(string app)=>app.Equals("ClawChat",StringComparison.OrdinalIgnoreCase);
 // Keep a confirmed field across ordinary typing. Shortcuts, focus traversal
 // and selection gestures can move to another control without changing HWND.
 static bool LeavesChat(int key,bool command,bool shift)=>command||key is 9 or 13 or 27 or >=112 and <=135||
    shift&&key is >=33 and <=40;
 internal sealed class ChatPress {
  nint view;
  Point origin;
  bool beam;
  public void Begin(nint h,Point pt,bool text){view=h;origin=pt;beam=text;}
  public void Clear()=>view=0;
  public ChatClick End(nint h,Point pt,bool text,uint time,uint dpi){
   var down=view;Clear();
   if(h==0||down!=h||dpi==0)return null;
   int tolerance=(int)Math.Ceiling(7*dpi/96d);
   if(Math.Abs(pt.X-origin.X)>tolerance||Math.Abs(pt.Y-origin.Y)>tolerance)return null;
   return new(h,pt,time,beam||text);
  }
 }
 sealed class ChatClicks:IDisposable {
  delegate void WinEvent(nint hook,uint kind,nint h,int obj,int child,uint thread,uint time);
  [DllImport("user32")]static extern nint SetWinEventHook(uint first,uint last,nint mod,WinEvent cb,uint pid,uint thread,uint flags);
  [DllImport("user32")]static extern bool UnhookWinEvent(nint h);
  const uint Foreground=3,CaptureStart=8,CaptureEnd=9;
  readonly WinEvent callback;
  readonly nint capture,foreground;
  readonly ChatPress press=new();
  nint owner;
  public ChatClicks(){
   callback=Changed;
   foreground=SetWinEventHook(Foreground,Foreground,0,callback,0,0,0);
   if(foreground!=0)capture=SetWinEventHook(CaptureStart,CaptureEnd,0,callback,0,0,0);
  }
  void Changed(nint hook,uint kind,nint h,int obj,int child,uint thread,uint time){
   if(kind==Foreground){
    if(h!=owner){chatClick=null;press.Clear();owner=0;}
    return;
   }
   if(h==0||!EditorTarget.FlutterView(h))return;
   if(kind==CaptureStart){
    chatClick=null;press.Clear();
    owner=EditorTarget.ChatRoot(h);
    if(owner!=0&&EditorTarget.ChatPointer(h,out var start,out bool text))press.Begin(h,start,text);
    return;
   }
   if(owner==0||!EditorTarget.ChatPointer(h,out var pt,out bool beam)){press.Clear();return;}
   var click=press.End(h,pt,beam,time,EditorTarget.ChatDpi(h));
   if(click==null||owner!=GetForegroundWindow())return;
   var app=AppName(owner);
   // The Flutter focus and cursor can arrive after mouse-up. Validate both
   // in the normal acquisition loop, not once inside this event callback.
   if(ClawHost(app)&&Profiles.Compatible(Local.Current,app))chatClick=click;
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
  if(g.caret!=0&&(g.caret!=focus||g.rect.Width-g.rect.X!=1||g.rect.Height-g.rect.Y!=1))return null;
  var caret=g.caret==0?Point.Empty:g.rect.Location;
  if(starting&&caret.IsEmpty&&!click.Recent(unchecked((uint)Environment.TickCount)))return null;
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
 internal static EditorTarget ReadChat(nint window,nint focus,int pid,Point caret,Live.ChatClick click,bool starting){
  if(!FlutterView(focus)||WindowClass(window)!="FLUTTER_RUNNER_WIN32_WINDOW"||
     GetAncestor(focus,2)!=window||NativeBlocked(window,focus)||!GetWindowRect(focus,out var rect))return null;
  var el=Client.GetFocusedElementBuildCache(Cache);
  if(UnsafeElement(el)||el.CachedControlType!=UIA_PaneControlTypeId||el.CurrentProcessId!=pid||
     Available(el,UIA_IsValuePatternAvailablePropertyId)||Rect(el.CachedBoundingRectangle)!=Rect(rect))return null;
  return ChatIdentity(window,pid,Rect(rect),GetDpiForWindow(focus),caret,click,starting);
 }
 // Relative to FLUTTERVIEW in device-independent pixels. Keep the search
 // field, conversation list and right-hand action buttons out of the box.
 internal static EditorTarget ChatIdentity(nint window,int pid,Rectangle view,uint dpi,Point caret,Live.ChatClick click,bool starting){
  if(dpi==0||window==0||pid<=0||click==null||click.View==0||!view.Contains(click.Point))return null;
  int Px(int n)=>(int)Math.Round(n*dpi/96d);
  var box=Rectangle.FromLTRB(view.Left+Px(398),view.Bottom-Px(145),view.Right-Px(142),view.Bottom-Px(4));
  var position=new Point(view.Left+caret.X,view.Top+caret.Y);
  int fromBottom=view.Bottom-click.Point.Y;
  if(view.Height<Px(300)||!box.Contains(click.Point)||fromBottom<Px(8)||fromBottom>Px(52))return null;
  // A new Flutter view can have no IME caret until the first character.
  // In that case require a real text cursor during the paired press and
  // release. A known caret outside the composer always vetoes the click.
  if(caret.IsEmpty){
   if(!click.TextCursor||fromBottom<Px(12)||fromBottom>Px(48))return null;
  }else if(!box.Contains(position)||starting&&view.Bottom-position.Y>Px(80))return null;
  return new([-26,pid,(int)window,(int)click.View,(int)click.Time,view.X,view.Y,view.Width,view.Height,(int)dpi],
     box,Fallback:true);
 }
}
