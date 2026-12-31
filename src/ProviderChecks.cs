using System.Buffers.Binary;
using System.IO.Compression;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

static class ProviderChecks {
    internal sealed class Mock(CloudVendor vendor,bool reject=false):ScriptSocket {
        readonly Channel<(byte[] bytes,bool end)> replies=Channel.CreateUnbounded<(byte[],bool)>();
        int seq;
        public string ClosingText;
        public bool IgnoreClose;
        public bool FullTextOnly;
        void CloseReply(){
            Finishes++;
            if(IgnoreClose)return;
            if(vendor==CloudVendor.Doubao){
                if(FullTextOnly)Reply(new{result=new{text=ClosingText}},true);
                else if(ClosingText==null)Reply(new{},true);
                else Reply(new{result=new{utterances=new[]{new{text=ClosingText,definite=true}}}},true);
            }else{
                if(ClosingText!=null)Reply(new{type="Results",start=0,duration=1,is_final=true,
                    channel=new{alternatives=new[]{new{transcript=ClosingText}}}});
                Reply(new{type="Metadata"});
            }
        }
        void Reply(object obj,bool last=false){
            var json=JsonSerializer.SerializeToUtf8Bytes(obj);
            if(vendor==CloudVendor.Doubao)json=DoubaoStream.Packet(9,last?-4:2,json);
            int half=json.Length/2;
            replies.Writer.TryWrite((json[..half],false));
            replies.Writer.TryWrite((json[half..],true));
        }
        public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> dst,CancellationToken ct){
            var (bytes,end)=await replies.Reader.ReadAsync(ct);
            bytes.AsSpan().CopyTo(dst.AsSpan());
            return new(bytes.Length,vendor==CloudVendor.Doubao?WebSocketMessageType.Binary:WebSocketMessageType.Text,end);
        }
        public override Task SendAsync(ArraySegment<byte> src,WebSocketMessageType type,bool end,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            var data=src.AsSpan();
            if(vendor==CloudVendor.Doubao){
                int number=BinaryPrimitives.ReadInt32BigEndian(data[4..]);
                if(type!=WebSocketMessageType.Binary||data[0]!=17||Math.Abs(number)!=++seq||
                    BinaryPrimitives.ReadInt32BigEndian(data[8..])!=data.Length-12)throw new Exception("packet");
                if(number==1){
                    if(data[1]!=17||data[2]!=16||JsonNode.Parse(data[12..])?["request"]?["model_name"]?.ToString()!="bigmodel")
                        throw new Exception("config");
                    Starts++;
                    if(reject)replies.Writer.TryWrite((new byte[]{17,240,0,0,0,0,0,1,0,0,0,0},true));
                    else Reply(new{});
                    return Task.CompletedTask;
                }
                if(data[1]!=(number<0?35:33))throw new Exception("sequence");
                Received.AddRange(data[12..].ToArray());
                if(number<0){CloseReply();return Task.CompletedTask;}
                Frames++;
                if(Frames==1)Reply(new{result=new{utterances=new[]{new{text="你好",definite=FullTextOnly}}}});
                if(Frames==2)Reply(new{result=new{utterances=new[]{new{text="你好",definite=true},new{text="世界。",definite=true}}}});
            }else if(type==WebSocketMessageType.Text){
                if(JsonNode.Parse(data)?["type"]?.ToString()!="CloseStream")throw new Exception("close");
                CloseReply();
            }else{
                if(reject)throw new WebSocketException();
                Received.AddRange(data.ToArray());Frames++;
                if(Frames<=3)Reply(new{type="Results",start=Frames==3?1:0,duration=1,is_final=Frames>1,
                    channel=new{alternatives=new[]{new{transcript=Frames==3?"世界。":"你好"}}}});
            }
            return Task.CompletedTask;
        }
    }
    static async Task CheckToggle(Action<bool,string> check){
        foreach(var (provider,protocol) in new[]{(CloudVendor.Doubao,0),(CloudVendor.Deepgram,0),
                (CloudVendor.Custom,1),(CloudVendor.Custom,2)}){
            foreach(var outcome in new[]{"final","empty","cancel","timeout","full","mismatch","repeat"}){
                var wire=protocol==2?CloudVendor.Doubao:provider;
                bool full=outcome is "full" or "mismatch" or "repeat";
                if(full&&wire!=CloudVendor.Doubao)continue;
                var socket=new Mock(wire){ClosingText=outcome switch{
                    "empty"=>"","mismatch"=>"其他内容","repeat"=>"你好",_=>"你好世界"},
                    IgnoreClose=outcome=="timeout",FullTextOnly=full};
                using var s=new Session(new(Mode:RecognitionMode.Cloud,Provider:provider,CustomProtocol:protocol)){started=true};
                var ch=Channel.CreateUnbounded<byte[]>();
                var partial=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var task=s.Dictate(ch.Reader,(text,id,final)=>{
                    s.Receive(s,text,id,final);
                    if(!final||full)partial.TrySetResult();
                },_=>Task.FromResult<WebSocket>(socket),true,false);
                ch.Writer.TryWrite(new byte[3200]);
                await partial.Task.WaitAsync(TimeSpan.FromSeconds(2));
                check(s.pending=="你好"&&s.FinishOnToggle()&&!s.FinishOnToggle()&&s.Finishing,
                    $"{provider}/{protocol} stop capture before {outcome}");
                if(outcome=="cancel")s.Stop(true);
                ch.Writer.Complete();
                await task.WaitAsync(TimeSpan.FromSeconds(4));
                bool success=outcome switch{
                    "final" or "full"=>s.CanWrite(s)&&s.pending=="你好世界"&&s.notice==null,
                    "repeat"=>s.CanWrite(s)&&s.pending=="你好"&&s.notice==null,
                    "cancel"=>!s.CanWrite(s)&&s.pending==null,
                    _=>s.CanWrite(s)&&s.pending=="你好"&&s.notice!=null
                };
                check(success&&socket.Finishes==1&&socket.Received.Count==3200,
                    $"{provider}/{protocol} {outcome} after stop");
            }
        }
        foreach(var opt in new Options[]{new(),new(Mode:RecognitionMode.Api,Provider:CloudVendor.Custom),
            new(Mode:RecognitionMode.Offline,Provider:CloudVendor.Doubao,LocalFinish:false)}){
            using var s=new Session(opt){started=true};
            check(!s.FinishOnToggle(),"other routes keep immediate stop: "+opt.Mode);
        }
    }
    public static async Task<int> Run(){
        var lines=new List<string>();
        void Check(bool pass,string name){if(!pass)throw new Exception(name);lines.Add("PASS "+name);}
        string dir=Path.Combine(Environment.CurrentDirectory,"keys-"+Guid.NewGuid().ToString("N"));
        var ids=Enum.GetValues<CloudVendor>();
        var secrets=ids.ToDictionary(id=>id,id=>Guid.NewGuid().ToString("N"));
        try{
            Directory.CreateDirectory(dir);
            Check(JsonSerializer.Deserialize<Options>("{}").Provider==CloudVendor.Qwen,"legacy configuration");
            Check(new Options(Provider:(CloudVendor)99).Normalize().Mode==RecognitionMode.Offline,"invalid route fails closed");
            Local.SaveKeys(dir,secrets,()=>{});
            foreach(var v in ids){
                Check(Local.ReadKey(v,dir)==secrets[v]&&
                    File.ReadAllBytes(Path.Combine(dir,v.FileId())).AsSpan().IndexOf(Encoding.UTF8.GetBytes(secrets[v]))<0,v+" protected storage");
            }
            try{Local.SaveKeys(dir,new Dictionary<CloudVendor,string>{{CloudVendor.Qwen,null},{CloudVendor.Doubao,"fake-key-for-test"}},()=>throw new IOException());}catch(IOException){}
            Check(ids.All(v=>Local.ReadKey(v,dir)==secrets[v]),"rollback on settings write failure");
            Local.SaveKeys(dir,new Dictionary<CloudVendor,string>{{CloudVendor.Doubao,null}},()=>{});
            Check(!File.Exists(Path.Combine(dir,CloudVendor.Doubao.FileId()))&&Local.ReadKey(CloudVendor.Qwen,dir)==secrets[CloudVendor.Qwen],"independent removal");
            var custom=new Options(Provider:CloudVendor.Custom,CustomProtocol:1,CustomModel:"nova-3",CustomUrl:"wss://asr.example.org/v1/listen");
            var vendor=CloudVendor.Custom;
            Check(custom.ValidEndpoint()&&Connection.Endpoint(custom).Query.Contains("model=nova-3")&&
                Connection.Headers(vendor,"fake",custom)["Authorization"]=="Bearer fake","custom bearer protocol");
            Check(Connection.Headers(vendor,"fake",custom with{CustomProtocol=2})["X-Api-Resource-Id"]=="nova-3"&&
                CloudStream.Create(vendor,new ScriptSocket(),2) is DoubaoStream,"custom binary protocol");
            foreach(var url in new[]{"ws://asr.example.org","wss://user@asr.example.org","wss://asr.example.org?key=hidden","https://asr.example.org","wss://asr.example.org#1"})
                Check(!(custom with{CustomUrl=url}).ValidEndpoint(),"unsafe endpoint rejected");
            Check(!(custom with{CustomModel="a&key=1"}).ValidEndpoint(),"query injection rejected");
            Local.SaveKeys(dir,new Dictionary<CloudVendor,string>{{vendor,secrets[vendor]}},()=>{},custom.Binding());
            Check(Local.ReadKey(vendor,dir,custom.Binding())==secrets[vendor],"read bound credential");
            try{Local.ReadKey(vendor,dir,(custom with{CustomUrl="wss://other.example.org"}).Binding());return 96;}
            catch(CryptographicException){Check(true,"do not reuse secret after URL change");}
            Check(!Updates.Trusted("http://example.org")&&!Updates.Trusted("https://key@example.org")&&
                Updates.Trusted("https://example.org/releases/"),"only trusted HTTPS build source");
            await ReleaseChecks.Run(dir,Check);
            await CheckToggle(Check);
            var old=new ScriptSocket();
            Connection.Return(old,Connection.Generation);
            foreach(var v in new[]{CloudVendor.Doubao,CloudVendor.Deepgram,CloudVendor.Custom}){
                var opt=custom with{Provider=v,WarmIdle=true,SendWords=true,Words="只限本地",CustomProtocol=0};
                Check(!Connection.CanWarm(opt,true,true),v+" no idle preheat");
                var h=Connection.Headers(v,secrets[v],opt);
                Check(h.Values.Count(x=>x.Contains(secrets[v]))==1&&
                   Connection.Endpoint(opt).Host==(v==CloudVendor.Doubao?"openspeech.bytedance.com":v==CloudVendor.Custom?"asr.example.org":"api.deepgram.com")&&
                   !Connection.Endpoint(opt).ToString().Contains(secrets[v]),v+" credential route");
                var pcm=Enumerable.Range(0,3200*3+128).Select(i=>(byte)i).ToArray();
                var ch=Channel.CreateBounded<byte[]>(50);
                foreach(var chunk in pcm.Chunk(640))ch.Writer.TryWrite(chunk);
                ch.Writer.Complete();
                var mock=new Mock(v);var output=new List<string>();
                using var s=new Session(opt);
                await s.Transport(ch.Reader,output.Add,_=>Task.FromResult<WebSocket>(mock)).WaitAsync(TimeSpan.FromSeconds(4));
                Check(mock.Received.SequenceEqual(pcm)&&mock.Finishes==1&&!s.reused,v+" ordered audio and close");
                Check(output[0]=="你好"&&output[^1]=="你好世界"&&s.usage==null&&s.Report().Provider==v,v+" partial final and billing isolation");
                var denial=new Mock(v,true);int calls=0;
                using var bad=new Session(opt);
                var denied=Channel.CreateUnbounded<byte[]>();denied.Writer.TryWrite(pcm);denied.Writer.Complete();
                try{await bad.Transport(denied.Reader,_=>{},_=>{calls++;return Task.FromResult<WebSocket>(denial);}).WaitAsync(TimeSpan.FromSeconds(3));}
                catch(ProviderFailure){}catch(WebSocketException){}
                Check(calls==1&&denial.Received.Count==0&&denial.Finishes==0,v+" no replay after rejection");
                var pipe=Channel.CreateUnbounded<byte[]>();
                var next=new Mock(v);using var active=new Session(opt);
                var seen=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                int count=0;
                var run=active.Transport(pipe.Reader,_=>{count++;seen.TrySetResult();},_=>Task.FromResult<WebSocket>(next));
                pipe.Writer.TryWrite(new byte[3200]);await seen.Task.WaitAsync(TimeSpan.FromSeconds(3));
                active.Stop(true);pipe.Writer.TryWrite(new byte[3200]);pipe.Writer.Complete();
                try{await run.WaitAsync(TimeSpan.FromSeconds(3));}catch(OperationCanceledException){}
                Check(count==1&&next.Received.Count==3200&&!active.CanWrite(active),v+" hard stop");
            }
            Check(Connection.Take(Connection.Generation)==old,"Qwen socket remained isolated");
            old.Dispose();
            using var zipped=new MemoryStream();
            using(var gzip=new GZipStream(zipped,CompressionMode.Compress,true))gzip.Write("{}"u8);
            var frame=DoubaoStream.Packet(9,-1,zipped.ToArray());frame[2]=17;
            Check(DoubaoStream.Decode(frame).done,"gzip last response");
            try{DoubaoStream.Decode(frame.AsSpan(0,8));return 93;}catch(InvalidDataException){Check(true,"reject truncated packet");}
            return 0;
        }catch(Exception e){lines.Add("FAIL "+e.GetType().Name+" "+e.StackTrace?.Split('\n')[0]);return 94;}
        finally{
            Connection.Invalidate();
            foreach(var v in ids)File.Delete(Path.Combine(dir,v.FileId()));
            Directory.Delete(dir);
            File.WriteAllLines("provider-results.txt",lines);
        }
    }
}
