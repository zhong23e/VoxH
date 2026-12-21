using static System.Runtime.InteropServices.Marshal;

partial class Live {
 // Compare the OS event times, not the time at which a busy UI dispatches
 // them. Keep independent key combinations and different windows separate.
 internal sealed class ShortcutEdges {
  nint window;
  uint time;
  int key;
  public bool Accept(nint target,int code,uint stamp){
   if(key==code&&target==window&&unchecked(stamp-time)<65)return false;
   window=target;key=code;time=stamp;
   return true;
  }
 }
 readonly ShortcutEdges edges=new();
 // Only intercept the system chord here. Keep editor tracking, custom
 // shortcuts, the session state machine and all UI work on the UI thread.
 internal sealed class WinChord {
  bool held;
  int win;
  internal bool Consume(int k,bool up,bool left,bool right,bool other,out bool toggle,out bool release){
   toggle=release=false;
   if(k==72){
    if(held){
     if(up){held=false;return true;}
     if(left||right)return true;
     held=false;win=0; // Win is no longer down: the H-up and Win-up were missed
    }
    if(up||other||left==right)return false;
    held=toggle=true;win=left?91:92;
    return true;
   }
   if(k is 91 or 92){
    // A new press of the chord's Win key means its key-up was missed
    // (Win does not auto-repeat once H has been pressed).
    if(!up&&(win==0||win==k)){held=false;win=0;}
    if(up&&win==k){win=0;release=true;}
   }
   return false;
  }
  public void Reset(){held=false;win=0;}
 }
 sealed class ShortcutPump:IDisposable {
  readonly Live owner;
  readonly Proc callback;
  readonly WinChord chord=new();
  readonly TaskCompletionSource<Control> ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
  nint handle;
  volatile bool closing;
  public ShortcutPump(Live live){
   owner=live;callback=OnKey;
   var thread=new Thread(Run){IsBackground=true,Name="VoxH Win+H"};
   thread.SetApartmentState(ApartmentState.STA);
   thread.Start();
  }
  void Run(){
   try{
    using var control=new Control();
    _=control.Handle;
    ready.TrySetResult(control);
    if(!closing)Application.Run();
   }catch(Exception ex){ready.TrySetException(ex);}
   finally{if(handle!=0)UnhookWindowsHookEx(handle);}
  }
  public async Task<bool> Post(Action work){
   try{
    var control=await ready.Task.WaitAsync(TimeSpan.FromSeconds(1));
    if(closing)return false;
    control.BeginInvoke(work);
    return true;
   }catch(Exception){return false;} // main hook remains the fallback
  }
  public Task<bool> Bind()=>Post(()=>{
   if(closing)return;
   var next=SetWindowsHookExW(13,callback,GetModuleHandleW(0),0);
   if(next==0)return;
   if(handle!=0)UnhookWindowsHookEx(handle);
   handle=next;
   if(!Down(72)&&!Down(91)&&!Down(92))chord.Reset();
  });
  nint OnKey(int code,nint w,nint l){
   if(code==0&&!closing){
    int k=ReadInt32(l),flags=ReadInt32(l,8);
    if((k is 72 or 91 or 92)&&(flags&0x12)==0){
     bool up=(flags&128)!=0;
     bool left=k==72&&Down(91),right=k==72&&Down(92);
     if(k==72&&!up&&left!=right&&owner.session==null&&Local.Current.GameMode&&InGame())
      return CallNextHookEx(0,code,w,l);
     if(chord.Consume(k,up,left,right,k==72&&Other(),out bool toggle,out bool release)){
      if(toggle)owner.PostToggle(GetForegroundWindow(),unchecked((uint)ReadInt32(l,12)));
      return 1;
     }
     if(release&&ReleaseWin(k))return 1;
    }
   }
   return CallNextHookEx(0,code,w,l);
  }
  public void Dispose(){
   closing=true;
   if(!ready.Task.IsCompletedSuccessfully)return;
   try{ready.Task.Result.BeginInvoke(()=>Application.ExitThread());}
   catch(InvalidOperationException){}
  }
 }
 static bool ReleaseWin(int k){
  var keys=new[]{K(0xe8),K(0xe8,2),K(k,3)};
  return SendInput(3,keys,40)==3;
 }
 int pendingToggles;
 int cancelledStarts;
 uint stopStamp; // OS time of the last stop key, lock or sleep (UI thread)
 void PostToggle(nint pressed,uint stamp){
  int epoch=Volatile.Read(ref cancelledStarts);
  var active=session;
  if(active is {stopped:true})active=null;
  Interlocked.Increment(ref pendingToggles);
  bool posted=SafeBeginInvoke(()=>{
   try{
    // Only a stop key pressed after this Win+H cancels it. A late main
    // hook callback for an earlier Backspace must not drop it silently.
    bool cancelled=epoch!=cancelledStarts&&unchecked((int)(stopStamp-stamp))>=0;
    if(exiting||sessionLocked||sleeping||cancelled||
       active!=null&&(session!=active||active.stopped)||!edges.Accept(pressed,72,stamp))return;
    physicalAction++;DropUndo();
    Toggle(pressed);
   }finally{Interlocked.Decrement(ref pendingToggles);}
  });
  // A toggle that was never queued must not hold back every later write.
  if(!posted)Interlocked.Decrement(ref pendingToggles);
 }
 void Toggle(nint pressed){
  var action=ShortcutFor(queuedStart!=null,session);
  if(action!=ShortcutAction.Start){
   queuedStart=null;
   if(session is {stopped:false} currentRun)Cut(currentRun,settle:true,allowUndo:true);
   if(action==ShortcutAction.CancelPending)NotifyCancelledStart();
   return;
  }
  var ticket=queuedStart=new object();
  SafeBeginInvoke(()=>{
   if(queuedStart!=ticket)return;
   queuedStart=null;
   StartListening(pressed);
  });
 }
}
