using System.Net.WebSockets;
using System.Threading.Channels;
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Security.Cryptography;

// Deterministic input. No real microphone, credentials, speech endpoints or active editor.
static class FiveChecks {
 sealed class CancelProgress(CancellationTokenSource source):IProgress<int>{
    public void Report(int value)=>source.Cancel();
 }
 static async Task UpdateChecks(Action<bool,string> check){
    byte[] data="VoxH fixture"u8.ToArray();
    string hash=Convert.ToHexString(SHA256.HashData(data));
    JsonNode Entry(string v,bool draft=false,bool preview=false,bool wrong=false){
        var file=$"VoxH-{v}-Setup.exe";
        return JsonSerializer.SerializeToNode(new{tag_name="v"+v,draft,prerelease=preview,
            assets=new[]{new{name=file,state="uploaded",size=(long)data.Length,digest="sha256:"+hash,
                browser_download_url=wrong?"https://example.org/"+file:$"https://github.com/zhong23e/VoxH/releases/download/v{v}/{file}"}}});
    }
    var entries=new JsonArray(Entry("4.8.0"),Entry("5.0.0",preview:true),Entry("6.0.0",draft:true),Entry("7.0.0",wrong:true));
    var stable=GitHubReleases.Parse(entries,false);
    var preview=GitHubReleases.Parse(entries,true);
    check(stable.Count==1&&stable[0].Version==new Version(4,8,0)&&preview.Count==2&&preview[0].Preview,"release channel, drafts and exact asset URLs");
    check(!GitHubReleases.Allowed(new Uri("https://github.com.example.org/test"))&&
        !GitHubReleases.Allowed(new Uri("http://github.com/test"))&&
        !GitHubReleases.Allowed(new Uri("https://github.com:8443/")),"reject unexpected redirects");
    var asset=stable[0].Assets["Setup.exe"];
    var dir=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"update-"+Guid.NewGuid().ToString("N")));
    var path=Path.Combine(dir.FullName,"test.bin");
    Task Save(GitHubAsset a,CancellationTokenSource cancel=null)=>GitHubReleases.VerifyToFile(new MemoryStream(data),a,path,
        cancel==null?null:new CancelProgress(cancel),cancel?.Token??default);
    try{
        foreach(var invalid in new[]{asset with{Size=data.Length-1},asset with{Size=data.Length+1},asset with{Digest=new string('0',64)}}){
            try{await Save(invalid);throw new Exception("Invalid asset accepted");}catch(InvalidDataException){}
        }
        check(!dir.EnumerateFiles().Any(),"reject short, oversized or corrupt downloads");
        using var stop=new CancellationTokenSource();
        try{await Save(asset,stop);throw new Exception("Did not cancel");}catch(OperationCanceledException){}
        check(!dir.EnumerateFiles().Any(),"cancel after write removes partial file");
        await Save(asset);
        check(File.ReadAllBytes(path).SequenceEqual(data),"verified download saved");
        File.WriteAllText(path,"existing");
        try{await Save(asset);throw new Exception("Overwrote file");}catch(IOException){}
        check(File.ReadAllText(path)=="existing"&&dir.EnumerateFiles().Count()==1,"no overwrite and no orphan partial");
    }finally{File.Delete(path);dir.Delete();}
 }
 static async Task BoundaryChecks(Options route,Action<bool,string> check){
    var wait=new Session.CloudWait();
    wait.Stalled(30000,100,29800,30000,2800,true);
    check(!Session.CloudWait.ShowWait(30000,wait.Since)&&Session.CloudWait.ShowWait(31450,wait.Since),"wait starts at speech after long silence");
    wait.Stalled(32000,31980,29800,32000,2800);
    check(!Session.CloudWait.ShowWait(45000,wait.Since),"progress clears waiting cue");
    wait.Stalled(50000,31980,29800,49950,2800);
    check(!Session.CloudWait.ShowWait(50000,wait.Since),"resuming speech starts a new wait");
    using var edge=new Session(route);
    check(edge.ConnectBudget(false,0)==13000&&edge.ConnectBudget(true,0)==2800,"cloud-only grace and local fallback deadline");
    var input=Channel.CreateUnbounded<byte[]>();
    var first=new ScriptSocket();
    input.Writer.TryWrite(new byte[285000*32]);
    var task=edge.Continuous(input.Reader,(_,_,_)=>{},_=>Task.FromResult<WebSocket>(first),null);
    for(int i=0;i<100&&first.Finishes==0;i++)await Task.Delay(10);
    input.Writer.Complete();
    await task.WaitAsync(TimeSpan.FromSeconds(3));
    check(first.Finishes==1&&edge.usage==new Usage(80,16)&&edge.partNumber==0,"exact rollover boundary retains receipt without empty task");
    using var next=new Session(route);
    input=Channel.CreateUnbounded<byte[]>();
    input.Writer.TryWrite(new byte[285000*32]);input.Writer.TryWrite(new byte[640]);input.Writer.Complete();
    int count=0;
    await next.Continuous(input.Reader,(_,_,_)=>{},_=>Task.FromResult<WebSocket>(new ScriptSocket{MissingReceipt=++count==1}),null);
    check(count==2&&next.usage==null,"one missing receipt invalidates full estimate");
    using var stop=new Session(route);
    input=Channel.CreateUnbounded<byte[]>();
    var queued=new ScriptSocket();
    var pending=stop.Continuous(input.Reader,(_,_,_)=>throw new Exception("late text"),async ct=>{
        await Task.Delay(Timeout.Infinite,ct);return queued;
    },null);
    for(int i=0;i<20;i++)input.Writer.TryWrite(new byte[640]);
    stop.Stop(false);input.Writer.Complete();
    try{await pending.WaitAsync(TimeSpan.FromSeconds(2));}catch(OperationCanceledException){}
    check(queued.Frames==0&&stop.cloudMs==0&&!stop.CanWrite(stop),"stop while queued sends no buffered audio");
 }
 public static async Task<int> Run(bool soak) {
  var report=new List<string>();
  void Check(bool ok,string title){if(!ok)throw new InvalidDataException(title);report.Add("PASS "+title);}
  try{
   var route=new Options(Fast:false,Mode:RecognitionMode.Cloud);
   Check(!Session.ShouldRotate(259999,5000,285000)&&!Session.ShouldRotate(260000,500,285000)
       &&Session.ShouldRotate(260000,650,285000)&&Session.ShouldRotate(285000,0,285000),"pause or bounded rollover");
   Check(Session.AppendPart("今天，","，你好")=="今天，你好"&&Session.AppendPart("very","very")=="very very","no duplicate punctuation, no deleted words");
   using var s=new Session(route);
   var pipe=Channel.CreateUnbounded<byte[]>();
   var sockets=new List<ScriptSocket>();
   Task<WebSocket> Connect(CancellationToken _){
     var socket=new ScriptSocket();sockets.Add(socket);return Task.FromResult<WebSocket>(socket);
   }
   int frames=soak?15250:3100;int size=soak?640:3200;
   string last="";
   var watch=Stopwatch.StartNew();
   async Task Feed(){
    for(int i=0;i<frames;i++){
      if(soak){int delay=(int)(i*20-watch.ElapsedMilliseconds);if(delay>0)await Task.Delay(delay);}
      byte[] data=new byte[size];BitConverter.TryWriteBytes(data,i);
      pipe.Writer.TryWrite(data);
    }
    pipe.Writer.Complete();
   }
   var events=new List<(int,bool)>();
   var consumer=s.Continuous(pipe.Reader,(v,id,final)=>{last=v;events.Add((id,final));},Connect,null);
   await Feed();await consumer.WaitAsync(TimeSpan.FromSeconds(12));
   Check(sockets.Count==2&&sockets.All(x=>x.Finishes==1&&x.Starts==1)&&s.usage==new Usage(160,32),"two completed tasks, aggregated receipts");
   var bytes=sockets.SelectMany(x=>x.Received).ToArray();
   Check(bytes.Length==frames*size&&Enumerable.Range(0,frames).All(i=>BitConverter.ToInt32(bytes,i*size)==i),"ordered frames sent exactly once");
   Check(events.SequenceEqual(new[]{(1,false),(1,true),(10001,false),(10001,true)}),"segment IDs and final flags travel with text");
   Check(last=="测试一下测试一下"&&s.partNumber==1,"preserve separate repeated phrases");
   report.Add($"audioMs={s.cloudMs} elapsedMs={watch.ElapsedMilliseconds} frames={frames}");
   s.CloseOutput();Check(!s.Receive(s,"late")&&!s.CanWrite(s),"hard stop discards late result");
   using(var ring=new RecoveryAudio()){
     ring.NextPart("前段");ring.Push(new byte[3200]);ring.Note(new System.Text.Json.Nodes.JsonObject{["sentence_end"]=true,["end_time"]=100},"第二段");
     Check(ring.Merge("后续",true)=="前段第二段后续","offline recovery keeps prior segments");
   }
   var act=new VoiceAccount(Guid.NewGuid().ToString("N"),"Demo",CloudVendor.Qwen,true,LanguageMode:1,TimeoutMs:1600,Terms:"testo=Test",Hotwords:false);
   var raw=new Options(AccountId:act.Id,Accounts:[act],SendWords:true);
   var cfg=Profiles.Primary(raw);
   using(var overrideSession=new Session(raw with{Mode=RecognitionMode.Cloud}))
     Check(overrideSession.ConnectBudget(false,0)==1600,"explicit per-account timeout in cloud-only mode");
   var old=JsonSerializer.Deserialize<Totals>("""{"Sessions":8,"Outcomes":[[42],[],[],[],[],[90]]}""");
   var tracked=AccountStats.Record(old,cfg,0);
   for(int i=1;i<=30;i++)tracked=AccountStats.Record(tracked,cfg,i*10);
   tracked=AccountStats.Record(tracked,route,0);
   var stats=AccountStats.Summary(tracked,raw);
   Check(stats[0]==new AccountRow(1,0,1)&&stats[4]==new AccountRow(30,155,0)&&tracked.Sessions==8&&
      Routes.Summary(tracked.Outcomes)[5].Median==90&&!JsonSerializer.Serialize(tracked).Contains(act.Id),"30 samples per account, no raw ID, 4.x history preserved");
   var pruned=AccountStats.Prune(tracked,route,_=>true);
   Check(pruned.AccountOutcomes.Count==1&&AccountStats.Prune(pruned,route,_=>false).AccountOutcomes.Count==0,"deleted accounts and removed keys pruned");
   Check(cfg.English()&&!cfg.SendWords&&cfg.Streaming&&cfg.FailoverMs==1600&&cfg.AccountWords==act.Terms,"per-account overrides");
   Check(!Profiles.Primary(raw with{Mode=RecognitionMode.Offline}).English(),"offline language independent");
   var rule=new AppRule("Code",Style:"code");
   var repaired=Profiles.DropInvalidRules(raw with{AppRules=[new AppRule("Code",Style:"bad"),rule,new AppRule("CODE")]});
   Profiles.CheckRules(repaired);Check(repaired.AppRules is [var kept]&&kept==rule,"recover valid app style and skip duplicates");
   Check(Lexicon.ForApp(raw with{AppRules=[rule]},"CODE",false) is {Profile:AppProfile.Development,InnerCommas:true,Periods:false},"app style");
   Check(EditorTarget.ReplaceWord("A=B\n是以=甲","是以","所以")=="A=B\n是以=所以"&&!EditorTarget.WordAllowed("bad\ninput"),"explicit correction upsert");
   var preset=new MicPreset("device",1,true,1,150,20);
   MicPreset.Validate([preset]);var device=raw with{Devices=[preset]};
   Check(MicPreset.Find(device,"other")==null&&MicPreset.Find(device,"device").Apply(device) is {MicMode:CaptureMode.Far,QuietSeconds:20,Denoise:true},"endpoint profile");
   var buffer=BitConverter.GetBytes((short)24500);new FrameFilter(false,preset with{Suppression=0}).Process(buffer);
   Check(BitConverter.ToInt16(buffer)==32767,"input gain saturates");
   var sample=new Sample(1,2,0,0,100,130,10,500,2,null,false,Cloud:false,Offline:true,Server:true);
   var rows=Routes.Summary(Routes.Add(null,sample));
   Check(rows.Length==8&&rows[6].Median==120&&rows[5].Count==0&&sample.Route=="本机服务","local service statistics isolated");
   var api=sample with{Cloud=true,Offline=false,Written=460};
   rows=Routes.Summary(Routes.Add(Routes.Add(null,sample),api));
   Check(rows[6].Median==120&&rows[7].Median==450&&rows[0].Count==0&&api.Route=="公网 API","public API and loopback tracked separately");
   for(int i=0;i<6;i++)Connection.SampleFirst(Connection.Generation,route,450+i);
   Check(Connection.FirstBudget(route)==2800&&Connection.FirstBudget(cfg)==4000,"adaptive first word, distinct accounts");
   var trial=new ScriptSocket();
   var test=await ModelTrial.Run(raw,ct=>Task.FromResult<WebSocket>(trial),CancellationToken.None,false);
   Check(test.ms>0&&test.text=="测试一下"&&trial.Received.Count==87360&&trial.Starts==1,"trial uses exactly one synthetic sample");
   await BoundaryChecks(route,Check);
   await ApiQueueChecks.Run(Check,soak);
   await Update501Checks.Run(Check);
   await UpdateChecks(Check);
   Connection.Invalidate();Check(Connection.FirstBudget(route)==4000,"reset latency on network change");
   return 0;
  }catch(Exception ex){report.Add(ex.ToString());return 89;}
  finally{File.WriteAllLines(soak?"soak.txt":"v5.txt",report);}
 }
}
