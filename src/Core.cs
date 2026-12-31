using System.Diagnostics;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

sealed class ProviderFailure(string message):Exception(message);
sealed class SpeechResponseFailure(Exception cause):IOException("Invalid speech response",cause);

sealed partial class Session:IDisposable {
    public readonly CancellationTokenSource mic=new(),cancel=new();
    internal readonly CancellationTokenSource finishCapture=new();
    public bool Finishing=>finishCapture.IsCancellationRequested&&!discard;
    bool StreamAdapter=>cfg.UsesCloudAccounts()&&!offline&&
        cfg.Provider is CloudVendor.Deepgram or CloudVendor.Doubao or CloudVendor.Custom;
    internal long finishStarted;
    internal int finishBudget;
    internal bool FinishOnToggle(){
        if(cfg.PublicApi())return cfg.ApiFinish&&BeginFinish(3000);
        if(cfg.UseServer())return false;
        if(offline||cfg.Mode==RecognitionMode.Offline)return cfg.LocalFinish&&BeginFinish(800);
        return StreamAdapter&&BeginFinish(3000);
    }
    internal bool Finish()=>cfg.FinishKey&&BeginFinish(3000);
    bool BeginFinish(int budget){
        if(!started||!CanWrite(this)||Finishing||choosing!=null)return false;
        // Release the mic now, keeping only this session's guarded output open.
        finishStarted=Math.Max(1,clock.ElapsedMilliseconds);
        finishBudget=budget;
        cancel.CancelAfter(budget);
        finishCapture.Cancel();
        return true;
    }
    public readonly Stopwatch clock=Stopwatch.StartNew();
    public Options cfg;
    public Options routing;
    public readonly List<Options> rejected=new();
    public Handoff handoff;
    public readonly Meter meter=new();
    public readonly EditBoundary edit=new();
    public readonly DeletionFence deleted=new();
    // Used by the UI and deterministic input playback. Return only a proposed
    // change. Actual keystrokes still require current focus and tail checks.
    internal (string text,int erase,string add)? PlanOutput(Session owner,long now){
        if(!CanWrite(owner)||now<edit.RequireFreshAfter||pending==null||shown==pending)return null;
        var proposal=revision.Candidate(pending,now,AtPause);
        if(proposal==shown||revision.HoldRewrite(shown,proposal,now))return null;
        shown=deleted.Advance(shown,proposal,Volatile.Read(ref meter.LastVoice),now);
        // Protect() sealed the manual prefix. Only later voice output is editable.
        var (erase,add)=edit.Plan(shown,proposal);
        if(erase>0&&add.Length>0&&erase<=edit.Editable&&erase<=160){
            // A rewrite before the protected boundary can leave the whole editable suffix intact.
            (erase,add)=StreamText.Diff(OwnSuffix(erase),add);
        }
        if(revision.Wait(erase,now))return null;
        if(erase==0&&add.Length==0){shown=proposal;return null;}
        return (proposal,erase,add);
    }
    internal void Wrote(string proposal,int erase,string add,long now){
        if(written==0)written=Math.Max(1,clock.ElapsedMilliseconds);
        if(expectedOffset>=0)expectedOffset+=add.Length-erase;
        revision.Applied(erase,now);edit.Applied(erase,add);shown=proposal;
        delivered+=System.Globalization.StringInfo.ParseCombiningCharacters(add).Length-erase;
    }
    public void BeforeKey(int key,bool navigate){
        if(navigate&&key is 86 or 88 or 89 or 90 or 45)edit.ExternalEdit(Environment.TickCount64);
        if(key==8&&!navigate&&target is {Selected:false,Composing:false})
            deleted.Mark(OwnSuffix(16),Volatile.Read(ref meter.LastVoice),Environment.TickCount64);
        else if(navigate||key==8)deleted.Clear();
        else deleted.Typed();
    }
    public nint window,focus;
    public readonly RevisionControl revision=new();
    public readonly long sequence=Interlocked.Increment(ref nextSequence);
    static long nextSequence;
    public bool blocked,matching;
    public void Protect(int pause=0){
        edit.Freeze(pause);
        revision.Protect(shown);
        if(written==0&&pending!=null)blocked=true;
    }
    public string shown="",pending;
    public bool collectHistory;
    public string historyText;
    // The UI thread owns pending and shown. Seal it synchronously on key-down,
    // before scheduling any device, network or window cleanup.
    public void CloseOutput(bool allowUndo=false,bool settle=false){
        if(settle)sendEnd=true;
        discard=true;
        if(!stopped)keepUndo=allowUndo&&started;
        stopped=true;
        DiscardHeldAudio();pending=null;
    }
    public bool CanWrite(Session owner)=>owner==this&&!stopped&&!discard&&!mic.IsCancellationRequested&&!cancel.IsCancellationRequested;
    public bool Receive(Session owner,string text,int sentence=0,bool final=false){
        if(!CanWrite(owner))return false;
        bool newSentence=!revision.SameSentence(sentence);
        if(newSentence)deleted.Clear();
        if(text!=pending||final||newSentence)revision.Accept(text,shown,sentence,final,Environment.TickCount64,cfg.Stable);
        if(collectHistory&&(text.Length>0||final))historyText=text.Length==0?null:text;
        pending=text;return true;
    }
    public bool stopped,checking,verify,started;
    public EditorTarget target,replacement;
    public long movedAt;
    // Capture signals the UI only after the device has accepted its buffers and started.
    public Action CaptureReady;
    public Action<VoiceAction,string> Command;
    int notified;
    public void OnCaptureStarted(long elapsed){
        if(Interlocked.Exchange(ref notified,1)!=0||mic.IsCancellationRequested)return;
        Volatile.Write(ref meter.Opened,Math.Max(1,elapsed));
        CaptureReady?.Invoke();
    }
    internal bool CanCue=>started&&!stopped&&!mic.IsCancellationRequested&&Volatile.Read(ref meter.Opened)>0;
    public bool startSound;
    public long nextCheck,focusMs,connected,ready,heard,written;
    public int checkVersion,selectionMiss;
    public long missingSince;
    public bool requireSameEditor;
    public bool retried,reused,attemptedCloud;
    public volatile bool offline,muted,changingMic;
    public string notice;
    public long localReady,cloudMs,switchedAt;
    public int workerId,reopens;
    internal CapturePath capturePath;
    internal volatile CaptureMode activeDistance;
    public bool keepUndo {get;private set;}
    public string learningAnchor;
    public long correctionAt;
    public int backspaces;
    public string OwnSuffix(int limit){
        int count=edit.Editable;
        if(count==0||shown.Length==0)return "";
        var starts=System.Globalization.StringInfo.ParseCombiningCharacters(shown);
        int n=Math.Min(count,starts.Length);
        return shown[starts[^Math.Min(n,limit)]..];
    }
    long progress;
    internal bool IsQuiet(long now)=>IsQuiet(now,cfg.QuietSeconds);
    internal bool IsQuiet(long now,int seconds)=>seconds>0&&now-Math.Max(meter.Opened,Math.Max(Volatile.Read(ref meter.LastVoice),Volatile.Read(ref progress)))>=seconds*1000L;
    void WarnIncompleteTail(){tailWarning=true;Notice(Language.English?
        "The service did not confirm the last words. Check the end of your text.":
        "服务未确认最后几个字，请核对句尾。");}
    public void Notice(string message)=>Interlocked.Exchange(ref notice,message);
    public int delivered,expectedOffset=-1;
    public Usage usage;
    public long lastChecked,lastTyped,focusGap;
    internal bool AtPause=>meter.LastVoice>0&&clock.ElapsedMilliseconds-Volatile.Read(ref meter.LastVoice)>=135;
    internal long commitHint;
    int quietChecks;
    internal void HintCommit(long now){commitHint=now;quietChecks=0;}
    internal void ResetImeHint(){commitHint=0;quietChecks=0;}
    // Only an explicit commit gesture plus two separate fresh, quiet checks may
    // retire a stale UIA range. Active IMM or selected text always takes priority.
    internal bool RetireIme(EditorTarget next,bool imm,long now){
        if(commitHint==0||now-commitHint<320||imm||next==null||next.Selected||
           !next.Composing||target?.SameAs(next)!=true||target.Selected||!target.Composing||
           !next.Caret.IsEmpty&&!target.Caret.IsEmpty&&next.Caret!=target.Caret){
           quietChecks=0;return false;
        }
        if(++quietChecks<2)return false;
        lastTyped=0;ResetImeHint();return true;
    }
    // A fresh keystroke can start a composition. After that, only the same
    // bound field can extend it. An unrelated stale snapshot must expire.
    public bool WaitForIme(EditorTarget t)=>t?.WaitForIme(lastTyped)==true||
        (lastTyped>0&&t?.Composing==true&&target?.Composing==true&&target.SameAs(t));
    volatile bool discard;
    volatile Exception micError;
    readonly int version=Connection.Generation;
    public Session(Options options=null){routing=options??Local.Current;cfg=Profiles.Primary(routing);activeDistance=cfg.MicMode;}
    public void FailMic(Exception e){micError=e;cancel.Cancel();}
    volatile bool sendEnd;
    Task stopCallbacks=Task.CompletedTask;
    public void Stop(bool settle,bool fromUi=false) {
        // No transcript survives a stop. Only usage and socket reuse may finish.
        sendEnd=settle&&!offline&&Volatile.Read(ref ready)>0&&!cancel.IsCancellationRequested;
        CloseOutput();
        // The keyboard hook shares the UI thread. Signal the tokens immediately
        // but let the worker job and device callbacks finish off that thread.
        if(fromUi&&started){
            var stoppedMic=mic.CancelAsync();
            if(sendEnd){cancel.CancelAfter(2200);stopCallbacks=stoppedMic;}
            else stopCallbacks=Task.WhenAll(stoppedMic,cancel.CancelAsync());
        }else{
            mic.Cancel();
            if(sendEnd)cancel.CancelAfter(2200);
            else cancel.Cancel();
        }
    }
    public bool providerFailed;
    public Sample Report()=>new(focusMs,meter.Opened,connected,ready,heard,written,meter.Speech,
        meter.Bytes/32,Math.Max(0,delivered),usage,retried,reused,attemptedCloud,offline,localReady,cloudMs,reopens,sequence,blocked,revision.Corrections,cfg.Streaming,cfg.Provider,providerFailed,handoff,rejected.Count,capturePath,cfg.UseServer(),partNumber+1);
    public void Dispose(){DiscardHeldAudio();ReleasePreparedLocal();mic.Dispose();cancel.Dispose();finishCapture.Dispose();}
    // A zero-length control frame is ordered with real audio, never sent to a
    // provider. A result must match both at delivery and after the UI queue.
    internal static readonly byte[] MessageBreak=new byte[0];
    internal volatile int inputMessage,outputMessage;
    internal bool enterHeld;
    internal bool IsCurrentMessage(int number)=>number==inputMessage;
    internal bool NextMessage(){
        var writer=pipe?.Writer;
        if(!started||Finishing||!CanWrite(this)||writer==null)return false;
        inputMessage++;
        CancelPreviousPost();
        if(!writer.TryWrite(MessageBreak))return false;
        edit.ExternalEdit(Environment.TickCount64);
        pending=null;shown="";expectedOffset=-1;
        historyText=null;deleted.Clear();revision.NextMessage();
        return true;
    }
    Channel<byte[]> pipe;
    Task capture;
    internal nint earlyHandle;
    int[] earlyId;
    internal bool AcceptsTarget(nint handle,EditorTarget editor)=>earlyId==null||
        handle==earlyHandle&&editor!=null&&!editor.Fallback&&earlyId.AsSpan().SequenceEqual(editor.Id);
    internal void BeginInput(nint handle=0,int[] id=null,Action<ChannelWriter<byte[]>,Session> source=null) {
        if(capture!=null||!CanWrite(this))return;
        earlyHandle=handle;earlyId=id;
        pipe=Channel.CreateBounded<byte[]>(new BoundedChannelOptions(720){
            SingleReader=true,SingleWriter=false,FullMode=BoundedChannelFullMode.Wait
        });
        // The microphone follows explicit stops and inactivity. Only cloud tasks rotate.
        source??=Audio.Capture;
        capture=Task.Factory.StartNew(()=>source(pipe.Writer,this),CancellationToken.None,
            TaskCreationOptions.LongRunning,TaskScheduler.Default);
    }
    internal async Task EndInput(){
        await stopCallbacks.ConfigureAwait(false);
        if(capture==null)return;
        if(!Finishing)mic.Cancel();
        await capture.ConfigureAwait(false);
        while(pipe.Reader.TryRead(out var block))Array.Clear(block);
        capture=null;pipe=null;
    }
    // The caller owns EndInput in its finally block, *after* detaching the UI.
    // A microphone driver's Stop/Release can outlive the recognition task.
    internal async Task RunTransport(Action<string,int,bool> emit) {
        BeginInput();
        if(micError!=null)throw micError;
        if(capture==null||!CanWrite(this))return;
        try {
            // No transport consumes a buffered frame before the editor is confirmed.
            await Task.Run(()=>Dictate(pipe.Reader,emit,ct=>Connection.Connect(cfg,ct),Profiles.Has(cfg),Connection.OfflineLikely)).ConfigureAwait(false);
        }catch when(micError!=null){throw micError;}
    }
    internal Task Dictate(ChannelReader<byte[]> input,Action<string> emit,Func<CancellationToken,Task<WebSocket>> connect,bool hasKey,bool unavailable) {
        Action<string,int,bool> sink=emit==null?null:(text,_,_)=>emit(text);
        return Dictate(input,sink,connect,hasKey,unavailable);
    }
    internal async Task Dictate(ChannelReader<byte[]> input,Action<string,int,bool> emit,Func<CancellationToken,Task<WebSocket>> connect,bool hasKey,bool unavailable) {
        if(cfg.UseServer()){
            offline=!cfg.PublicApi();
            attemptedCloud=cfg.PublicApi();
            try{await LocalServerClient.Run(this,input,emit);}
            catch(OperationCanceledException)when(mic.IsCancellationRequested||cancel.IsCancellationRequested){}
            catch(Exception error){throw new LocalFailure(LocalEndpoint.Failure(error,cfg.PublicApi()));}
            return;
        }
        bool fallback=cfg.Mode==RecognitionMode.Auto&&Local.Available();
        bool direct=cfg.Mode==RecognitionMode.Offline||fallback&&(!hasKey||unavailable);
        if(direct){
            if(cfg.Mode!=RecognitionMode.Offline)handoff=!hasKey?Handoff.NoKey:Handoff.Unavailable;
            await LocalRecognition.Run(this,input,null,emit);
            return;
        }
        if(!hasKey)throw new ProviderFailure("请在设置里填写"+cfg.Provider.Label()+"密钥，或选择离线模式。");
        using var replay=fallback?new RecoveryAudio(cfg):null;
        attemptedCloud=true;
        try{
            await Continuous(input,emit,connect,replay);
        }
        catch(Exception e)when(Finishing&&StreamAdapter&&finishingPart&&progress>0&&CanWrite(this)&&
            e is OperationCanceledException or TimeoutException or WebSocketException or IOException){
            // The last preview is still queued on the UI thread. Let it pass the normal
            // focus and edit checks instead of losing it while starting a new worker.
            providerFailed=true;
            cloudIssue=FailureCode(e);
            WarnIncompleteTail();
        }
        catch(Exception e)when(fallback&&!discard&&!cancel.IsCancellationRequested&&!mic.IsCancellationRequested&&
            e is ProviderFailure or InvalidDataException or WebSocketException or HttpRequestException or IOException or TimeoutException or
                 OperationCanceledException or System.Security.Cryptography.CryptographicException) {
            if(e is not (ProviderFailure or System.Security.Cryptography.CryptographicException))
                Connection.NetworkFailure(version);
            providerFailed=true;
            cloudIssue=FailureCode(e);
            switchedAt=clock.ElapsedMilliseconds;
            if(handoff==Handoff.None)handoff=e switch{
                ProviderFailure or System.Security.Cryptography.CryptographicException=>Handoff.Account,
                TimeoutException or OperationCanceledException=>Handoff.Timeout,
                _=>Handoff.Interrupted
            };
            if(e is ProviderFailure or System.Security.Cryptography.CryptographicException) {
                if(Connection.AccountNotice())Notice(cfg.Provider.Label()+"暂不可用，已切到离线听写。请检查余额、密钥或限流状态。");
            }
            // The previous send and receive loops have ended. Only this reader now
            // consumes microphone data. No audio is replayed to a remote service.
            // A cloud failure while acknowledging Enter must not replay the
            // previous message into the next local stream.
            if(messageRotation){AdvanceMessage(replay);}
            await LocalRecognition.Run(this,input,replay,emit);
        }
    }
    // The primary keeps its configured connection time. All other accounts share
    // a bounded extension so the microphone queue never grows by N timeouts.
    internal static int Budget(int primary)=>primary+Math.Min(primary,1800);
    internal static int Slice(int remaining,int routes,int primary)=>
        remaining<=0?0:Math.Min(Math.Min(primary,remaining),Math.Max(500,remaining/Math.Max(1,routes)));
    internal Task RunChain(ChannelReader<byte[]> input,Action<string> emit,Func<CancellationToken,Task<WebSocket>> connect,RecoveryAudio replay,Func<Options,bool> exists=null){
        Action<string,int,bool> sink=emit==null?null:(text,_,_)=>emit(text);
        return RunChain(input,sink,connect,replay,exists);
    }
    internal async Task RunChain(ChannelReader<byte[]> input,Action<string,int,bool> emit,Func<CancellationToken,Task<WebSocket>> connect,RecoveryAudio replay,Func<Options,bool> exists=null){
        var next=Profiles.Chain(routing).Skip(1).Where(exists??Profiles.Has).ToArray();
        var deadline=next.Length==0?0:clock.ElapsedMilliseconds+Budget(cfg.FailoverMs);
        for(int i=0;;i++){
            if(discard||mic.IsCancellationRequested)throw new OperationCanceledException();
            int slice=i==0?0:Slice((int)(deadline-clock.ElapsedMilliseconds),next.Length-i+1,next[i-1].FailoverMs);
            if(i>0&&slice==0)throw new TimeoutException();
            try{await Transport(input,emit,connect,i>=next.Length,replay,slice);return;}
            catch(Exception e)when(i<next.Length&&ready==0&&!discard&&!mic.IsCancellationRequested&&!cancel.IsCancellationRequested&&
                e is WebSocketException or IOException or InvalidDataException or HttpRequestException or TimeoutException or ProviderFailure or OperationCanceledException or System.Security.Cryptography.CryptographicException){
                if(clock.ElapsedMilliseconds>=deadline||Connection.LinkDown)throw;
                rejected.Add(cfg);
                var alt=next[i];
                cfg=cfg with{Provider=alt.Provider,AccountId=alt.AccountId,CustomUrl=alt.CustomUrl,
                    CustomModel=alt.CustomModel,CustomProtocol=alt.CustomProtocol,Streaming=alt.Streaming,
                    SendWords=false,Fast=false,WarmIdle=false,AccountWords=alt.AccountWords,SpeechLanguage=alt.SpeechLanguage,FailoverMs=alt.FailoverMs};
                connected=0;reused=false;retried=false;
                Notice("主服务无法连接，已尝试「"+Profiles.Name(cfg)+"」。");
            }
        }
    }
    // Count from new speech without new text. A long pause between two
    // sentences isn't a network timeout and must not start a local worker.
    internal struct CloudWait {
        long waiting,observed;
        internal long Since=>waiting;
        internal static bool ShowWait(long now,long since)=>since>0&&now-since>=1450;
        internal bool Stalled(long now,long last,long speech,long recent,int timeout,bool noResult=false,int firstBudget=0){
            if(last!=observed){waiting=0;observed=last;}
            bool bufferedSpeech=noResult&&recent>=speech+160;
            if(speech==0||!bufferedSpeech&&recent<=last+450){waiting=0;return false;}
            if(waiting==0)waiting=now;
            return now-waiting>=(noResult&&firstBudget>0?firstBudget:Math.Max(4000,timeout+1200));
        }
    }
    long sendingSince;
    internal volatile bool stalledSend;
    internal int cloudIssue;
    internal int FailureCode(Exception e)=>e switch{
        MicFailure=>4,LocalFailure when cfg.PublicApi()=>apiIssue>0?apiIssue:18,LocalFailure=>12,ProviderFailure or System.Security.Cryptography.CryptographicException=>8,
        SpeechResponseFailure or InvalidDataException=>9,
        _ when stalledSend=>10,_ when noTextTimeout=>11,_=>5
    };
    async Task MonitorCloud(CancellationTokenSource attempt,CancellationToken token,bool fallback,ChannelReader<byte[]> input) {
        var wait=new CloudWait();
        try{
            while(!token.IsCancellationRequested) {
                await Task.Delay(180,token);
                if(discard||mic.IsCancellationRequested)return;
                long now=clock.ElapsedMilliseconds;
                if(Connection.LinkDown){if(fallback)handoff=Handoff.Interrupted;attempt.Cancel();return;}
                // Even silence produces frames. Bound a stuck write independently of
                // transcript progress, and leave space for a local worker to start.
                long sending=Volatile.Read(ref sendingSince);
                if(sending>0&&now-sending>=Math.Clamp(cfg.FailoverMs,1600,4500)||
                   input==pipe?.Reader&&input.CanCount&&input.Count>=520){
                    stalledSend=true;
                    if(fallback)handoff=Handoff.Timeout;
                    attempt.Cancel();return;
                }
                if(Volatile.Read(ref ready)==0)continue;
                long update=Volatile.Read(ref progress);
                long last=Math.Max(update,Volatile.Read(ref ready));
                long speech=Volatile.Read(ref meter.Speech),recent=Volatile.Read(ref meter.LastVoice);
                // No words are expected while the user is silently reading. Allow
                // extra time for a first partial, especially in a noisy room.
                // A task waiting for its final receipt can still stall before the first word.
                bool first=update==0;
                if(speech<=segmentStart&&recent<=segmentStart)continue;
                bool stalled=wait.Stalled(now,last,Math.Max(speech,segmentStart),recent,fallback?cfg.FailoverMs:10500,first,
                    fallback?Connection.FirstBudget(cfg):11500);
                Volatile.Write(ref waitingSince,wait.Since);
                if(stalled){
                    if(fallback)handoff=Handoff.NoResult;
                    noTextTimeout=true;attempt.Cancel();return;
                }
            }
        }catch(OperationCanceledException){}
        finally{Volatile.Write(ref waitingSince,0);}
    }
    // Keep the pre-5.0 grace period when there is nowhere else to send
    // speech. An explicit per-account timeout still takes precedence.
    internal int ConnectBudget(bool localFallback,int backupMs){
        if(backupMs>0)return Math.Min(backupMs,cfg.FailoverMs);
        if(localFallback||routing.Mode==RecognitionMode.Auto&&routing.CloudFallback||
           Profiles.List(routing).Any(a=>a.Id==cfg.AccountId&&a.TimeoutMs>0))return cfg.FailoverMs;
        return 13000;
    }
    static byte[] EncodeRequest(string action,string id,object payload)=>
        JsonSerializer.SerializeToUtf8Bytes(new {header=new{action,task_id=id,streaming="duplex"},payload});
    // Prime serializer metadata, built-in rules and the first partial on a
    // worker at launch. No account, microphone, personal dictionary or socket.
    internal static void PrimeText(){
        var defaults=new Options();
        var lex=new Lexicon(defaults);
        _=EncodeRequest("run-task",Guid.Empty.ToString(),Payload(defaults,lex));
        var sample=JsonNode.Parse("""{"sentence_id":0,"text":"测试 VoxH","sentence_end":false}""");
        _=new StreamText(defaults,lex).Update(sample);
    }
    internal static object Payload(Options options,Lexicon lex) {
        var parameters=new Dictionary<string,object>{
            ["format"]="pcm",["sample_rate"]=16000,["keep_dialect"]=!options.English()&&options.Dialect,
            ["vad_model"]=options.MicMode==CaptureMode.Far?"far_field_meeting_16k":"near_meeting_16k",
            ["max_sentence_silence"]=options.Silence,["heartbeat"]=true
        };
        if(options.English())parameters["language_hints"]=new[]{"en"};
        if(!options.Streaming){parameters["intermediate_result_enabled"]=true;parameters["disfluency_removal_enabled"]=options.Polish;}
        if(options.SendWords&&lex.Vocabulary.Count>0)parameters["vocabulary"]=lex.Vocabulary;
        return new {task_group="audio",task="asr",function="recognition",
            model=options.Streaming?"qwen-audio-3.1-asr-flash-streaming":"qwen-audio-3.1-asr-flash-message",parameters,input=new{}};
    }
    internal Task Transport(ChannelReader<byte[]> audio,Action<string> emit,Func<CancellationToken,Task<WebSocket>> connect,bool allowRetry=true,RecoveryAudio replay=null,int backupMs=0) {
        Action<string,int,bool> sink=emit==null?null:(text,_,_)=>emit(text);
        return Transport(audio,sink,connect,allowRetry,replay,backupMs);
    }
    internal async Task Transport(ChannelReader<byte[]> audio,Action<string,int,bool> emit,Func<CancellationToken,Task<WebSocket>> connect,bool allowRetry=true,RecoveryAudio replay=null,int backupMs=0) {
        using var attemptCts=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
        var ct=attemptCts.Token;
        noTextTimeout=stalledSend=false;
        ct.ThrowIfCancellationRequested();
        var lex=new Lexicon(cfg);
        int timeout=ConnectBudget(replay!=null,backupMs);
        attemptCts.CancelAfter(timeout);
        long attemptStart=clock.ElapsedMilliseconds;
        using var watch=CancellationTokenSource.CreateLinkedTokenSource(ct);
        Task monitor=MonitorCloud(attemptCts,watch.Token,replay!=null,audio);
        bool reusable=cfg.Fast&&cfg.Provider==CloudVendor.Qwen;
        WebSocket ws=null;
        reused=false;
        try {
            for(int attempt=0;;attempt++) {
                try {
                    if(reusable&&attempt==0)(ws,reused)=await Connection.Acquire(version,cfg.AccountId,connect,ct);
                    else ws=await Connection.OpenBounded(connect,ct);
                    ct.ThrowIfCancellationRequested();
                    connected=Math.Max(1,clock.ElapsedMilliseconds);
                    // A successful TLS upgrade just before the deadline is progress.
                    // Let Qwen acknowledge the task without restarting the full budget.
                    if(backupMs==0&&attempt==0&&!reused&&connected-attemptStart>timeout-800)
                        attemptCts.CancelAfter(850);
                    try{await Protocol(ws,audio,emit,lex,attemptCts,replay);}
                    catch(Exception ex)when(ex is JsonException or InvalidOperationException or InvalidCastException or InvalidDataException or
                        FormatException or OverflowException or ArgumentException){
                        throw new SpeechResponseFailure(ex);
                    }
                    Connection.Accepted(version,reused);
                    if(reusable&&!ct.IsCancellationRequested&&Connection.Return(ws,version,account:cfg.AccountId))ws=null;
                    return;
                }catch(Exception e) when((allowRetry||reused)&&attempt==0&&ready==0&&!ct.IsCancellationRequested&&!discard&&
                          e is WebSocketException or HttpRequestException or IOException or TimeoutException) {
                    // Never replay any audio. Only a failed handshake or an idle socket that
                    // disappeared before task-started can be retried.
                    ws?.Dispose();ws=null;retried=true;
                    if(reused)Connection.ReuseFailed(version);
                    if(!reused)await Task.Delay(Random.Shared.Next(115,215),ct);
                    reused=false;
                }
            }
        }catch(Exception e)when(stalledSend&&!discard&&!mic.IsCancellationRequested&&!cancel.IsCancellationRequested){
            throw new TimeoutException("Audio send stalled",e);
        }catch(Exception e)when(noTextTimeout&&!discard&&!mic.IsCancellationRequested&&!cancel.IsCancellationRequested){
            throw new TimeoutException("No recognition progress",e);
        }finally{watch.Cancel();await monitor;ws?.Dispose();}
    }
    async Task Protocol(WebSocket socket,ChannelReader<byte[]> audio,Action<string,int,bool> emit,Lexicon lex,CancellationTokenSource attemptCts,RecoveryAudio replay) {
        var ct=attemptCts.Token;
        string id=Guid.NewGuid().ToString();
        var adapter=CloudStream.Create(cfg.Provider,socket,cfg.CustomProtocol);
        var buf=adapter==null?new byte[65536]:null;
        async Task Send(string action,object payload,CancellationToken token) {
            var b=EncodeRequest(action,id,payload);
            await socket.SendFrame(b.AsMemory(),WebSocketMessageType.Text,token);
        }
        async Task<JsonNode> Read(CancellationToken token) {
            int n=0;
            while(true) {
                var r=await socket.ReadFrame(buf.AsMemory(n),token);
                if(r.MessageType!=WebSocketMessageType.Text)throw new IOException("Closed");
                n+=r.Count;if(r.EndOfMessage)break;
                if(n==buf.Length)throw new InvalidDataException();
            }
            var ev=JsonNode.Parse(buf.AsSpan(0,n));
            if(ev?["header"] is not JsonObject header||(string)header["task_id"]!=id||
                string.IsNullOrWhiteSpace((string)header["event"]))throw new InvalidDataException();
            if((string)ev["header"]["event"]=="task-failed") {
                string code=(string)ev["header"]["error_code"]??"";
                throw new ProviderFailure(code switch {
                    "InvalidApiKey" or "AccessDenied"=>"千问拒绝了请求，请核对北京地域的密钥与权限。",
                    "Throttling" or "RateLimitExceeded"=>"千问请求过于频繁，请稍后重试。",
                    "Arrearage" or "InsufficientBalance" or "QuotaExhausted"=>"千问额度不足，请检查账号余额。",
                    "InvalidParameter"=>"千问未接受识别参数，请检查词典和语音设置。",
                    _=>"千问未完成本次听写，请检查网络和账号状态。"
                });
            }
            return ev;
        }
        if(adapter!=null)await adapter.Start(cfg,ct);
        else using(var init=CancellationTokenSource.CreateLinkedTokenSource(ct)) {
            if(reused)init.CancelAfter(Connection.ReuseDeadline(version,Math.Min(1500,cfg.FailoverMs/2)));
            try {
                await Send("run-task",Payload(cfg with{MicMode=activeDistance},lex),init.Token);
                if((string)(await Read(init.Token))["header"]["event"]!="task-started")throw new InvalidDataException();
                if(reused)Connection.ObservedAck(version,clock.ElapsedMilliseconds-connected);
            }catch(OperationCanceledException)when(!ct.IsCancellationRequested&&init.IsCancellationRequested){
                throw new TimeoutException();
            }
        }
        attemptCts.CancelAfter(TimeSpan.FromMinutes(6));
        Volatile.Write(ref ready,Math.Max(1,clock.ElapsedMilliseconds));
        var partBase=cloudMs;
        async Task Write() {
            byte[] burst=null;
            while(!discard&&!mic.IsCancellationRequested&&await audio.WaitToReadAsync(ct)){
                if(discard||mic.IsCancellationRequested||!audio.TryRead(out var chunk))break;
                if(ReferenceEquals(chunk,MessageBreak)){
                    messageRotation=rotate=true;rotateAt=clock.ElapsedMilliseconds;break;
                }
                // No wait for a second frame. Drain at most 100 ms already buffered.
                ReadOnlyMemory<byte> packet=chunk;
                if(chunk.Length==Audio.FrameBytes&&audio.TryPeek(out var more)&&more.Length<=Audio.FrameBytes){
                    burst??=new byte[5*Audio.FrameBytes];
                    chunk.CopyTo(burst,0);int n=chunk.Length;
                    while(n<=burst.Length-Audio.FrameBytes&&audio.TryPeek(out more)&&!ReferenceEquals(more,MessageBreak)&&more.Length<=Audio.FrameBytes&&audio.TryRead(out more)){
                        more.CopyTo(burst,n);n+=more.Length;
                    }
                    packet=burst.AsMemory(0,n);
                }
                replay?.Push(packet.Span);
                ct.ThrowIfCancellationRequested();
                if(discard||mic.IsCancellationRequested)break;
                Volatile.Write(ref sendingSince,Math.Max(1,clock.ElapsedMilliseconds));
                try{
                    if(adapter==null)await socket.SendFrame(packet,WebSocketMessageType.Binary,ct);
                    else await adapter.Audio(packet,false,ct);
                }finally{Volatile.Write(ref sendingSince,0);}
                cloudMs+=packet.Length/32;
                long now=clock.ElapsedMilliseconds;
                if(ShouldRotate(Math.Max(cloudMs-partBase,now-ready),now-Volatile.Read(ref meter.LastVoice),PartLimit)){
                    rotateAt=now;rotate=true;break;
                }
            }
            finishingPart=true;
            // Bound the final write as well as the wait for a receipt.
            if(!discard)attemptCts.CancelAfter(adapter!=null&&Finishing?2100:7000);
            if(adapter==null)await Send("finish-task",new{input=new{}},ct);
            else if(sendEnd||!discard&&!mic.IsCancellationRequested)await adapter.Audio(ReadOnlyMemory<byte>.Empty,true,ct);
            else attemptCts.Cancel();
        }
        async Task Listen() {
            var state=new StreamText(cfg,lex){Command=Command};
            string last="";
            int previewId=-1;
            void Apply(JsonNode sentence){
                if(discard||mic.IsCancellationRequested)return;
                // An empty final after a nonempty preview is not a replacement.
                if(adapter!=null&&Finishing&&previewId>=0&&previewId==(int?)sentence["sentence_id"]&&
                   (bool?)sentence["sentence_end"]==true&&string.IsNullOrWhiteSpace((string)sentence["text"]))return;
                var result=state.Update(sentence);
                replay?.Note(sentence,result);
                if(result==null)return;
                bool final=(bool?)sentence["sentence_end"]==true;
                if(result==last&&!final)return;
                int sentenceId=(int?)sentence["sentence_id"]??0;
                previewId=final?-1:sentenceId;
                Volatile.Write(ref waitingSince,0);
                Volatile.Write(ref progress,Math.Max(1,clock.ElapsedMilliseconds));
                last=result;
                if(heard==0&&result.Length>0){
                    heard=Math.Max(1,clock.ElapsedMilliseconds);
                    if(meter.Speech>0)Connection.SampleFirst(version,cfg,heard-meter.Speech);
                }
                if(!discard&&!mic.IsCancellationRequested)emit(result,sentenceId,final);
            }
            if(adapter!=null){
                try{
                    while(!await adapter.Receive(Apply,ct))ct.ThrowIfCancellationRequested();
                    if(!finishingPart&&!audio.Completion.IsCompleted&&!discard&&!mic.IsCancellationRequested)
                        throw new IOException("Provider ended session early");
                    if(Finishing&&(adapter.UnconfirmedTail||previewId>=0||last.Length==0&&meter.Speech>0))WarnIncompleteTail();
                }catch(Exception e)when(e is JsonException or InvalidOperationException or InvalidCastException or InvalidDataException){
                    throw new SpeechResponseFailure(e);
                }
                return;
            }
            while(true){
                var ev=await Read(ct);
                string kind=(string)ev["header"]["event"];
                if(kind=="task-finished"){
                    if(!finishingPart&&!discard&&!mic.IsCancellationRequested)throw new IOException("Unexpected end");
                    usage=Usage.FromFinal(ev);return;
                }
                if(kind=="result-generated"){
                    if(ev["payload"]?["output"]?["sentence"] is not JsonObject sentence)throw new InvalidDataException();
                    if((bool?)sentence["heartbeat"]!=true&&((int?)sentence["sentence_id"] is not >=0||
                        sentence["text"]==null&&(bool?)sentence["sentence_end"]!=true))throw new InvalidDataException();
                    Apply(sentence);
                }
            }
        }
        var tx=Write();var rx=Listen();
        try {
            var first=await Task.WhenAny(tx,rx);
            await first;
            if(first==rx&&!tx.IsCompleted&&!finishingPart)mic.Cancel();
            await Task.WhenAll(tx,rx);
        }catch{
            socket.Abort();attemptCts.Cancel();
            try{await Task.WhenAll(tx,rx);}catch{}
            throw;
        }
    }
}
