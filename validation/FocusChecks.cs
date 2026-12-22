using System.Diagnostics;

static class FocusChecks {
    public static async Task<int> Run(List<string> output){
        int failures=0;
        void Record(string name,bool ok,string detail=""){
            if(!ok)failures++;
            output.Add($"{name,-22} {(ok?"PASS":"FAIL")}   {detail}");
        }
        var expected=new EditorTarget([2],new(1,1,80,36));
        var old=new EditorTarget([1],new(5,9,12,40));
        var none=CancellationToken.None;
        bool Good(FocusMatch m)=>m.Handle==21&&expected.SameAs(m.Editor)&&!m.Aborted;
        var sw=Stopwatch.StartNew();
        int immediate=0;
        for(int i=0;i<100;i++){
            var m=await FocusAcquisition.Find(()=>true,()=>21,(_,_)=>expected,none);
            if(Good(m)&&m.Attempts==1)immediate++;
        }
        Record("steady",immediate==100,$"firstTry={immediate}/100 elapsed={sw.ElapsedMilliseconds}ms");
        int reads=0;
        var missing=await FocusAcquisition.Find(()=>true,()=>++reads<=3?0:21,(_,_)=>expected,none);
        Record("HWND initially empty",Good(missing)&&missing.Attempts==1&&reads==5);
        int focus=12;
        var transition=await FocusAcquisition.Find(()=>true,()=>focus,(h,n)=>{
            if(n==1){focus=21;return old;}
            return h==21?expected:null;
        },none);
        Record("changed during probe",Good(transition)&&transition.Attempts==2);
        foreach(int count in new[]{1,3,5,7}){
            var m=await FocusAcquisition.Find(()=>true,()=>21,(h,n)=>n<=count?null:expected,none);
            Record("provider delayed "+count,Good(m)&&m.Attempts==count+1,$"attempts={m.Attempts}");
        }
        var error=await FocusAcquisition.Find(()=>true,()=>21,(h,n)=>n==1?throw new InvalidOperationException():expected,none);
        Record("exception",Good(error)&&error.Attempts==2);
        using(var latch=new ManualResetEventSlim()){
            var delayed=await FocusAcquisition.Find(()=>true,()=>21,(h,n)=>{
                if(n!=1)return expected;
                Thread.Sleep(825);latch.Set();return old;
            },none);
            var done=await Task.Run(()=>latch.Wait(1000));
            Record("late result discarded",Good(delayed)&&delayed.Attempts==2&&done);
        }
        bool active=true;
        var left=await FocusAcquisition.Find(()=>active,()=>21,(h,n)=>{active=false;return expected;},none);
        Record("window changed",left.Aborted&&left.Editor==null&&left.Attempts==1);
        using(var stop=new CancellationTokenSource()){
            var wait=FocusAcquisition.Find(()=>true,()=>21,(h,n)=>{Thread.Sleep(95);return expected;},stop.Token);
            stop.Cancel();
            var m=await wait;
            Record("cancel pending probe",m.Aborted&&m.Editor==null);
        }
        var blank=await FocusAcquisition.Find(()=>true,()=>21,(h,n)=>null,none,240);
        Record("not an editor",!blank.Aborted&&blank.Editor==null&&blank.Attempts>1);
        var absent=await FocusAcquisition.Find(()=>true,()=>0,(h,n)=>expected,none,160);
        Record("no keyboard focus",!absent.Aborted&&absent.Editor==null&&absent.Attempts==0);
        long gap=0;
        FocusDecision Check(int window,int focus,long time)=>FocusAcquisition.Check(11,21,window,focus,time,ref gap);
        Record("short focus gap",Check(11,21,200)==FocusDecision.Ready&&Check(11,0,220)==FocusDecision.Wait&&
            Check(0,0,265)==FocusDecision.Wait&&Check(11,21,310)==FocusDecision.Recheck&&Check(11,21,320)==FocusDecision.Ready);
        Record("long focus loss",Check(11,0,400)==FocusDecision.Wait&&Check(11,0,541)==FocusDecision.Stop);
        Record("late focus return",Check(11,21,542)==FocusDecision.Stop);
        gap=0;
        Record("other field",Check(11,22,550)==FocusDecision.Stop);
        Record("other window",Check(12,21,570)==FocusDecision.Stop);
        FocusDecision During(int window,int focus,long time)=>FocusAcquisition.Check(11,21,window,focus,time,ref gap,recording:true);
        Record("popup before deadline",During(12,0,1000)==FocusDecision.Wait&&
            During(11,0,1250)==FocusDecision.Wait&&During(11,21,1599)==FocusDecision.Recheck&&
            During(11,21,1600)==FocusDecision.Ready);
        Record("popup changed field",During(0,0,1800)==FocusDecision.Wait&&During(11,22,1801)==FocusDecision.Stop);
        gap=0;
        Record("popup at deadline",During(12,0,2000)==FocusDecision.Wait&&During(0,0,2599)==FocusDecision.Wait&&
            During(11,21,2600)==FocusDecision.Stop);
        return failures;
    }
}
