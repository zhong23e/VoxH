using System.Net.WebSockets;
using System.Diagnostics;
using System.Threading.Channels;
using System.Text.Json;
using System.Text.Json.Nodes;

static class HybridChecks {
 // Accept the request but never acknowledge audio or produce a transcript.
 sealed class SilentAfterStart:ScriptSocket {
  public override Task SendAsync(ArraySegment<byte> data,WebSocketMessageType type,bool end,CancellationToken ct){
   if(Starts==0)return base.SendAsync(data,type,end,ct);
   ct.ThrowIfCancellationRequested();
   return Task.CompletedTask;
  }
 }
 // A transport may ignore both cancellation and Abort until the OS completes a write.
 sealed class BlockedWrite:ScriptSocket {
  readonly TaskCompletionSource release=new(TaskCreationOptions.RunContinuationsAsynchronously);
  public void Release()=>release.TrySetResult();
  public override Task SendAsync(ArraySegment<byte> data,WebSocketMessageType type,bool end,CancellationToken ct)=>
      type==WebSocketMessageType.Binary?release.Task:base.SendAsync(data,type,end,ct);
 }
 static bool Gone(int id){
  if(id==0)return false;
  try{using var p=Process.GetProcessById(id);return p.HasExited;}catch(ArgumentException){return true;}
 }
 public static async Task<int> Run(){
  // Synthetic fixture only. This harness supplies an in-memory WebSocket factory.
  if(!File.Exists("fixture.pcm")||!Local.Available())return 100;
  var pcm=File.ReadAllBytes("fixture.pcm");
  if(pcm.Length is <16000 or >160000)return 101;
  var log=new List<object>();
  try{
   await LocalWorkerChecks.Run((ok,name)=>{if(!ok)throw new Exception(name);});
   using(var ring=new RecoveryAudio()){
    for(int i=0;i<620;i++)ring.Push(Enumerable.Repeat((byte)i,640).ToArray());
    var audio=ring.Remaining();
    if(audio.Length!=RecoveryAudio.Limit||audio[0]!=120||audio[^1]!=619%256)return 102;
    ring.Note(new JsonObject{["sentence_end"]=true,["end_time"]=11000},"测试");
    if(ring.Remaining().Length!=44800||ring.Merge("继续",false)!="测试继续")return 103;
    ring.Note(new JsonObject{["sentence_end"]=false},"测试今天说话");
    if(ring.Merge("今天说",false)!=null||ring.Merge("今天说话，明天",true)!="测试今天说话，明天")return 104;
   }
   if(Connection.CanWarm(new(Mode:RecognitionMode.Offline),true,true)||Connection.CanWarm(new(),false,true))return 105;
   var wait=new Session.CloudWait();
   if(wait.Stalled(900,850,400,800,2800)||wait.Stalled(19000,850,400,800,2800)||
      wait.Stalled(20300,850,400,20200,2800)||wait.Stalled(22500,21000,400,22200,2800)||
      wait.Stalled(26400,21000,400,26350,2800)||!wait.Stalled(26510,21000,400,26480,2800)||
      wait.Stalled(26530,26520,400,26480,2800))return 115;
   var shortWait=new Session.CloudWait();
   if(shortWait.Stalled(700,600,0,0,1600,true)||shortWait.Stalled(6900,600,0,0,1600,true)||
      shortWait.Stalled(7000,600,20,100,1600,true)||shortWait.Stalled(11500,600,20,100,1600,true)||
      shortWait.Stalled(11600,600,20,360,1600,true)||!shortWait.Stalled(15700,600,20,360,1600,true)||
      shortWait.Stalled(15800,15750,20,360,1600,false))return 118;
   var mic=CaptureDevice.Read();
   log.Add(new {defaultEndpointFound=mic.Id!=null});
   using(var q=new Session(new(QuietSeconds:20))){
    if(q.IsQuiet(19999)||!q.IsQuiet(20000))return 106;
    q.meter.LastVoice=7000;
    if(q.IsQuiet(21000))return 107;
   }
   foreach(string scenario in new[]{"cloud","private","phrase","noKey","lost","denied","doubaoDenied","deepgramDenied","customDenied","dropped","stalled","blockedOpen","silentCloud","invalidJson","stuckSend","blockedWrite","abort","duringLoad","quietStop"}){
    bool offline=scenario is "private" or "phrase";
    var vendor=scenario switch{"doubaoDenied"=>CloudVendor.Doubao,"deepgramDenied"=>CloudVendor.Deepgram,"customDenied"=>CloudVendor.Custom,_=>CloudVendor.Qwen};
    var cfg=new Options(Provider:vendor,Fast:false,Mode:offline?RecognitionMode.Offline:RecognitionMode.Auto,FailoverMs:1600);
    if(scenario=="phrase")cfg=cfg with{QuickPhrases=true,PhraseMap="今天测试语音输入=检查相关功能，修复问题后运行测试"};
    cfg=Lexicon.ForApp(cfg,scenario=="private"?"Codex":"Antigravity",false);
    if(cfg.Profile!=AppProfile.Development)return 117;
    using var session=new Session(cfg);
    // Synthetic editor exercises the installed local second pass when present.
    if(scenario=="private")session.target=new EditorTarget([1],new(0,0,80,24),Offset:0);
    var ws=new ScriptSocket{Denied=scenario=="denied",DropAfter=scenario=="dropped"?18:-1,Partial="今天测试"};
    var blocked=scenario=="blockedWrite"?new BlockedWrite():null;
    var opening=scenario=="blockedOpen"?new TaskCompletionSource<WebSocket>(TaskCreationOptions.RunContinuationsAsynchronously):null;
    if(scenario=="silentCloud"){
     ws=new SilentAfterStart();
     session.meter.Speech=20;session.meter.LastVoice=350;
    }
    int calls=0,updates=0;long first=0;string last="";
    async Task<WebSocket> Connect(CancellationToken token){
     calls++;
     if(vendor!=CloudVendor.Qwen)throw new ProviderFailure("simulated service denial");
     if(scenario=="silentCloud")await Task.Delay(450,token);
     if(scenario=="stalled")await Task.Delay(Timeout.Infinite,token);
     if(opening!=null)return await opening.Task;
     if(scenario=="invalidJson")return new BrokenResponse("{");
     if(blocked!=null)return blocked;
     if(scenario=="stuckSend")return new StuckAudio();
     return ws;
    }
    var ch=Channel.CreateUnbounded<byte[]>();
    bool stop=scenario is "abort" or "duringLoad" or "quietStop";
    bool direct=stop||scenario=="lost";
    var task=session.Dictate(ch.Reader,text=>{
      if(first==0)first=session.clock.ElapsedMilliseconds;
      updates++;last=text;
    },Connect,scenario!="noKey",direct);
    for(int i=0;i<pcm.Length;i+=640){
     ch.Writer.TryWrite(pcm[i..Math.Min(i+640,pcm.Length)]);
     if(scenario=="private")await Task.Delay(20);
    }
    if(stop){
     while(scenario!="duringLoad"&&first==0&&!task.IsCompleted&&session.clock.ElapsedMilliseconds<5500)await Task.Delay(10);
    }
    long from=session.clock.ElapsedMilliseconds;
    if(scenario=="quietStop")session.mic.Cancel();
    if(stop&&scenario!="quietStop")session.Stop(scenario=="abort");
    ch.Writer.TryComplete();
    try{await task.WaitAsync(TimeSpan.FromSeconds(10));}catch(OperationCanceledException)when(stop){}
    finally{blocked?.Release();opening?.TrySetResult(ws);}
    if(opening!=null){
     for(int i=0;i<100&&ws.State==WebSocketState.Open;i++)await Task.Delay(10);
     if(ws.State!=WebSocketState.Closed||ws.Starts!=0||ws.Frames!=0||session.switchedAt is <1500 or >4500)return 122;
    }
    var released=session.clock.ElapsedMilliseconds-from;
    bool gone=Gone(session.workerId);
    var correct=last==(scenario=="phrase"?"检查相关功能，修复问题后运行测试":"今天测试语音输入");
    log.Add(new{scenario,handoff=session.handoff.ToString(),calls,first,updates,session.localReady,session.workerId,gone,correct,releaseMs=stop?released:-1,session.cloudMs});
    if(scenario=="silentCloud"&&(session.handoff!=Handoff.NoResult||session.switchedAt<4300||session.switchedAt>6500))return 119;
    if(offline||direct||scenario=="noKey"){if(calls!=0)return 108;}
    else if(calls!=(scenario=="invalidJson"?2:1))return 109;
    if(scenario=="invalidJson"&&session.cloudIssue!=9)return 120;
    if((scenario=="stuckSend"||blocked!=null)&&(session.cloudIssue!=10||session.switchedAt>5000||session.switchedAt<1550))return 121;
    if(scenario=="cloud"){
      if(session.workerId!=0||last!="测试一下"||session.usage==null)return 110;
      continue;
    }
    if(!session.offline||!gone)return 111;
    if(stop&&released>800)return 112;
    if(!stop&&!correct)return 113;
    if(stop&&session.CanWrite(session))return 116;
   }
   return 0;
  }catch(Exception ex){
   log.Add(new{error=ex.GetType().Name,inner=ex.InnerException?.GetType().Name});return 114;
  }finally{File.WriteAllText("hybrid-results.json",JsonSerializer.Serialize(log,new JsonSerializerOptions{WriteIndented=true}));}
 }
}
