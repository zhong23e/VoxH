using System.Net;
using System.Net.Http;
using System.Threading.Channels;

// Synthetic PCM and in-process HTTP only. No saved settings, keys, device or network.
static class ApiQueueChecks {
    static readonly Options api=new(Mode:RecognitionMode.Api,ApiUrl:"https://example.invalid/v1",Silence:500);
    static readonly byte[] speech=Enumerable.Repeat((byte)8,640).ToArray(),quiet=new byte[640];
    sealed class Fake(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
            Calls++;
            return send(req,ct);
        }
    }
    static HttpResponseMessage Reply(string json)=>new(HttpStatusCode.OK){Content=new StringContent(json)};
    static void Phrase(Channel<byte[]> audio){
        audio.Writer.TryWrite(speech);
        for(int i=0;i<25;i++)audio.Writer.TryWrite(quiet);
    }
    public static async Task Run(Action<bool,string> check,bool soak){
        using(var s=new Session(api)){
            var audio=Channel.CreateBounded<byte[]>(720);
            var sent=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var ids=new List<int>();
            int count=0;
            var handler=new Fake(async (req,ct)=>{
                if(++count==1){
                    if(s.apiStage!=ApiStage.Uploading)throw new InvalidOperationException();
                    await req.Content.CopyToAsync(Stream.Null,ct);
                    sent.TrySetResult();
                    await release.Task.WaitAsync(ct);
                }
                return Reply("""{"text":"语音测试"}""");
            });
            var run=LocalServerClient.Run(s,audio.Reader,(_,id,final)=>{if(final)ids.Add(id);},handler);
            Phrase(audio);
            await sent.Task.WaitAsync(TimeSpan.FromSeconds(2));
            check(s.apiStage==ApiStage.Waiting,"API shows upload then pending response");
            // More than the real 14.4 second mic queue while the first POST is blocked.
            using var cap=new CancellationTokenSource(2000);
            for(int i=0;i<800;i++)await audio.Writer.WriteAsync(speech,cap.Token);
            audio.Writer.Complete();
            await audio.Reader.Completion.WaitAsync(cap.Token);
            check(handler.Calls==1&&!run.IsCompleted,"API continues draining capture while waiting");
            release.SetResult();
            await run.WaitAsync(TimeSpan.FromSeconds(2));
            check(handler.Calls==3&&ids.SequenceEqual([0,1,2])&&s.cloudMs==16520&&s.apiStage==ApiStage.Idle,
                "API bounded chunks and unsent tail uploaded once in order");
        }
        foreach(string outcome in new[]{"success","failure","cancel"}){
            using var s=new Session(api);
            var audio=Channel.CreateUnbounded<byte[]>();
            var sent=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var writes=new List<string>();
            int calls=0;
            var handler=new Fake(async (_,ct)=>{
                if(++calls==1){
                    sent.TrySetResult();await release.Task.WaitAsync(ct);
                    if(outcome=="failure")throw new HttpRequestException();
                    return Reply("""{"text":"旧回复"}""");
                }
                return Reply("""{"text":"下一条"}""");
            });
            var run=LocalServerClient.Run(s,audio.Reader,text=>writes.Add(text),handler);
            Phrase(audio);await sent.Task.WaitAsync(TimeSpan.FromSeconds(2));
            Phrase(audio);
            s.inputMessage++;
            if(outcome=="cancel")s.CancelPreviousPost();
            audio.Writer.TryWrite(Session.MessageBreak);Phrase(audio);
            audio.Writer.Complete();
            if(outcome!="cancel")release.SetResult();
            await run.WaitAsync(TimeSpan.FromSeconds(3));
            check(calls==2&&writes.SequenceEqual(["下一条"])&&s.outputMessage==1,
                "Enter discards stale API "+outcome+" and unsent previous segments");
        }
        foreach(bool overload in new[]{false,true}){
            using var s=new Session(api);
            var audio=Channel.CreateUnbounded<byte[]>();
            var held=new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            var start=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var handler=new Fake((req,ct)=>{start.SetResult();return held.Task;}); // ignores cancellation
            int writes=0;
            var run=LocalServerClient.Run(s,audio.Reader,_=>writes++,handler);
            Phrase(audio);
            await start.Task.WaitAsync(TimeSpan.FromSeconds(2));
            for(int i=0;i<(overload?33:2);i++)Phrase(audio);
            if(!overload)s.Stop(false);
            try{await run.WaitAsync(TimeSpan.FromSeconds(2));throw new InvalidDataException();}
            catch(OperationCanceledException)when(!overload){}
            catch(ApiBacklog)when(overload){}
            finally{held.SetResult(Reply("""{"text":"迟到"}"""));audio.Writer.TryComplete();}
            check(handler.Calls==1&&writes==0&&s.apiIssue==(overload?21:0)&&s.apiStage==ApiStage.Idle,
                overload?"API queue limit reports backlog without retry":"API cancel discards pending segments and late response");
        }
        foreach(var (expected,status) in new[]{(14,401),(14,403),(15,429),(16,0),(17,504),(18,404),(19,200),(20,200)}){
            using var s=new Session(api);
            var audio=Channel.CreateUnbounded<byte[]>();
            Phrase(audio);
            audio.Writer.Complete();
            var handler=new Fake((req,ct)=>Task.FromResult(status switch{
                0=>throw new HttpRequestException(),
                200=>Reply(expected==20?"""{"text":"   "}""":"{}"),
                _=>new HttpResponseMessage((HttpStatusCode)status)
            }));
            try{await LocalServerClient.Run(s,audio.Reader,_=>throw new Exception("unexpected API transcript"),handler);}
            catch(Exception ex)when(ex is HttpRequestException or InvalidDataException){}
            check(handler.Calls==1&&s.apiIssue==expected&&(expected!=20||s.notice!=null),"API diagnosis "+expected+" HTTP "+status);
        }
        if(soak)foreach(int seconds in new[]{2,8,16}){
            using var s=new Session(api);
            var audio=Channel.CreateUnbounded<byte[]>();
            Phrase(audio);
            audio.Writer.Complete();
            int writes=0;
            var handler=new Fake(async (req,ct)=>{
                await Task.Delay(TimeSpan.FromSeconds(seconds),ct);
                return Reply("""{"text":"测试"}""");
            });
            try{await LocalServerClient.Run(s,audio.Reader,_=>writes++,handler);}
            catch(OperationCanceledException)when(seconds==16){}
            check(handler.Calls==1&&writes==(seconds==16?0:1)&&s.apiIssue==(seconds==16?17:0),"API slow response "+seconds+"s");
        }
    }
}
