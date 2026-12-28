using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

// In-memory transports exercise the same pipeline as the live engine.
sealed class BrokenResponse(string raw,bool afterReady=false):ScriptSocket {
    bool acknowledged;
    public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer,CancellationToken ct){
        if(afterReady){
            var r=await base.ReceiveAsync(buffer,ct);
            if(!acknowledged){acknowledged=true;return r;}
        }
        var data=Encoding.UTF8.GetBytes(raw.Replace("TASK",Id));
        data.AsSpan().CopyTo(buffer.AsSpan());
        return new(data.Length,WebSocketMessageType.Text,true);
    }
}
sealed class StuckAudio:ScriptSocket {
    public override Task SendAsync(ArraySegment<byte> bytes,WebSocketMessageType type,bool end,CancellationToken ct)=>
        type==WebSocketMessageType.Binary?Task.Delay(Timeout.Infinite,ct):base.SendAsync(bytes,type,end,ct);
}
static class Update501Checks {
    static void Policy(Action<bool,string> check){
        var damaged=new Options(AppRules:[
            new("Demo","compat"),new("DEMO","block","a=b\na=c",Style:"broken"),
            new("Other","strict","broken="),new("other","block",Enabled:false),
            new("Third","auto","word=Word"),new("Four","auto",Route:"removed")
        ]);
        var repaired=Profiles.DropInvalidRules(damaged);
        Profiles.CheckRules(repaired);
        repaired=JsonSerializer.Deserialize<Options>(JsonSerializer.Serialize(repaired)).Normalize();
        check(repaired.AppRules.Length==4&&Profiles.Blocked(repaired,"demo")&&Profiles.Rule(repaired,"Demo").Words=="","broken dictionary and duplicate preserve block after reload");
        check(!Profiles.Compatible(repaired,"Other")&&!Profiles.Blocked(repaired,"Other")&&Profiles.Rule(repaired,"Third").Words=="word=Word","disabled block stays disabled, strict wins, unrelated terms retained");
        check(Profiles.Blocked(repaired,"Four"),"unknown account cannot redirect dictation");
        var broken=Local.RecoverRules("""{"Mode":{},"AppRules":[{"Process":"Demo.exe","Mode":"block","Words":12}]}""");
        check(Profiles.Blocked(broken,"Demo")&&broken.Mode==RecognitionMode.Offline&&!broken.UniversalInput,"typed JSON errors still preserve known blocks");
        var conflict=Profiles.DropInvalidRules(damaged with{Devices=[null],Accounts=[new(Guid.NewGuid().ToString("N"),"broken",CloudVendor.Qwen,Terms:"a=b\na=c")]});
        Profiles.CheckRules(conflict);
        check(Profiles.Blocked(conflict,"Demo")&&conflict.Devices.Length==0&&conflict.Accounts[0].Terms=="","unrelated device or account damage cannot remove an app block");
        var identity=Live.AppIdentity("ChatGPT","OpenAI.Codex_2p2nqsd0c76g0");
        check(identity=="Codex"&&Live.AppIdentity("ChatGPT","OpenAI.ChatGPT_2p2nqsd0c76g0")=="ChatGPT"&&
            Live.AppIdentity("ChatGPT","")=="ChatGPT","package identity distinguishes the two desktop apps");
        var blocked=new Options(AppRules:[new("Codex","block")]);
        check(Profiles.Blocked(blocked,identity)&&!Profiles.Blocked(blocked,"ChatGPT"),"Codex-only block independent of ChatGPT");
        var legacy=new Options(AppRules:[new("ChatGPT","strict","abc=XYZ",Route:"1"),new("Codex","compat")]);
        check(Profiles.Rule(legacy,identity) is {Mode:"strict",Words:"",Route:""}&&Profiles.Blocked(new(AppRules:[new("ChatGPT","block")]),identity),"legacy restrictions survive without copying accounts or terms");
        var a=new VoiceAccount(Guid.NewGuid().ToString("N"),"Demo",CloudVendor.Deepgram,LanguageMode:1);
        var raw=new Options(Accounts:[a],AppRules:[new("Codex",Route:a.Id),new("Write",Route:"stream"),new("Mail",Route:"local")],CloudFallback:true,Backups:["1"]);
        Profiles.CheckRules(raw);
        var selected=Profiles.RouteFor(raw,identity);
        var primary=Profiles.Primary(selected);
        check(primary.English()&&primary.AccountId==a.Id&&primary.Provider==CloudVendor.Deepgram&&!primary.Fast&&Profiles.Chain(selected).Count()==1,"app account selects model, language, no warm socket or backup");
        check(Profiles.Allows(raw,primary)&&!Profiles.Allows(raw with{AppRules=[]},primary)&&
            !Profiles.Allows(raw with{Mode=RecognitionMode.Offline},primary),"reauthorize selected app against current settings");
        check(Profiles.RouteFor(raw,"Mail").Mode==RecognitionMode.Offline&&Profiles.RouteFor(raw,"Write").Streaming&&
            Profiles.RouteFor(raw with{Mode=RecognitionMode.Offline},identity).Mode==RecognitionMode.Offline,"offline always wins over app cloud preference");
        var match=DictationKey.Parse("Ctrl+Shift+J");
        check(match.Match(74,true,true,false,false,false,false)&&!match.Match(74,true,true,false,false,false,true)&&
            !match.Match(74,true,true,false,true,false,false)&&!match.Match(74,true,false,true,false,false,false),"exact physical shortcut only");
        check(!DictationKey.Valid("Ctrl+Alt+F8")&&!DictationKey.Valid("Ctrl+Alt+F9")&&!DictationKey.Valid("H")&&
            !DictationKey.Parse("Ctrl+Alt+H").Match(72,true,false,true,false,true,false),"reserved and AltGr combinations rejected");
        var old=JsonSerializer.Deserialize<Options>("{}").Normalize();
        check(!old.KeepHistory&&!old.FinishKey&&old.Shortcut=="","new input features opt in on upgrade");
        var recent=new RecentDictations();
        for(int n=0;n<12;n++)recent.Add("item-"+n+"!");
        check(recent.Count==10&&!recent.ToString().Contains("item-1!")&&recent.ToString().StartsWith("item-11!"),"bounded memory history newest first");
        recent.Clear();check(recent.Count==0&&recent.ToString()=="","history can be cleared");
        check(Enumerable.Range(1,13).All(i=>Bridge.Diagnosis(i,false).advice.Length>0&&Bridge.Diagnosis(i,true).advice.Length>0),"bilingual diagnostic advice");
    }
    static void Input(Action<bool,string> check){
        EditorTarget Probe(int id,bool safe=true,bool writable=true)=>EditorTarget.FallbackIdentity(1,1,2,[id],new(10,10,100,20),false,safe,writable);
        check(Probe(1,false)==null&&Probe(1,true,false)==null&&EditorTarget.TryFallback(0,0)==null,"unknown, protected and read-only fallback rejected");
        check(Probe(1).SameAs(Probe(1))&&!Probe(1).SameAs(Probe(2)),"same-window fallback detects changed runtime ID");
        var en=new Options(SpeechLanguage:1);
        check(Session.AppendPart("Hello.","World",en)=="Hello. World"&&Session.AppendPart("Hello.","World",new())=="Hello. World"&&
            Session.AppendPart("3.","14",new())=="3.14"&&Session.AppendPart("使用","VoxH",new())=="使用 VoxH"&&
            Session.AppendPart("使用","VoxH",new(Spacing:false))=="使用VoxH","English punctuation, mixed spacing and opt-out across segments");
        using var replay=new RecoveryAudio(en);
        replay.NextPart("Hello.");
        check(replay.Merge("World",true)=="Hello. World","offline joins share segment formatting");
        var lex=new Lexicon(Lexicon.ForApp(new(),"Codex",false));
        check(lex.Apply("Power Shell A P I Package 点 JSON")=="PowerShell API package.json","programming initials and filenames");
        var device=new Options(CaptureId:"headset",Devices:[new("headset",0,true,0,150,20),new("desktop",1,false,2,85,45)]);
        check(Audio.CanReopen(device,2,default)&&!Audio.CanReopen(device,3,default)&&!Audio.CanReopen(device with{RetryMic=false},0,default)&&
            !Audio.CanReopen(device,0,new CancellationToken(true)),"bounded reconnect cancels on stop or opt-out");
        check(MicPreset.Find(device,"headset").Gain==150&&MicPreset.Find(device,"desktop").Apply(device).Denoise&&
            MicPreset.Find(device,"headset").Apply(device).QuietSeconds==20,"microphone change and return use endpoint settings");
        using var pinned=new Session(device);
        var ids=new List<string>();
        Audio.CaptureWith(Channel.CreateUnbounded<byte[]>().Writer,pinned,()=>throw new Exception("wrong device"),(_,_,_,profile,id,_)=>{
            ids.Add(id);
            if(ids.Count==1)throw new MissingMicrophone();
        });
        check(ids.SequenceEqual(["headset","headset"])&&pinned.reopens==1&&!pinned.cancel.IsCancellationRequested,"unplug and reconnect never opens default while pinned");
        using var follow=new Session(device with{CaptureId=""});
        string current="headset";
        var trace=new List<(string,bool,int,CaptureMode)>();
        Audio.CaptureWith(Channel.CreateUnbounded<byte[]>().Writer,follow,()=>current,(_,s,speech,preset,id,_)=>{
            trace.Add((id,speech,preset.Gain,s.activeDistance));
            if(trace.Count<3){current=current=="headset"?"desktop":"headset";throw new MicFailure("changed");}
        });
        check(trace.SequenceEqual([("headset",true,150,CaptureMode.Near),("desktop",false,85,CaptureMode.Far),
            ("headset",true,150,CaptureMode.Near)])&&!follow.cancel.IsCancellationRequested,"reopen follows default, restores gain, capture path and distance");
    }
    public static async Task Run(Action<bool,string> check){
        Policy(check);Input(check);DictionaryChecks.Run(check);DailyChecks.Run(check);
        var cfg=new Options(Mode:RecognitionMode.Cloud,Fast:false,FailoverMs:1600);
        foreach(bool late in new[]{false,true}){
            using var s=new Session(cfg);
            var ch=Channel.CreateUnbounded<byte[]>();
            ch.Writer.TryWrite(new byte[640]);ch.Writer.Complete();
            int calls=0;
            var malformed=late?"""{"header":{"task_id":"TASK","event":"result-generated"},"payload":{"output":{"sentence":{"sentence_id":[]}}}}""":"{";
            try{
                await s.Dictate(ch.Reader,_=>throw new Exception("Unexpected write"),ct=>{calls++;return Task.FromResult<WebSocket>(new BrokenResponse(malformed,late));},true,false);
                throw new Exception("Invalid response accepted");
            }catch(SpeechResponseFailure){}
            check(!s.offline&&calls==(late?1:2),late?"invalid sentence never replays to another cloud":"invalid handshake retry limited in cloud-only");
        }
        foreach(var vendor in new[]{CloudVendor.Doubao,CloudVendor.Deepgram}){
            foreach(bool finish in new[]{false,true}){
                using var s=new Session(cfg with{Provider=vendor,FinishKey=true}){started=true};
                var ws=new ProviderChecks.Mock(vendor);
                var ch=Channel.CreateUnbounded<byte[]>();
                for(int i=0;i<4;i++)ch.Writer.TryWrite(new byte[640]);
                var task=s.Transport(ch.Reader,t=>s.Receive(s,t),_=>Task.FromResult<WebSocket>(ws));
                for(int i=0;i<100&&s.cloudMs<80;i++)await Task.Delay(10);
                if(finish)check(s.Finish()&&!s.Finish()&&s.CanWrite(s)&&s.finishCapture.IsCancellationRequested,"one explicit finish closes capture only");
                else s.Stop(true);
                ch.Writer.TryComplete();
                await task.WaitAsync(TimeSpan.FromSeconds(3));
                check(ws.Finishes==1&&ws.Received.Count==2560&&s.CanWrite(s)==finish,vendor+" sends 80 ms and one end frame on "+(finish?"finish":"immediate toggle"));
                s.Stop(false);
                check(!s.Receive(s,"late")&&s.pending==null,vendor+" hard stop still discards late text");
            }
        }
    }
}
