using System.Buffers.Binary;
using System.IO.Compression;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Nodes;

// Bound each individual socket operation, including a driver that ignores cancellation.
// The protocol loops still join before offline replay. A detached I/O operation owns
// only its packet/buffer and cannot read the mic queue or publish a late result.
static class CloudIO {
    public static ValueTask SendFrame(this WebSocket ws,ReadOnlyMemory<byte> data,WebSocketMessageType type,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        var send=ws.SendAsync(data,type,true,ct);
        return send.IsCompletedSuccessfully?send:new(send.AsTask().WaitAsync(ct));
    }
    public static ValueTask<ValueWebSocketReceiveResult> ReadFrame(this WebSocket ws,Memory<byte> data,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        var read=ws.ReceiveAsync(data,ct);
        return read.IsCompletedSuccessfully?read:new(read.AsTask().WaitAsync(ct));
    }
}

// One adapter per recognition session. Only normalized sentences leave this boundary.
abstract class CloudStream(WebSocket socket) {
    const int MaxBytes=2*1024*1024;
    byte[] buffer=new byte[32768];
    protected readonly WebSocket ws=socket;
    public bool UnconfirmedTail {get;protected set;}
    public abstract Task Start(Options options,CancellationToken ct);
    public abstract ValueTask Audio(ReadOnlyMemory<byte> samples,bool last,CancellationToken ct);
    public abstract Task<bool> Receive(Action<JsonNode> sentence,CancellationToken ct);
    protected async Task<ReadOnlyMemory<byte>> Frame(WebSocketMessageType expected,CancellationToken ct){
        int n=0;
        while(true){
            if(n==buffer.Length){
                if(n>=MaxBytes)throw new InvalidDataException();
                Array.Resize(ref buffer,n*2);
            }
            var part=await ws.ReadFrame(buffer.AsMemory(n),ct);
            if(part.MessageType!=expected)throw new IOException("Unexpected cloud frame");
            n+=part.Count;
            if(part.EndOfMessage)return buffer.AsMemory(0,n);
        }
    }
    protected static JsonNode Parse(ReadOnlySpan<byte> data){
        try{return JsonNode.Parse(data) as JsonObject??throw new InvalidDataException();}
        catch(JsonException e){throw new InvalidDataException("Cloud JSON",e);}
    }
    protected static JsonNode Segment(int index,string text,bool done,long end)=>new JsonObject{
        ["sentence_id"]=index,["text"]=text,["sentence_end"]=done,["end_time"]=end
    };
    public static CloudStream Create(CloudVendor v,WebSocket socket,int protocol=0)=>v switch{
        CloudVendor.Custom=>protocol==2?new DoubaoStream(socket):new DeepgramStream(socket),
        CloudVendor.Doubao=>new DoubaoStream(socket),
        CloudVendor.Deepgram=>new DeepgramStream(socket),
        CloudVendor.Qwen=>null,
        _=>throw new ArgumentException()
    };
}
sealed class DeepgramStream(WebSocket socket):CloudStream(socket) {
    int index=1;
    double committed=-1;
    public override Task Start(Options options,CancellationToken ct)=>Task.CompletedTask;
    public override ValueTask Audio(ReadOnlyMemory<byte> data,bool last,CancellationToken ct)=>
        last?ws.SendFrame("{\"type\":\"CloseStream\"}"u8.ToArray().AsMemory(),WebSocketMessageType.Text,ct)
            :ws.SendFrame(data,WebSocketMessageType.Binary,ct);
    public override async Task<bool> Receive(Action<JsonNode> emit,CancellationToken ct){
        var bytes=await Frame(WebSocketMessageType.Text,ct);
        var message=Parse(bytes.Span);
        switch((string)message["type"]){
            case "Metadata":return true;
            case "Error":throw new ProviderFailure("Deepgram 拒绝了识别请求，请检查权限和额度。");
            case "Results":
                var alts=message["channel"]?["alternatives"] as JsonArray;
                if(alts==null||alts.Count==0)return false;
                string text=(string)alts[0]?["transcript"]??"";
                bool final=(bool?)message["is_final"]==true;
                double end=((double?)message["start"]??0)+((double?)message["duration"]??0);
                if(end>0&&end<=committed)return false;
                if(text.Length>0||final)emit(Segment(index,text,final,(long)Math.Round(end*1000)));
                if(final){index++;if(end>0)committed=end;}
                return false;
            default:return false;
        }
    }
}
sealed class DoubaoStream(WebSocket socket):CloudStream(socket) {
    int sequence,committed;
    readonly System.Text.StringBuilder confirmed=new();
    int lastPreview;
    readonly byte[] block=new byte[3200];
    int used;
    internal static byte[] Packet(int kind,int seq,ReadOnlySpan<byte> payload){
        byte[] frame=new byte[12+payload.Length];
        frame[0]=0x11;frame[1]=(byte)((kind<<4)|(seq<0?3:1));
        frame[2]=(byte)(kind==2?0:0x10);
        BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(4),seq);
        BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(8),payload.Length);
        payload.CopyTo(frame.AsSpan(12));return frame;
    }
    public override async Task Start(Options options,CancellationToken ct){
        var config=JsonSerializer.SerializeToUtf8Bytes(new {
            user=new {uid=Guid.NewGuid().ToString("N")},
            audio=new {format="pcm",codec="raw",rate=16000,bits=16,channel=1},
            request=new {model_name="bigmodel",enable_itn=true,enable_punc=true,show_utterances=true,
                result_type="full",end_window_size=options.Silence}
        });
        await ws.SendFrame(Packet(1,++sequence,config).AsMemory(),WebSocketMessageType.Binary,ct);
        var ack=await Frame(WebSocketMessageType.Binary,ct);
        if(Decode(ack.Span).done)throw new ProviderFailure("豆包初始化失败，请确认已开通流式语音识别 2.0 小时版。");
    }
    public override async ValueTask Audio(ReadOnlyMemory<byte> data,bool last,CancellationToken ct){
        while(!data.IsEmpty){
            int count=Math.Min(block.Length-used,data.Length);
            data[..count].CopyTo(block.AsMemory(used));used+=count;data=data[count..];
            if(used==block.Length){
                await ws.SendFrame(Packet(2,++sequence,block).AsMemory(),WebSocketMessageType.Binary,ct);
                used=0;
            }
        }
        if(last){
            await ws.SendFrame(Packet(2,-(++sequence),block.AsSpan(0,used)).AsMemory(),WebSocketMessageType.Binary,ct);
            used=0;
        }
    }
    internal static (JsonNode root,bool done) Decode(ReadOnlySpan<byte> b){
        if(b.Length<8||b[0]>>4!=1)throw new InvalidDataException();
        int kind=b[1]>>4,flags=b[1]&15,offset=(b[0]&15)*4;
        if(offset<4||offset+4>b.Length)throw new InvalidDataException();
        if(kind==15){
            int code=BinaryPrimitives.ReadInt32BigEndian(b[offset..]);
            throw new ProviderFailure($"豆包识别失败（{code}），请检查密钥、服务开通状态和额度。");
        }
        if(kind!=9)throw new InvalidDataException();
        if((flags&1)!=0)offset+=4;
        if((flags&4)!=0)offset+=4;
        if(offset+4>b.Length||BinaryPrimitives.ReadInt32BigEndian(b[offset..])!=b.Length-offset-4)
            throw new InvalidDataException();
        var body=b[(offset+4)..];int compression=b[2]&15;
        if(compression==1){
            using var zipped=new GZipStream(new MemoryStream(body.ToArray()),CompressionMode.Decompress);
            using var output=new MemoryStream();var bytes=new byte[8192];
            int n;
            while((n=zipped.Read(bytes))>0){
                if(output.Length+n>2*1024*1024)throw new InvalidDataException();
                output.Write(bytes,0,n);
            }
            body=output.ToArray();
        }else if(compression!=0)throw new InvalidDataException();
        var root=Parse(body);
        if(root["code"] is JsonValue status&&status.ToString() is not ("0" or "1000" or "20000000"))
            throw new ProviderFailure("豆包未接受本次请求，请核对账号权限。");
        return (root,(flags&2)!=0);
    }
    public override async Task<bool> Receive(Action<JsonNode> emit,CancellationToken ct){
        var data=await Frame(WebSocketMessageType.Binary,ct);
        var (root,done)=Decode(data.Span);
        var result=root["result"];
        if(result?["utterances"] is JsonArray list&&list.Count>0){
            for(int i=committed;i<list.Count;i++){
                var part=list[i];
                bool final=(bool?)part?["definite"]==true||done;
                string piece=(string)part?["text"]??"";
                emit(Segment(i+1,piece,final,(long?)part?["end_time"]??0));
                if(!final)lastPreview=i+1;
                if(final&&i==committed){committed++;confirmed.Append(piece);}
            }
        }else if(result?["text"] is JsonValue text&&(committed==0||done)){
            // Some compatible endpoints finish with just the full transcript.
            // Keep committed sentence IDs immutable and never guess an overlap.
            string full=text.ToString();
            if(lastPreview>committed+1||!full.StartsWith(confirmed.ToString(),StringComparison.Ordinal))
                UnconfirmedTail=done;
            else if(full.Length>confirmed.Length||committed==0)
                emit(Segment(committed+1,full[confirmed.Length..],done,(long?)root["audio_info"]?["duration"]??0));
        }
        return done;
    }
}
