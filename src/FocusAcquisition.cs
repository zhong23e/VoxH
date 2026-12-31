using System.Diagnostics;

// One hotkey, one foreground window. The foreground's child HWND and the UIA
// provider can both change between a mouse click and the first focus query.
internal readonly record struct FocusMatch(nint Handle,EditorTarget Editor,int Attempts,bool Aborted);

enum FocusDecision { Ready, Wait, Recheck, Stop }

static class FocusAcquisition {
    // Only an already-started session can ride out a passive activation.
    // A positive change of editor in the target window always wins.
    internal const int RecordingGrace=600;
    public static FocusDecision Check(nint window,nint focus,nint front,nint active,long now,ref long gap,bool recording=false){
        int limit=recording?RecordingGrace:140;
        if(front!=0&&front!=window&&!recording)return FocusDecision.Stop;
        if(front!=window||active==0){
            if(gap==0)gap=now;
            return now-gap<limit?FocusDecision.Wait:FocusDecision.Stop;
        }
        if(active!=focus)return FocusDecision.Stop;
        if(gap==0)return FocusDecision.Ready;
        if(now-gap>=limit)return FocusDecision.Stop;
        gap=0;
        return FocusDecision.Recheck;
    }
    // During activation a child handle can disappear after the first probe.
    // Match the editor again before starting, even if the handle returns.
    internal static async Task<EditorTarget> Reconfirm(nint window,nint focus,EditorTarget expected,long gap,
        Func<bool> valid,Func<nint> foreground,Func<nint> active,Func<EditorTarget> probe){
        while(valid()){
            var front=foreground();
            var state=Check(window,focus,front,front==window?active():0,Environment.TickCount64,ref gap);
            if(state==FocusDecision.Stop)return null;
            if(state==FocusDecision.Wait){await Task.Delay(15);continue;}
            try{
                var current=await GatedRead(probe,420);
                return valid()&&foreground()==window&&active()==focus&&expected.SameAs(current)?current:null;
            }catch{return null;}
        }
        return null;
    }
    public const int Budget=1450;
    static readonly int[] Backoff=[12,22,34,48,60];
    static readonly SemaphoreSlim concurrentReads=new(2);
    // Every other UIA read goes through the same gate. Timing out only stops the wait,
    // not the COM call, so a stalled provider must not collect blocked pool threads.
    // A full gate fails like a timeout, which every caller already handles.
    public static Task<T> GatedRead<T>(Func<T> read,int ms){
        if(!concurrentReads.Wait(0))return Task.FromException<T>(new TimeoutException());
        return Task.Run(()=>{
            try{return read();}
            finally{concurrentReads.Release();}
        }).WaitAsync(TimeSpan.FromMilliseconds(ms));
    }
    public static Task<FocusMatch> Find(Func<bool> valid,Func<nint> current,
            Func<nint,int,EditorTarget> probe,CancellationToken token,int budget=Budget)=>
        Find(valid,current,(h,n,_)=>probe(h,n),token,budget,()=>{});
    public static async Task<FocusMatch> Find(Func<bool> valid,Func<nint> current,
            Func<nint,int,Action,EditorTarget> probe,CancellationToken token,int budget,Action denied){
        var clock=Stopwatch.StartNew();
        int attempts=0,passes=0;
        bool retriedTransition=false;
        bool Live()=>!token.IsCancellationRequested&&valid();
        FocusMatch End(bool cancel)=>new(0,null,attempts,cancel);
        try {
            while(Live()){
                int left=budget-(int)clock.ElapsedMilliseconds;
                if(left<=0)break;
                nint handle=current();
                if(handle!=0&&concurrentReads.Wait(0)){
                    int count=++attempts;
                    // A stalled provider cannot tie up Win+H. Cap the number of reads
                    // still running after a timeout, and never accept a late answer.
                    bool rejected=false;
                    Task<EditorTarget> work=Task.Run(()=>{
                        try{return token.IsCancellationRequested?null:probe(handle,count,()=>rejected=true);}
                        catch{return null;}
                        finally{concurrentReads.Release();}
                    });
                    EditorTarget editor=null;
                    bool completed=false;
                    try{
                        editor=await work.WaitAsync(TimeSpan.FromMilliseconds(Math.Min(left,count==1?620:430)),token);
                        completed=true;
                    }catch(TimeoutException){}
                    if(!Live())return End(true);
                    nint after=current();
                    // A timed-out probe or one from the previous HWND must not
                    // terminate the new field's retry loop after it wins the race.
                    if(completed&&after==handle&&rejected){denied();return End(true);}
                    if(editor!=null&&after==handle){
                        if(!Live())return End(true);
                        return new(handle,editor,attempts,false);
                    }
                    // A click can replace the child window while UIA is reading it.
                    // Re-probe the new handle once immediately, never reuse the old editor.
                    if(after!=0&&after!=handle&&!retriedTransition){
                        retriedTransition=true;
                        continue;
                    }
                }
                left=budget-(int)clock.ElapsedMilliseconds;
                if(left<=0)break;
                await Task.Delay(Math.Min(left,Backoff[Math.Min(passes++,Backoff.Length-1)]),token);
            }
            return End(!Live());
        }catch(OperationCanceledException){return End(true);}
    }
}
