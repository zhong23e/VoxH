using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

static class EnglishChecks {
    sealed class Fake(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> answer):HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>answer(request,ct);
    }
    public static async Task Run(Action<string,bool> check){
        var en=new Options(SpeechLanguage:1,VoiceCommands:true,Symbols:true,Periods:true);
        var text=new StreamText(en);
        check("english spacing and contractions",text.Format("hello ，i ' m here！",true)=="Hello, I'm here!");
        check("english code and email",text.Format("api-key user@example.org 3.14",true)=="api-key user@example.org 3.14");
        check("english periods off",new StreamText(en with{Periods=false}).Format("today costs 3.14.",true)=="Today costs 3.14");
        check("english symbol",text.Format("Insert period.",true)==".");
        check("english command",new VoiceActions("",true).Transform("New line.",true,null)=="\n");
        check("english partial command",new VoiceActions("",true).Transform("new para",false,null)=="");
        check("english custom aliases",new VoiceActions("next row=line",true).Transform("Next row",true,null)=="\n");
        string Part(int i,string t)=>text.Update(new JsonObject{["text"]=t,["sentence_id"]=i,["sentence_end"]=true});
        Part(1,"hello.");check("english segment spacing",Part(2,"welcome back.")=="Hello. Welcome back.");
        Part(3,"hello");Part(4,"comma");
        check("continue after comma",Part(5,"my friend").EndsWith("Hello, my friend"));
        check("spoken measurements",new StreamText(en with{Units=true}).Format("wait 30 milliseconds, then 1.5 seconds",true)=="Wait 30ms, then 1.5s");
        check("preserve product case",text.Format("iPhone and english",true)=="iPhone and English");
        check("deepgram english",ServiceSpec.Endpoint(en with{Provider=CloudVendor.Deepgram}).Query.Contains("language=en&"));
        foreach(bool streaming in new[]{false,true}){
            var p=JsonSerializer.SerializeToNode(Session.Payload(en with{Streaming=streaming},new Lexicon(en)));
            check("qwen english "+streaming,(string)p["parameters"]["language_hints"][0]=="en");
        }
        var server=en with{LocalServer=true,Mode=RecognitionMode.Offline};
        foreach(var bad in new[]{"http://localhost.example/test","http://127.0.0.1@example.org/test","https://example.org/test","http://127.0.0.1:9000/x?token=bad","file:///test"}){
            try{LocalEndpoint.Validate(server with{ServerUrl=bad});check("reject nonlocal",false);}
            catch(ArgumentException){check("guard local URL",true);}
        }
        check("localhost pinned",LocalEndpoint.Validate(server with{ServerUrl="http://localhost:5000/inference"}).Host=="127.0.0.1");
        var auto=(server with{Mode=RecognitionMode.Auto}).Normalize();
        check("retain local preference without contacting server in Auto",auto.LocalServer&&!auto.UseServer()&&(auto with{Mode=RecognitionMode.Offline}).Normalize().UseServer());
        check("model not found message",LocalEndpoint.Failure(new HttpRequestException(null,null,System.Net.HttpStatusCode.NotFound)).Contains("模型"));
        using(var fail=new Session(server with{ServerUrl="https://example.org/remote"})){
            try{await fail.Dictate(Channel.CreateUnbounded<byte[]>().Reader,_=>{},_=>throw new Exception("cloud called"),true,false);
                check("invalid local endpoint blocked",false);}
            catch(LocalFailure){check("invalid local endpoint cannot use cloud",fail.offline&&!fail.attemptedCloud);}
        }
        var api=en with{Mode=RecognitionMode.Api,ApiUrl="https://asr.example.org/v1/",ApiModel="voice-1"};
        check("API uses its own route",api.UseServer()&&!api.LocalServer&&!Connection.CanWarm(api,true,true)&&!Profiles.Allows(api,en));
        check("base URL expands",LocalEndpoint.Validate(api).AbsoluteUri=="https://asr.example.org/v1/audio/transcriptions"
            &&LocalEndpoint.Validate(api with{ApiUrl="https://asr.example.org"}).AbsolutePath=="/v1/audio/transcriptions"
            &&LocalEndpoint.Validate(api with{ApiUrl="https://asr.example.org/custom/asr"}).AbsolutePath=="/custom/asr");
        foreach(string bad in new[]{"http://asr.example.org/v1","https://x@example.org/v1","https://example.org/?token=x","https://example.org/v1#x","wss://example.org/a","https://bad host/api"}){
            try{LocalEndpoint.Validate(api with{ApiUrl=bad});check("reject unsafe API address",false);}
            catch(ArgumentException){check("reject unsafe API address",true);}
        }
        check("offline rules override API",!Profiles.RouteFor(api with{AppRules=[new("notepad",Route:"local")]},"notepad").UseServer());
        using(var client=new HttpClient(new Fake(async (request,ct)=>{
            var body=((MultipartFormDataContent)request.Content).ToDictionary(x=>x.Headers.ContentDisposition.Name.Trim('"'));
            check("API key and model",request.Headers.Authorization?.ToString()=="Bearer fixture-key"&&
             request.RequestUri.AbsoluteUri=="https://asr.example.org/v1/audio/transcriptions"&&await body["model"].ReadAsStringAsync(ct)=="voice-1"
             &&body["file"].Headers.ContentType.MediaType=="audio/wav");
            return new(System.Net.HttpStatusCode.OK){Content=new StringContent("{\"text\":\"ready\"}")};
        }))){
            check("API test result",await LocalEndpoint.Request(client,api,"fixture-key",LocalEndpoint.Wave(new byte[32000]),default)=="ready");
        }
        using(var remote=new Session(api)){
            var input=Channel.CreateUnbounded<byte[]>();
            int calls=0;
            var outputs=new List<string>();
            var running=LocalServerClient.Run(remote,input.Reader,t=>outputs.Add(t),new Fake((req,ct)=>{
                calls++;
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent("{\"text\":\"hello world.\"}")});
            }));
            for(int i=0;i<80;i++)input.Writer.TryWrite(Enumerable.Repeat((byte)8,640).ToArray());
            for(int i=0;i<40;i++)input.Writer.TryWrite(new byte[640]);
            input.Writer.TryComplete();
            await running;
            check("API one upload per segment",calls==1&&outputs.Single()=="Hello world.");
        }
        using var s=new Session(server);
        var frames=Channel.CreateUnbounded<byte[]>();
        byte[] voice=Enumerable.Repeat((byte)8,640).ToArray();
        for(int i=0;i<20;i++)frames.Writer.TryWrite(voice);
        frames.Writer.TryComplete();
        string result=null;
        await LocalServerClient.Run(s,frames.Reader,t=>result=t,new Fake(async (request,ct)=>{
            var values=((MultipartFormDataContent)request.Content).ToDictionary(x=>x.Headers.ContentDisposition.Name.Trim('"'));
            var wave=await values["file"].ReadAsByteArrayAsync(ct);
            check("local WAV and model",wave.Length==12844&&wave.AsSpan(0,4).SequenceEqual("RIFF"u8)&&
                await values["model"].ReadAsStringAsync(ct)=="whisper-1"&&await values["language"].ReadAsStringAsync(ct)=="en");
            check("no cloud key on local call",request.Headers.Authorization==null);
            return new(System.Net.HttpStatusCode.OK){Content=new StringContent("{\"text\":\"hello world.\"}")};
        }));
        check("local transcript formatted",result=="Hello world."&&!s.attemptedCloud);
        var paused=Channel.CreateUnbounded<byte[]>();paused.Writer.TryWrite(voice);paused.Writer.TryComplete();
        try{
            await LocalServerClient.Run(s,paused.Reader,_=>check("no output on stop",false),new Fake((req,ct)=>{
                s.Stop(false);
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent("{\"text\":\"late\"}")});
            }));
        }catch(OperationCanceledException){}
        check("local stop closes output",!s.CanWrite(s));
    }
}
