using System.Diagnostics;
using System.Threading.Channels;

// Synthetic fixture only. Exercise preparation without a microphone or cloud endpoint.
static class LocalWorkerChecks {
 static async Task<int> Started(Session s){
  for(int i=0;i<200;i++){
   int id=Volatile.Read(ref s.workerId);
   if(id>0)return id;
   await Task.Delay(10);
  }
  throw new TimeoutException("offline preparation");
 }
 static bool Gone(int id){
  try{using var p=Process.GetProcessById(id);return p.HasExited;}
  catch(ArgumentException){return true;}
 }
 public static async Task Run(Action<bool,string> check){
  var cfg=new Options(Mode:RecognitionMode.Offline,VoiceCommands:false,QuickPhrases:false);
  foreach(var other in new[]{cfg with{Mode=RecognitionMode.Api},cfg with{Mode=RecognitionMode.Cloud},
      cfg with{LocalServer=true},cfg with{Mode=RecognitionMode.Auto}}){
   using var s=new Session(other);
   s.PrepareLocal();
   check(s.workerId==0&&s.TakePreparedLocal()==null,"only explicit built-in offline routes can prepare");
  }
  using(var s=new Session(cfg)){
   s.PrepareLocal();
   int id=await Started(s);
   await Task.Delay(80);
   check(!Gone(id)&&s.gpuStarts==0&&s.heard==0,"no GPU or result during unconfirmed CPU load");
   s.ReleasePreparedLocal();
   for(int i=0;i<100&&!Gone(id);i++)await Task.Delay(10);
   check(Gone(id),"abandoned worker exits");
  }
  using(var s=new Session(cfg)){
   s.PrepareLocal();
   int id=await Started(s);
   s.PrepareLocal();
   using var replay=new RecoveryAudio();
   check(LocalRecognition.ReviewMode(s,null)==0,"no GPU before confirmation");
   s.target=new EditorTarget([1],new(0,0,80,24));
   check(LocalRecognition.ReviewMode(s,null)==1&&LocalRecognition.ReviewMode(s,replay)==0,"local review excludes replay");
   s.target=s.target with{Fallback=true};
   check(LocalRecognition.ReviewMode(s,null)==2,"compatibility review only appends");
   s.cfg=s.cfg with{VoiceCommands=true};
   check(LocalRecognition.ReviewMode(s,null)==0,"final app policy disables review after preparation");
   s.cfg=s.cfg with{VoiceCommands=false,QuickPhrases=true};
   check(LocalRecognition.ReviewMode(s,null)==0,"phrases do not use GPU");
   var input=Channel.CreateUnbounded<byte[]>();
   foreach(var frame in File.ReadAllBytes("fixture.pcm").Chunk(640))input.Writer.TryWrite(frame);
   input.Writer.Complete();
   string last="";int finals=0;
   await LocalRecognition.Run(s,input.Reader,null,(text,_,final)=>{last=text;if(final)finals++;})
       .WaitAsync(TimeSpan.FromSeconds(9));
   check(id==s.workerId&&Gone(id)&&s.gpuStarts==0&&last=="今天测试语音输入"&&finals==1,
       "one prepared worker, no duplicated or lost audio, one final result");
  }
  using(var s=new Session(cfg)){
   foreach(string name in new[]{"start","ready","accepted","timeout","skipped","rejected","released"})
    check(s.ReviewEvent("gpu:"+name),"worker status event");
   check(!s.ReviewEvent("unrecognized")&&s.gpuStarts==1&&s.gpuReady&&s.gpuAccepted==1&&s.gpuTimeouts==1&&
      s.gpuSkipped==1&&s.gpuRejected==1&&s.gpuReleases==1,"review events use numeric counters only");
  }
 }
}
