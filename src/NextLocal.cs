// A slow cold start can dominate successive short dictations under load.
// Only a fresh CPU worker may wait here. A worker that has seen a field,
// a review grant or any PCM is never put back. The live form owns the slot.
sealed class NextLocal(int lifetime=45000) {
 readonly object gate=new();
 LocalWorker spare;
 System.Threading.Timer expiry;
 int silence;
 long slowUntil;

 // Called by the UI once, after the first successful write to a real editor.
 internal LocalWorker AfterWrite(Session current){
  if(!current.started||!current.offline||current.cfg.Mode!=RecognitionMode.Offline||current.cfg.UseServer()||
     current.attemptedCloud||current.restrictedInput||current.Finishing||current.written==0||
     !current.CanWrite(current))return null;
  long now=Environment.TickCount64;
  if(Volatile.Read(ref current.localReady)-current.focusMs>=1400)slowUntil=now+120000;
  if(now>=slowUntil)return null;
  lock(gate){
   if(spare!=null)return null;
   silence=current.cfg.Silence;
   var worker=new LocalWorker(silence);
   spare=worker;
   expiry=new System.Threading.Timer(_=>Remove(worker)?.Abandon(),null,lifetime,Timeout.Infinite);
   return worker;
  }
 }
 LocalWorker Remove(LocalWorker expected=null){
  lock(gate){
   if(spare==null||expected!=null&&expected!=spare)return null;
   var worker=spare;
   spare=null;
   expiry.Dispose();expiry=null;
   return worker;
  }
 }
 internal LocalWorker Take(Session next){
  var worker=Remove();
  if(worker==null)return null;
  if(silence==next.cfg.Silence&&worker.Claim(next))return worker;
  worker.Abandon();
  return null;
 }
 internal void Clear(){
  slowUntil=0;
  Remove()?.Abandon();
 }
}
