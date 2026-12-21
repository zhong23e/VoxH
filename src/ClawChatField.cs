using System.Runtime.InteropServices;
using static UiaIds;

partial class Live {
 // Flutter keeps a 1px IME caret even when Tab moves to a button. Pair the
 // caret with an actual click in the same view. Never cache a UIA element.
 internal sealed record ChatClick(nint View,Point Point,uint Time){
  public bool Fresh(uint now)=>unchecked(now-Time)<=30000;
 }
 static volatile ChatClick chatClick;
 static bool ClawHost(string app)=>app.Equals("ClawChat",StringComparison.OrdinalIgnoreCase);
 sealed class ChatClicks:IDisposable {
  delegate void WinEvent(nint hook,uint kind,nint h,int obj,int child,uint thread,uint time);
  [DllImport("user32")]static extern nint SetWinEventHook(uint first,uint last,nint mod,WinEvent cb,uint pid,uint thread,uint flags);
  [DllImport("user32")]static extern bool UnhookWinEvent(nint h);
  [DllImport("user32")]static extern bool GetCursorPos(out Point p);
  const uint Foreground=3,CaptureStart=8,CaptureEnd=9;
  readonly WinEvent callback;
  readonly nint capture,foreground;
  nint pressed;
  Point start;
  public ChatClicks(){
   callback=Changed;
   foreground=SetWinEventHook(Foreground,Foreground,0,callback,0,0,0);
   if(foreground!=0)capture=SetWinEventHook(CaptureStart,CaptureEnd,0,callback,0,0,0);
  }
  void Changed(nint hook,uint kind,nint h,int obj,int child,uint thread,uint time){
   chatClick=null;
   var down=pressed;pressed=0;
   if(kind==Foreground||h==0)return;
   if(kind==CaptureStart){
    if(EditorTarget.FlutterView(h)&&GetCursorPos(out start))pressed=h;
    return;
   }
   if(down!=h||!EditorTarget.TextPointer(h,out var pt)||Math.Abs(pt.X-start.X)>4||Math.Abs(pt.Y-start.Y)>4)return;
   var window=GetForegroundWindow();
   if(window==0||TargetFocus()!=h)return;
   var app=AppName(window);
   if(ClawHost(app)&&Profiles.Compatible(Local.Current,app))chatClick=new(h,pt,time);
  }
  public void Dispose(){
   if(capture!=0)UnhookWinEvent(capture);
   if(foreground!=0)UnhookWinEvent(foreground);
   chatClick=null;
  }
 }
 static EditorTarget ChatField(nint window,nint focus,bool starting){
  var click=chatClick;
  if(click==null||click.View!=focus||starting&&!click.Fresh(unchecked((uint)Environment.TickCount)))return null;
  Gui g=new(){size=Marshal.SizeOf<Gui>()};
  if(!GetGUIThreadInfo(0,ref g)||g.active!=window||g.focus!=focus||g.caret!=focus||(g.flags&30)!=0||
     g.rect.Width-g.rect.X!=1||g.rect.Height-g.rect.Y!=1)return null;
  GetWindowThreadProcessId(window,out uint pid);
  GetWindowThreadProcessId(focus,out uint child);
  if(pid==0||child!=pid)return null;
  var target=EditorTarget.ReadChat(window,focus,(int)pid,g.rect.Location,click,starting);
  return chatClick==click?target:null;
 }
}

sealed partial record EditorTarget {
 [StructLayout(LayoutKind.Sequential)]struct CursorInfo{public int size,flags;public nint cursor;public Point point;}
 [DllImport("user32")]static extern bool GetCursorInfo(ref CursorInfo info);
 [DllImport("user32")]static extern nint LoadCursorW(nint module,nint id);
 [DllImport("user32")]static extern uint GetDpiForWindow(nint h);
 internal static bool FlutterView(nint h)=>WindowClass(h)=="FLUTTERVIEW";
 internal static bool TextPointer(nint h,out Point point){
  CursorInfo info=new(){size=Marshal.SizeOf<CursorInfo>()};
  bool ok=GetCursorInfo(ref info);
  point=info.point;
  return ok&&info.flags==1&&info.cursor!=0&&info.cursor==LoadCursorW(0,32513)&&WindowFromPoint(point)==h;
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
  var box=Rectangle.FromLTRB(view.Left+Px(390),view.Bottom-Px(145),view.Right-Px(114),view.Bottom-Px(4));
  var position=new Point(view.Left+caret.X,view.Top+caret.Y);
  if(view.Height<Px(300)||!box.Contains(position)||!box.Contains(click.Point)||
     starting&&(view.Bottom-position.Y>Px(62)||Math.Abs(click.Point.Y-position.Y)>Px(28)))return null;
  return new([-26,pid,(int)window,(int)click.View,(int)click.Time,view.X,view.Y,view.Width,view.Height,(int)dpi],
     box,Fallback:true);
 }
}
