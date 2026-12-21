using System.Net.WebSockets;
using System.Text.Json.Nodes;
using System.Text.Json;
using System.Threading.Channels;

// All data for /protocol-test stays inside this process. No HTTP, keys, microphone or SendInput.
class ScriptSocket:WebSocket {
    readonly Channel<byte[]> inbound=Channel.CreateUnbounded<byte[]>();
    WebSocketState state=WebSocketState.Open;
    public bool Stale,FailAudio,Denied,MissingReceipt;
    public int DropAfter=-1;
    public string Partial="测试意下";
    public int Frames,Finishes,Starts;
    public readonly List<byte> Received=new();
    public string Id;
    public override WebSocketCloseStatus? CloseStatus=>null;
    public override string CloseStatusDescription=>null;
    public override WebSocketState State=>state;
    public override string SubProtocol=>null;
    public override void Abort(){state=WebSocketState.Aborted;inbound.Writer.TryComplete();}
    public override void Dispose(){state=WebSocketState.Closed;inbound.Writer.TryComplete();}
    public override Task CloseAsync(WebSocketCloseStatus status,string reason,CancellationToken ct){Dispose();return Task.CompletedTask;}
    public override Task CloseOutputAsync(WebSocketCloseStatus status,string reason,CancellationToken ct)=>CloseAsync(status,reason,ct);
    public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer,CancellationToken ct){
        var data=await inbound.Reader.ReadAsync(ct);
        data.AsSpan().CopyTo(buffer.AsSpan());
        return new(data.Length,WebSocketMessageType.Text,true);
    }
    void Event(string kind,object payload) {
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new {header=new {task_id=Id,@event=kind},payload});
        if(!inbound.Writer.TryWrite(bytes))throw new IOException();
    }
    public override Task SendAsync(ArraySegment<byte> data,WebSocketMessageType type,bool end,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(Stale)throw new WebSocketException();
        if(type==WebSocketMessageType.Binary) {
            Frames++;
            Received.AddRange(data.AsSpan().ToArray());
            if(FailAudio||DropAfter>0&&Frames>DropAfter)throw new WebSocketException();
            Event("result-generated",new {output=new{sentence=new{sentence_id=1,text=Partial,sentence_end=false}},usage=new{input_tokens=5,output_tokens=3}});
        }else{
            var node=JsonNode.Parse(data.AsSpan());
            var id=(string)node["header"]["task_id"];
            if((string)node["header"]["action"]=="run-task"){
                if(id==Id)throw new InvalidOperationException();
                Id=id;Starts++;
                Event(Denied?"task-failed":"task-started",new{});
            }else{
                if(id!=Id)throw new InvalidOperationException();
                Finishes++;
                Event("result-generated",new {output=new{sentence=new{sentence_id=1,text="测试一下。",sentence_end=true}}});
                Event("task-finished",MissingReceipt?null:new {usage=new{input_tokens=80,output_tokens=16,duration=6}});
            }
        }
        return Task.CompletedTask;
    }
}
static class ProtocolChecks {
    static async Task<int> RapidRestart(){
        Connection.Invalidate();
        int epoch=Connection.Generation;
        // Keep the new handshake unresolved until a receipt releases the
        // previous socket. Even a late, non-cancellable open must be closed.
        var slow=new TaskCompletionSource<WebSocket>(TaskCreationOptions.RunContinuationsAsynchronously);
        var previous=new ScriptSocket();
        var late=new ScriptSocket();
        CancellationToken opening=default;
        Connection.Draining("",1);
        using(var s=new Session(new(Fast:true))){
            var task=s.Transport(AudioFixture(),_=>{},token=>{opening=token;return slow.Task;});
            await Task.Delay(250);
            if(!Connection.Return(previous,epoch))return 101;
            await task.WaitAsync(TimeSpan.FromSeconds(2));
            slow.SetResult(late);
            for(int i=0;i<50&&late.State==WebSocketState.Open;i++)await Task.Delay(10);
            if(!s.reused||!opening.IsCancellationRequested||previous.Starts!=1||previous.Frames!=1||
               late.State!=WebSocketState.Closed||late.Starts!=0||late.Frames!=0)return 102;
            if(Connection.Take(epoch)!=previous)return 103;
            previous.Dispose();
        }
        // A refused handshake still waits briefly for the socket being returned.
        {
            var refused=Connection.Acquire(epoch,"",async _=>{await Task.Delay(50);throw new ProviderFailure("429");},CancellationToken.None);
            await Task.Delay(320);
            var back=new ScriptSocket();
            if(!Connection.Return(back,epoch))return 109;
            var got=await refused.WaitAsync(TimeSpan.FromSeconds(2));
            if(!got.reused||got.socket!=back)return 110;
            back.Dispose();
        }
        Connection.Draining("",-1);
        // A different account, or a receipt after network invalidation,
        // must never supply the socket to the old request.
        foreach(bool reset in new[]{false,true}){
            var pending=new TaskCompletionSource<WebSocket>(TaskCreationOptions.RunContinuationsAsynchronously);
            var wait=Connection.Acquire(epoch,"primary",_=>pending.Task,CancellationToken.None);
            if(reset)Connection.Invalidate();
            var other=new ScriptSocket();
            string account=reset?"primary":"secondary";
            if(!Connection.Return(other,Connection.Generation,account:account))return 104;
            if(Connection.Take(epoch,"primary")!=null)return 108;
            using var own=new ScriptSocket();
            pending.SetResult(own);
            var got=await wait;
            if(got.reused||got.socket!=own||Connection.Take(Connection.Generation,account)!=other)return 105;
            other.Dispose();
        }
        // Stopping during the handshake cannot start a task or consume audio.
        using(var stopped=new Session(new(Fast:true))){
            var pending=new TaskCompletionSource<WebSocket>(TaskCreationOptions.RunContinuationsAsynchronously);
            var socket=new ScriptSocket();
            var task=stopped.Transport(AudioFixture(),_=>{},_=>pending.Task);
            stopped.Stop(false);
            pending.SetResult(socket);
            try{await task;return 106;}catch(OperationCanceledException){}
            if(socket.Starts!=0||socket.Frames!=0||socket.State!=WebSocketState.Closed)return 107;
        }
        return 0;
    }
    static ChannelReader<byte[]> AudioFixture() {
        var ch=Channel.CreateUnbounded<byte[]>();ch.Writer.TryWrite(new byte[Audio.FrameBytes]);ch.Writer.Complete();return ch.Reader;
    }
    public static async Task<int> Run(){
        int made=0;var script=new ScriptSocket();
        Task<WebSocket> Connect(CancellationToken ct){made++;return Task.FromResult<WebSocket>(script);}
        var notes=new List<string>();
        try {
            for(int i=0;i<2;i++) {
                using var s=new Session(new());
                notes.Clear();
                await s.Transport(AudioFixture(),notes.Add,Connect);
                if(made!=1||script.Starts!=i+1||script.Frames!=i+1||script.Finishes!=i+1||s.reused!=(i==1))return 51;
                if(!notes.SequenceEqual(new[]{"测试意下","测试一下"}))return 52;
                if(s.usage==null||s.usage.Price!=.000552m||s.usage!=new Usage(80,16))return 53;
            }
            var stale=script;stale.Stale=true;script=new ScriptSocket();
            using(var s=new Session(new())) {
                await s.Transport(AudioFixture(),notes.Add,Connect);
                if(!s.retried||stale.State!=WebSocketState.Closed||made!=2||script.Frames!=1)return 54;
            }
            // A send during dictation discards anything still queued and any late final text.
            using(var s=new Session(new())) {
                notes.Clear();
                var pipe=Channel.CreateUnbounded<byte[]>();
                var gotFirst=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var tx=s.Transport(pipe.Reader,text=>{notes.Add(text);gotFirst.TrySetResult();},Connect);
                pipe.Writer.TryWrite(new byte[Audio.FrameBytes]);
                await gotFirst.Task.WaitAsync(TimeSpan.FromSeconds(2));
                s.Stop(true);pipe.Writer.TryWrite(new byte[Audio.FrameBytes]);pipe.Writer.TryComplete();
                await tx;
                if(!s.mic.IsCancellationRequested||script.Frames!=2||script.Finishes!=2||notes.Count!=1||s.usage==null)return 55;
            }
            using(var s=new Session(new())) {
                script.FailAudio=true;
                try{await s.Transport(AudioFixture(),notes.Add,Connect);return 56;}
                catch(WebSocketException){}
                if(s.retried||script.Frames!=3||Connection.Take(Connection.Generation)!=null)return 57;
            }
            script=new ScriptSocket{Denied=true};
            using(var s=new Session(new())) {
                try{await s.Transport(AudioFixture(),notes.Add,Connect);return 58;}
                catch(ProviderFailure){}
                if(s.retried||script.Frames!=0||script.Starts!=1)return 59;
            }
            script=new ScriptSocket();
            using(var s=new Session(new())) {
                var pipe=Channel.CreateUnbounded<byte[]>();
                var task=s.Transport(pipe.Reader,notes.Add,Connect);
                s.Stop(false);
                try{await task;return 60;}catch(OperationCanceledException){}
                if(script.Frames>0||script.Finishes>0||script.State==WebSocketState.Open)return 61;
            }
            Connection.Invalidate();
            int generation=Connection.Generation;
            Connection.ObservedAck(generation,35);Connection.ObservedAck(generation,72);
            if(Connection.ReuseDeadline(generation,1400)!=1400)return 82;
            Connection.ObservedAck(generation,127);
            if(Connection.ReuseDeadline(generation,1400)!=650)return 83;
            Connection.ObservedAck(generation,360);
            if(Connection.ReuseDeadline(generation,1400)!=1280||Connection.ReuseDeadline(generation,800)!=800)return 84;
            Connection.ReuseFailed(generation);
            if(Connection.ReuseDeadline(generation,1400)!=1400)return 85;
            script=new ScriptSocket();
            if(!Connection.Return(script,generation,20))return 62;
            await Task.Delay(75);
            if(Connection.Take(generation)!=null||script.State==WebSocketState.Open)return 63;
            Connection.Invalidate();
            if(Connection.Return(new ScriptSocket(),generation))return 64;
            script=new ScriptSocket();
            using(var s=new Session(new(Fast:false))) {
                await s.Transport(AudioFixture(),notes.Add,Connect);
                if(script.State==WebSocketState.Open||Connection.Take(Connection.Generation)!=null)return 65;
            }
            // Stream the same deterministic bytes through the other payload,
            // with one short final frame and a non-aligned number of frames.
            var frames=Channel.CreateBounded<byte[]>(32);
            var pcm=Enumerable.Range(0,13*Audio.FrameBytes+256).Select(i=>(byte)(i*37)).ToArray();
            foreach(var chunk in pcm.Chunk(Audio.FrameBytes))frames.Writer.TryWrite(chunk);
            frames.Writer.Complete();script=new ScriptSocket();
            using(var streaming=new Session(new(Fast:false,Streaming:true))){
                await streaming.Transport(frames.Reader,notes.Add,Connect);
                if(!pcm.SequenceEqual(script.Received)||script.Frames!=3||script.Starts!=1||script.Finishes!=1||
                    notes[^1]!="测试一下"||streaming.cloudMs!=pcm.Length/32)return 68;
            }
            var opts=new Options(Words:"科德克斯=Codex\n私有词语",BuiltIn:false);
            var serialized=JsonSerializer.Serialize(Session.Payload(opts,new Lexicon(opts)));
            if(serialized.Contains("vocabulary")||serialized.Contains("Codex"))return 66;
            opts=opts with {SendWords=true};
            var param=JsonNode.Parse(JsonSerializer.Serialize(Session.Payload(opts,new Lexicon(opts))))["parameters"];
            if((int)param["vocabulary"]["Codex"]!=4||param["vocabulary"]["科德克斯"]!=null)return 67;
            return await RapidRestart();
        }finally{Connection.Invalidate();}
    }
}
