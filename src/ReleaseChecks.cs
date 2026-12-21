using System.Net.WebSockets;
using System.Threading.Channels;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;

static class ReleaseChecks {
 public static async Task Run(string dir,Action<bool,string> check){
    var a=new VoiceAccount(Guid.NewGuid().ToString("N"),"work",CloudVendor.Qwen,true);
    var b=new VoiceAccount(Guid.NewGuid().ToString("N"),"home",CloudVendor.Qwen);
    var p=new Options(Accounts:[a,b],AccountId:a.Id,Backups:[b.Id,"2","2"],SendWords:true,Fast:false);
    check(Profiles.Valid(p)&&Profiles.Primary(p).Streaming,"select account model");
    check(Profiles.Chain(p).Count()==1,"fallback off by default");
    check(!Profiles.Valid(p with{Accounts=[a,a]})&&!Profiles.Valid(p with{AccountId="bad"}),"reject alias and unknown id");
    check(!Profiles.Valid(p with{Accounts=[a,b with{Id="../test"}]}),"reject non-id credential path");
    var ka=Guid.NewGuid().ToString("N");var kb=Guid.NewGuid().ToString("N");
    var encrypted=Profiles.Changes(new(),p,new Dictionary<string,string>{{a.Id,ka},{b.Id,kb}},dir);
    try{
     Local.SaveKeys(dir,new Dictionary<CloudVendor,string>(),()=>{},extra:encrypted);
     check(Profiles.Key(Profiles.Primary(p),dir)==ka&&Profiles.Key(Profiles.Resolve(p,b.Id),dir)==kb,"separate credentials for same vendor");
     check(!JsonSerializer.Serialize(p).Contains(ka)&&!Encoding.UTF8.GetString(encrypted[a.PathName()]).Contains(ka),"key not in metadata");
     var swapped=Profiles.Resolve(p,b.Id);
     File.WriteAllBytes(Path.Combine(dir,b.PathName()),encrypted[a.PathName()]);
     bool rejected=false;
     try{Profiles.Key(swapped,dir);}catch(CryptographicException){rejected=true;}
     check(rejected,"refuse swapped credential file");
     File.WriteAllBytes(Path.Combine(dir,b.PathName()),encrypted[b.PathName()]);
     var reduced=p with{Accounts=[a],Backups=[]};
     var remove=Profiles.Changes(p,reduced,new Dictionary<string,string>(),dir);
     try{Local.SaveKeys(dir,new Dictionary<CloudVendor,string>(),()=>throw new IOException(),extra:remove);}catch(IOException){}
     check(Profiles.Key(swapped,dir)==kb,"atomic rollback after account removal");
     Local.SaveKeys(dir,new Dictionary<CloudVendor,string>(),()=>{},extra:remove);
     check(!File.Exists(Path.Combine(dir,b.PathName()))&&Profiles.Key(Profiles.Primary(p),dir)==ka,"account deletion is isolated");
    }finally{foreach(var e in encrypted.Keys)File.Delete(Path.Combine(dir,e));}
    p=p with{CloudFallback=true};
    check(Profiles.Chain(p).Select(Profiles.Id).SequenceEqual(new[]{a.Id,b.Id,"2"}),"fallback order and deduplication");
    check(!Profiles.Chain(p).Skip(1).Any(o=>o.Fast||o.SendWords),"no hotword sharing or socket reuse");
    check(!Profiles.Allows(p with{Mode=RecognitionMode.Offline},Profiles.Primary(p))&&!Profiles.Allows(p,Profiles.Resolve(p,"3")),"authorization boundary");
    var input=Channel.CreateUnbounded<byte[]>();input.Writer.TryWrite(new byte[640]);input.Writer.Complete();
    using(var s=new Session(p)){
      var first=new ScriptSocket{Denied=true};var second=new ScriptSocket();
      int count=0;
      await s.RunChain(input.Reader,_=>{},ct=>Task.FromResult<WebSocket>(++count==1?first:second),null,_=>true).WaitAsync(TimeSpan.FromSeconds(4));
      check(count==2&&first.Frames==0&&second.Received.Count==640&&s.cfg.AccountId==b.Id,"fallback before first audio only");
    }
    using(var s=new Session(p)){
      var failed=new ScriptSocket{FailAudio=true};int count=0;
      input=Channel.CreateUnbounded<byte[]>();input.Writer.TryWrite(new byte[640]);input.Writer.Complete();
      try{await s.RunChain(input.Reader,_=>{},ct=>{count++;return Task.FromResult<WebSocket>(failed);},null,_=>true).WaitAsync(TimeSpan.FromSeconds(4));}
      catch(WebSocketException){}
      check(count==1&&failed.Frames==1,"never replay consumed audio to another cloud");
    }
    check(Session.Budget(1600)==3200&&Session.Budget(2800)==4600&&Session.Budget(4500)==6300,"single bounded backup window");
    check(Session.Slice(1740,3,2800)==580&&Session.Slice(0,3,2800)==0&&Session.Slice(200,3,2800)==200,"share remaining time across backups");
    check(Session.Slice(4560,1,2800)==2800&&Session.Slice(3000,2,1600)==1500,"cap early refusal handoff");
    using(var group=new Session(p)){
        int attempts=0;
        var first=new ScriptSocket{Denied=true};var second=new ScriptSocket{Denied=true};
        input=Channel.CreateUnbounded<byte[]>();input.Writer.TryWrite(new byte[640]);input.Writer.Complete();
        try{await group.RunChain(input.Reader,_=>{},ct=>{
            if(++attempts==3)throw new ProviderFailure("fixture");
            return Task.FromResult<WebSocket>(attempts==1?first:second);
        },null,_=>true);}catch(ProviderFailure){}
        check(group.rejected.Select(o=>(o.Provider,o.Streaming)).SequenceEqual(new[]{(CloudVendor.Qwen,true),(CloudVendor.Qwen,false)})&&attempts==3,"separate rejected Message and Streaming statistics");
    }
    using(var stopped=new Session(p)){
        int attempts=0;
        var start=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ch=Channel.CreateUnbounded<byte[]>();ch.Writer.TryWrite(new byte[640]);
        var running=stopped.RunChain(ch.Reader,_=>{},async ct=>{
            attempts++;start.TrySetResult();await Task.Delay(Timeout.Infinite,ct);return null;
        },null,_=>true);
        await start.Task.WaitAsync(TimeSpan.FromSeconds(2));stopped.Stop(false);
        try{await running.WaitAsync(TimeSpan.FromSeconds(2));}catch(OperationCanceledException){}
        check(attempts==1&&stopped.rejected.Count==0&&stopped.cloudMs==0,"stop during connect never starts next account");
    }
    var sample=new Sample(35,95,188,243,670,710,125,1200,8,null,false,Reason:Handoff.NoResult);
    check(sample.TimingNote.Contains("60 ms")&&sample.TimingNote.Contains("545 ms")&&sample.TimingNote.Contains("40 ms")&&sample.RouteNote.Contains("没有返回文字"),"independent timing stages and fallback cause");
    var scoped=new Options(Words:"词条=通用",AppRules:[new("Code","strict","词条=专用"),new("blocked","block"),new("extra","compat"),new("ignored","block","",false)]);
    Profiles.CheckRules(scoped);
    check(Profiles.Blocked(scoped,"BLOCKED")&&!Profiles.Blocked(scoped,"ignored"),"per-app deny and suspend");
    check(!Profiles.Compatible(scoped,"Code")&&Profiles.Compatible(scoped with{UniversalInput=false},"extra"),"per-app strict and compatible");
    check(new Lexicon(Lexicon.ForApp(scoped,"Code",false)).Apply("词条")=="专用"&&new Lexicon(Lexicon.ForApp(scoped,"Other",false)).Apply("词条")=="通用","dictionary scope precedence");
    var actions=new List<VoiceAction>();
    var state=new StreamText(new Options(VoiceCommands:true)){Command=(act,prior)=>actions.Add(act)};
    string Feed(int id,string t,bool done=true)=>state.Update(new JsonObject{["sentence_id"]=id,["text"]=t,["sentence_end"]=done});
    check(Feed(1,"前面")=="前面"&&Feed(2,"换",false)=="前面"&&Feed(2,"换行。")=="前面\n","final commands, no partial leakage");
    check(Feed(3,"下一段")=="前面\n\n\n"&&Feed(4,"左括号").EndsWith("（")&&Feed(5,"右括号").EndsWith("）"),"paragraph and brackets");
    Feed(6,"我觉得应该停止听写");Feed(7,"停止听写",false);check(actions.Count==0,"do not trigger on embedded or interim commands");
    Feed(7,"停止听写。");Feed(7,"停止听写。");Feed(8,"删除上一句话");Feed(9,"撤销刚才的输入");
    check(actions.SequenceEqual(new[]{VoiceAction.Stop,VoiceAction.Previous,VoiceAction.Undo}),"commands run once");
    var phraseCfg=new Options(QuickPhrases:true,PhraseMap:"检查项目=先跑测试，再修复问题\n项目路径=D:\\Tools\\code\n输出原样=停止听写\n输入等式=x=y",VoiceCommands:true);
    var stream=new StreamText(phraseCfg){Command=(act,prior)=>throw new Exception("unexpected action")};
    string Say(int i,string line,bool final=true)=>stream.Update(new JsonObject{["sentence_id"]=i,["text"]=line,["sentence_end"]=final});
    check(Say(1,"检查",false)==""&&Say(1,"检查项目",false)=="","hold only matching partials");
    check(Say(1,"检查项目。")=="先跑测试，再修复问题"&&Say(1,"检查项目")=="先跑测试，再修复问题","expand once on final");
    check(Say(2,"检查项目可以吗",false).EndsWith("检查项目可以吗")&&Say(2,"帮我检查项目").EndsWith("帮我检查项目"),"leave embedded phrases literal");
    check(Say(3,"输出原样").EndsWith("停止听写"),"expansion never invokes a command");
    check(Say(4,"项目路径").EndsWith(@"D:\Tools\code")&&Say(5,"输入等式").EndsWith("x=y"),"preserve paths and equals signs");
    foreach(var invalid in new[]{"停止听写=测试","项目=一\n项目=二","测试=文本\t内容","坏例子","举例。=文本","口令="+new string('x',513)}){
        bool invalidPhrase=false;
        try{_=new PhraseBook(phraseCfg with{PhraseMap=invalid});}catch(FormatException){invalidPhrase=true;}
        check(invalidPhrase,"reject ambiguous or unsafe phrase");
    }
    var restored=System.Text.Json.JsonSerializer.Deserialize<Options>(System.Text.Json.JsonSerializer.Serialize(phraseCfg));
    check(new PhraseBook(restored).Match("项目路径",true)==@"D:\Tools\code","persist phrase settings");
    check(!new Lexicon(phraseCfg with{SendWords=true}).Vocabulary.ContainsKey("先跑测试，再修复问题"),"phrase not in cloud hints");
    check(new StreamText(phraseCfg with{QuickPhrases=false}).Update(new JsonObject{["sentence_id"]=1,["text"]="检查项目",["sentence_end"]=true})=="检查项目","disabled shortcut is literal");
    check(new VoiceActions("请断行=换行").Transform("请断行",true,null)=="\n","custom phrase mapping");
    check(new StreamText().Update(new JsonObject{["sentence_id"]=1,["text"]="换行",["sentence_end"]=true})=="换行","literal default");
 }
}
