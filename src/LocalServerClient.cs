using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Channels;

static class LocalServerClient {
    // Short overlapping previews of the same utterance, one request at a time.
    // No file on disk, no proxy or redirection, no retry on a cloud route.
    public static Task Run(Session s,ChannelReader<byte[]> input,Action<string> emit,HttpMessageHandler test=null){
        Action<string,int,bool> sink=emit==null?null:(text,_,_)=>emit(text);
        return Run(s,input,sink,test);
    }
    public static async Task Run(Session s,ChannelReader<byte[]> input,Action<string,int,bool> emit,HttpMessageHandler test=null){
        var cfg=s.cfg;
        LocalEndpoint.Validate(cfg);
        string key=test==null?LocalEndpoint.Read(cfg):null;
        using var http=new HttpClient(test??new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){
            Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=65536};
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(s.mic.Token,s.cancel.Token);
        var ct=stop.Token;
        var stream=new StreamText(cfg){Command=s.Command};
        var audio=new byte[32000*12];
        int id=0,used=0,voice=0,next=25600;
        string prior="";
        async Task Send(bool final){
            if(voice==0)return;
            var wav=LocalEndpoint.Wave(audio.AsSpan(0,used));
            string text;
            if(cfg.PublicApi())s.cloudMs+=used/32;
            try{text=await LocalEndpoint.Request(http,cfg,key,wav,ct);}finally{Array.Clear(wav);}
            ct.ThrowIfCancellationRequested();
            if(!cfg.PublicApi()&&s.localReady==0)s.localReady=Math.Max(1,s.clock.ElapsedMilliseconds);
            if(text.Length==0&&final)text=prior;
            if(text.Length>0){
                prior=text;
                var result=stream.Update(new JsonObject{["sentence_id"]=id,["text"]=text,["sentence_end"]=final});
                if(!string.IsNullOrEmpty(result)&&s.CanWrite(s)){
                    if(s.heard==0)s.heard=Math.Max(1,s.clock.ElapsedMilliseconds);
                    emit(result,id,final);
                }
            }
            next=used+32000;
            if(final){id++;used=voice=0;next=25600;prior="";}
        }
        try{
            await foreach(var frame in input.ReadAllAsync(ct)){
                ct.ThrowIfCancellationRequested();
                if(frame.Length>audio.Length-used)await Send(true);
                frame.CopyTo(audio,used);used+=frame.Length;
                long energy=0;
                for(int i=0;i+1<frame.Length;i+=2){long v=BitConverter.ToInt16(frame,i);energy+=v*v;}
                if(energy>frame.Length*7200L)voice=used;
                if(voice==0){
                    if(used>6400){Buffer.BlockCopy(audio,used-6400,audio,0,6400);used=6400;}
                    continue;
                }
                if(used-voice>=cfg.Silence*32||used>=audio.Length)await Send(true);
                // Public APIs may charge per request. Never upload overlapping previews.
                else if(!cfg.PublicApi()&&used>=next&&!input.TryPeek(out _)&&used-voice<3200)await Send(false);
            }
            if(!ct.IsCancellationRequested)await Send(true);
        }finally{Array.Clear(audio);}
    }
}
