using System.Net.Http;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading.Channels;

enum ApiStage { Idle, Uploading, Waiting }
sealed partial class Session {
    internal volatile ApiStage apiStage;
    internal volatile int apiIssue;
    internal volatile CancellationTokenSource pendingPost;
    internal void CancelPreviousPost(){
        // Do not run HTTP cancellation callbacks inside the keyboard hook.
        try{pendingPost?.CancelAfter(0);}catch(ObjectDisposedException){}
    }
}

static class LocalServerClient {
    // Limit both memory and the number of unsubmitted, potentially billable requests.
    const int MaxPendingBytes=24*32000, MaxPendingCount=32;
    internal static int Issue(Exception error)=>error switch{
        CryptographicException or HttpRequestException{StatusCode:HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden}=>14,
        HttpRequestException{StatusCode:HttpStatusCode.TooManyRequests}=>15,
        HttpRequestException{StatusCode:null}=>16,
        OperationCanceledException or TimeoutException or HttpRequestException{StatusCode:HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout}=>17,
        InvalidDataException or System.Text.Json.JsonException=>19,
        ApiBacklog=>21,
        _=>18
    };
    public static Task Run(Session s,ChannelReader<byte[]> input,Action<string> emit,HttpMessageHandler test=null){
        Action<string,int,bool> sink=emit==null?null:(text,_,_)=>emit(text);
        return Run(s,input,sink,test);
    }
    public static async Task Run(Session s,ChannelReader<byte[]> input,Action<string,int,bool> emit,HttpMessageHandler test=null){
        try{await Process(s,input,emit,test);}
        catch(Exception error)when(s.cfg.PublicApi()&&s.CanWrite(s)&&error is not MicFailure){
            s.apiIssue=Issue(error);
            throw;
        }
    }
    static async Task Process(Session s,ChannelReader<byte[]> input,Action<string,int,bool> emit,HttpMessageHandler test){
        var cfg=s.cfg;
        LocalEndpoint.Validate(cfg);
        string key=test==null?LocalEndpoint.Read(cfg):null;
        using var http=new HttpClient(test??new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){
            Timeout=Timeout.InfiniteTimeSpan,MaxResponseContentBufferSize=65536};
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(s.mic.Token,s.cancel.Token);
        var ct=stop.Token;
        var pending=cfg.PublicApi()?Channel.CreateBounded<(byte[] wav,int message)>(new BoundedChannelOptions(MaxPendingCount){
            SingleReader=true,SingleWriter=true,FullMode=BoundedChannelFullMode.Wait
        }):null;
        int pendingBytes=0;
        var stream=new StreamText(cfg){Command=s.Command};
        var audio=new byte[32000*12];
        int id=0,used=0,voice=0,next=25600,message=0;
        string prior="";
        // One sender owns all transcript state. It never retries a paid request,
        // submits a preview to the public API, or emits a result after cancellation.
        async Task Send(byte[] wav,bool final,int turn){
            string text;
            try{
                ct.ThrowIfCancellationRequested();
                if(!s.CanWrite(s)||!s.IsCurrentMessage(turn))return;
                if(s.outputMessage!=turn){
                    prior="";id=0;
                    stream=new StreamText(s.cfg){Command=s.Command};
                    s.outputMessage=turn;
                }
                using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(15000);
                var token=limit.Token;
                s.pendingPost=limit;
                if(!s.IsCurrentMessage(turn))return;
                if(pending!=null){
                    s.apiStage=ApiStage.Uploading;
                    s.cloudMs+=(wav.Length-44)/32;
                }
                void Uploaded(){if(!token.IsCancellationRequested)s.apiStage=ApiStage.Waiting;}
                text=await LocalEndpoint.Request(http,cfg,key,wav,token,pending==null?null:Uploaded).WaitAsync(token);
            }catch(Exception error)when(!s.IsCurrentMessage(turn)&&!ct.IsCancellationRequested&&
                error is OperationCanceledException or HttpRequestException or IOException or InvalidDataException or System.Text.Json.JsonException or TimeoutException){
                // A discarded request (including a late failure) cannot end a new message.
                return;
            }finally{
                s.pendingPost=null;
                Array.Clear(wav);
                s.apiStage=ApiStage.Idle;
            }
            ct.ThrowIfCancellationRequested();
            if(!s.CanWrite(s)||!s.IsCurrentMessage(turn))return;
            if(pending!=null){
                s.apiIssue=text.Length==0?20:0;
                s.providerFailed=text.Length==0;
                if(text.Length==0)s.Notice("公网 API 未返回文字，请检查模型和语言。");
            }else if(s.localReady==0)s.localReady=Math.Max(1,s.clock.ElapsedMilliseconds);
            if(text.Length==0&&final)text=prior;
            if(text.Length>0){
                prior=text;
                var result=stream.Update(new JsonObject{["sentence_id"]=id,["text"]=text,["sentence_end"]=final});
                if(!string.IsNullOrEmpty(result)&&s.CanWrite(s)){
                    if(s.heard==0)s.heard=Math.Max(1,s.clock.ElapsedMilliseconds);
                    emit(result,id,final);
                }
            }
            if(final){id++;prior="";}
        }
        async ValueTask Segment(bool final){
            if(voice==0||!s.CanWrite(s))return;
            var wav=LocalEndpoint.Wave(audio.AsSpan(0,used));
            if(pending==null)await Send(wav,final,message);
            else if(Interlocked.Add(ref pendingBytes,wav.Length-44)>MaxPendingBytes||!pending.Writer.TryWrite((wav,message))){
                Array.Clear(wav);
                throw new ApiBacklog();
            }
            next=used+32000;
            if(final){used=voice=0;next=25600;}
        }
        async Task CaptureSegments(){
            await foreach(var frame in input.ReadAllAsync(ct)){
                ct.ThrowIfCancellationRequested();
                if(!s.CanWrite(s))break;
                if(ReferenceEquals(frame,Session.MessageBreak)){
                    Array.Clear(audio,0,used);used=voice=0;next=25600;message++;
                    continue;
                }
                if(!s.IsCurrentMessage(message))continue;
                if(frame.Length>audio.Length-used)await Segment(true);
                frame.CopyTo(audio,used);used+=frame.Length;
                long energy=0;
                for(int i=0;i+1<frame.Length;i+=2){long v=BitConverter.ToInt16(frame,i);energy+=v*v;}
                if(energy>frame.Length*7200L)voice=used;
                if(voice==0){
                    if(used>6400){Buffer.BlockCopy(audio,used-6400,audio,0,6400);used=6400;}
                    continue;
                }
                if(used-voice>=cfg.Silence*32||used>=audio.Length)await Segment(true);
                // Public APIs may charge per request. Never upload overlapping previews.
                else if(pending==null&&used>=next&&!input.TryPeek(out _)&&used-voice<3200)await Segment(false);
            }
            if(!ct.IsCancellationRequested)await Segment(true);
            pending?.Writer.TryComplete();
        }
        async Task Drain(){
            await foreach(var (wav,turn) in pending.Reader.ReadAllAsync(ct)){
                Interlocked.Add(ref pendingBytes,44-wav.Length);
                await Send(wav,true,turn);
            }
        }
        try{
            if(pending==null){await CaptureSegments();return;}
            // A slow HTTP response must never stop the 20 ms microphone reader.
            var sender=Drain();
            var capture=CaptureSegments();
            try{
                await await Task.WhenAny(sender,capture);
                await Task.WhenAll(sender,capture);
            }catch{
                stop.Cancel();
                try{await Task.WhenAll(sender,capture);}catch{}
                throw;
            }
        }finally{
            Array.Clear(audio);
            if(pending!=null)while(pending.Reader.TryRead(out var rest))Array.Clear(rest.wav);
        }
    }
}
