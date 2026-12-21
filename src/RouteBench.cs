using System.Net.WebSockets;
using System.Threading.Channels;
using System.Diagnostics;

// Synthetic audio and in-memory sockets only. Retain no user content.
static class RouteBench {
 sealed class Silent:ScriptSocket {
   public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer,CancellationToken ct){
     await Task.Delay(Timeout.Infinite,ct);throw new InvalidOperationException();
   }
 }
 static ChannelReader<byte[]> Input(){
   var pipe=Channel.CreateUnbounded<byte[]>();pipe.Writer.TryWrite(new byte[640]);pipe.Writer.Complete();return pipe.Reader;
 }
 public static async Task<int> Run(){
   var report=new List<string>();
   try{
     var cfg=new Options(Fast:true,FailoverMs:2800);
     for(int round=0;round<3;round++){
     Connection.Invalidate();
     for(int i=0;i<4;i++){
        using var s=new Session(cfg);
        using var replay=new RecoveryAudio();
        await s.Transport(Input(),_=>{},ct=>Task.FromResult<WebSocket>(new ScriptSocket()),true,replay);
     }
     Connection.Take(Connection.Generation)?.Dispose();
     {
        using var s=new Session(cfg);
        using var replay=new RecoveryAudio();
        var silent=new Silent();var second=new ScriptSocket();
        Connection.Return(silent,Connection.Generation);
        var watch=Stopwatch.StartNew();
        await s.Transport(Input(),_=>{},ct=>Task.FromResult<WebSocket>(second),true,replay);
        report.Add($"stale {watch.ElapsedMilliseconds}ms firstBytes={silent.Received.Count} secondBytes={second.Received.Count}");
        if(!s.retried||silent.Frames>0||second.Received.Count!=640)return 1;
        Connection.Take(Connection.Generation)?.Dispose();
     }
     }
     var routes=Enumerable.Range(1,3).Select(i=>new VoiceAccount(Guid.NewGuid().ToString("N"),"mock"+i,CloudVendor.Qwen)).ToArray();
     var raw=cfg with{Fast=false,FailoverMs=1600,CloudFallback=true,Accounts=routes,Backups=routes.Select(a=>a.Id).ToArray()};
     for(int i=0;i<3;i++){
        using var s=new Session(raw);int calls=0;
        async Task<WebSocket> Hang(CancellationToken t){calls++;await Task.Delay(Timeout.Infinite,t);throw new InvalidOperationException();}
        var watch=Stopwatch.StartNew();
        try{await s.RunChain(Input(),_=>{},Hang,null,_=>true);return 2;}
        catch(Exception e) when(e is OperationCanceledException or TimeoutException){}
        report.Add($"all-hung {watch.ElapsedMilliseconds}ms attempts={calls} cloudMs={s.cloudMs}");
        if(s.cloudMs!=0||calls<2)return 3;
     }
     return 0;
   }catch(Exception e){report.Add(e.ToString());return 90;}
   finally{File.WriteAllLines("timings.txt",report);}
 }
}
