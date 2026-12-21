using System.Threading.Channels;
using System.Text.Json;
using System.Net.WebSockets;
using System.Diagnostics;

// A short-lived process with a fixed PCM resource. No audio device or editor.
static class ModelTrial {
 internal static async Task<(long ms,string text)> Run(Options account,Func<CancellationToken,Task<WebSocket>> connect,CancellationToken token,bool realtime=true){
    var cfg=account with {Mode=RecognitionMode.Cloud,Fast=false,WarmIdle=false,CloudFallback=false,SendWords=false,
        AccountWords="",ScopedWords="",Words="",AppRules=[],BuiltIn=false,VoiceCommands=false,QuickPhrases=false};
    using var test=new Session(cfg){cfg=cfg};
    using var stop=token.Register(()=>test.Stop(false));
    using var pcm=typeof(ModelTrial).Assembly.GetManifestResourceStream("VoxH.sample");
    var pipe=Channel.CreateUnbounded<byte[]>();
    string last="";long first=0;
    var timer=Stopwatch.StartNew();
    var run=test.Transport(pipe.Reader,t=>{
        if(first==0&&t.Length>0)first=Math.Max(1,timer.ElapsedMilliseconds);
        last=t;
    },connect,false);
    try{
        while(pcm.Position<pcm.Length&&!run.IsCompleted){
            token.ThrowIfCancellationRequested();
            var packet=new byte[(int)Math.Min(pcm.Length-pcm.Position,Audio.FrameBytes)];
            pcm.ReadExactly(packet);
            pipe.Writer.TryWrite(packet);
            long wait=pcm.Position/32-timer.ElapsedMilliseconds;
            if(realtime&&wait>0)await Task.Delay((int)wait,token);
        }
    }catch{
        test.Stop(false);pipe.Writer.TryComplete();
        try{await run;}catch{}
        throw;
    }
    finally{pipe.Writer.TryComplete();}
    await run;
    return (first,last[..Math.Min(last.Length,128)]);
 }
 public static async Task<int> Start(){
    try{
        if(!Bridge.Check(Bridge.Settings)||Bridge.Check(Bridge.Active)||Local.Current.Mode==RecognitionMode.Offline)return 2;
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(16));
        using var reader=new StreamReader(Console.OpenStandardInput());
        var id=await reader.ReadLineAsync(limit.Token);
        var selected=Profiles.Resolve(Local.Current,id);
        if(!Profiles.Has(selected))return 3;
        var (ms,text)=await Run(selected,ct=>Connection.OpenAccount(selected,ct),limit.Token);
        using var sink=Console.OpenStandardOutput();
        await sink.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new {ms,text}));
        return 0;
    }catch{return 1;}
 }
}
