using System.Text.Json;
using System.Text.Json.Nodes;

// Only numeric counters cross this boundary. Missing final billing data is never treated as free.
sealed record Usage(long Input,long Output) {
    public decimal Price=>(Input*6m+Output*4.5m)/1_000_000m;
    public static Usage FromFinal(JsonNode ev) {
        try {
            if((string)ev?["header"]?["event"]!="task-finished")return null;
            var u=ev["payload"]?["usage"];
            if(u?["input_tokens"]==null||u["output_tokens"]==null)return null;
            long i=u["input_tokens"].GetValue<long>(),o=u["output_tokens"].GetValue<long>();
            return i>=0&&o>=0?new(i,o):null;
        }catch{return null;}
    }
}
enum CapturePath { Unknown, Standard, Speech, Compatibility }
enum Handoff { None, NoKey, Unavailable, Account, Timeout, Interrupted, NoResult }
sealed record Sample(long Focus,long Mic,long Connected,long Ready,long Heard,long Written,long Speech,
                     long AudioMs,int Characters,Usage Bill,bool Retried,bool Reused=false,
                     bool Cloud=true,bool Offline=false,long LocalReady=0,long CloudMs=0,int Reopens=0,long Sequence=0,bool Blocked=false,int Corrections=0,bool Streaming=false,CloudVendor Provider=CloudVendor.Qwen,bool Failed=false,Handoff Reason=Handoff.None,int Swaps=0,CapturePath Capture=CapturePath.Unknown,bool Server=false,int Parts=1) {
    public string Advice=>this switch{
        {Written:>0}=>"最近一次听写已写入文字。",
        {Heard:>0} or {Blocked:true}=>"已识别但未写入。请结束选词，并检查目标输入框。",
        {Failed:true}=>"请检查识别服务和最近异常。",
        {AudioMs:<1000}=>"请等到文字出现后再停止听写。",
        {Speech:0}=>"请在设备与用量中测试麦克风，检查音量条是否变化。",
        _=>"检测到声音但没有文字，请检查听写语言和识别服务。"
    };
    public string CaptureNote=>Capture switch {
        CapturePath.Standard=>"常规录音",CapturePath.Speech=>"Windows 语音模式",
        CapturePath.Compatibility=>"语音模式不可用，已恢复常规录音",_=>"暂无记录"
    };
    public long FromSpeech=>Speech>0&&Written>=Speech?Written-Speech:0;
    public static string Ms(long value)=>value>0?$"{value:N0} ms":"—";
    public string Route=>Server?(Cloud?"公网 API":"本机服务"):Offline?(Cloud?Provider.Label()+"转离线":"本地离线"):Provider!=CloudVendor.Qwen?Provider.Label():Streaming?"千问 Streaming":"千问 Message";
    public string RouteNote=>Reason switch{
        Handoff.NoKey=>"未配置云端账号，直接使用本地识别",
        Handoff.Unavailable=>"网络不可用或刚发生连续故障，直接使用本地识别",
        Handoff.Account=>"云端账号或请求被拒绝，切换到本地识别",
        Handoff.Timeout=>"云端等待超时，切换到本地识别",
        Handoff.Interrupted=>"云端连接中断，切换到本地识别",
        Handoff.NoResult=>"检测到讲话但云端没有返回文字，切换到本地识别",
        _ when Failed=>"这轮识别失败，请查看最近异常",
        _ when Swaps>0&&Ready>0=>$"已切换备用账号 {Swaps} 次，最终使用 {Provider.Label()}",
        _ when Swaps>0=>$"尝试了 {Swaps} 个备用账号，未完成连接",
        _ when Reused&&Ready>0=>"复用了已有连接",
        _ when Retried&&Ready>0=>"重新连接成功",
        _ when Server=>Route,
        _ when Offline=>"本地识别",
        _ when Ready>0=>"使用新连接",
        _=>"未完成连接"
    };
    public string TimingNote {
        get{
            static string Gap(long a,long b)=>a>0&&b>=a?$"{b-a:N0} ms":"—";
            string setup=Mic>=Focus?$"焦点 {Ms(Focus)} · 打开麦克风 {Gap(Focus,Mic)}":$"焦点 {Ms(Focus)} · 麦克风并行就绪 {Ms(Mic)}";
            if(Speech==0)return setup+" · 未检测到开口";
            if(Heard==0)return setup+" · 未收到首个结果";
            return setup+$" · 开口到识别 {Gap(Speech,Heard)} · 识别到写入 {Gap(Heard,Written)}";
        }
    }
    public string Summary=>Offline?Route+"   ·   上屏 "+Ms(Written):Written>0?$"首次上屏 {Ms(Written)}   ·   连接 {Ms(Connected)}":"未上屏   ·   连接 "+Ms(Connected);
}
// A row stores only recent outcomes: positive milliseconds, 0 for a failure.
// A switch counts against the attempted cloud, never as a slow local sample.
sealed record RouteRow(long Count,long Median,long P90,long Failed,long Spread,long LastSuccess=0,int Streak=0);
static class Routes {
    public const int Count=8;
    public static readonly string[] Names={"千问 Message","千问 Streaming","豆包","Deepgram","自定义","本地","本机服务","公网 API"};
    // Old slot 6 combined loopback with public endpoints and cannot be split.
    static int[] Row(int[][] rows,int i)=>i>=6&&rows?.Length==7?[]:rows?.ElementAtOrDefault(i)??[];
    public static int[][] Add(int[][] previous,Sample s){
        int[][] rows=Names.Select((_,i)=>Row(previous,i).TakeLast(30).ToArray()).ToArray();
        int at=s.Server?(s.Cloud?7:6):!s.Cloud?5:s.Provider==CloudVendor.Qwen?(s.Streaming?1:0):(int)s.Provider+1;
        if(Outcome(s) is int value)rows[at]=Append(rows[at],value);
        return rows;
    }
    internal static int? Outcome(Sample s)=>s.Failed||s.Cloud&&s.Offline?0:
        s.Blocked||s.FromSpeech<=0?null:(int)Math.Min(s.FromSpeech,int.MaxValue);
    internal static int[] Append(int[] row,int value)=>(row??[]).Append(value).TakeLast(30).ToArray();
    public static RouteRow[] Summary(int[][] rows)=>Names.Select((_,i)=>Summarize(Row(rows,i))).ToArray();
    internal static RouteRow Summarize(int[] values){
        var r=values?.TakeLast(30).ToArray()??[];
        var ok=r.Where(v=>v>0).Order().ToArray();
        int n=ok.Length;
        long mid=n==0?0:((long)ok[n/2]+ok[(n-1)/2])/2;
        long p90=n==0?0:ok[(9*n-1)/10];
        return new RouteRow(r.Length,mid,p90,r.Length-n,p90-mid,r.LastOrDefault(x=>x>0),r.Reverse().TakeWhile(x=>x==0).Count());
    }
}
// Opaque local buckets are separate from diagnostics. Only numeric summaries
// in saved profile order cross the engine/settings bridge.
sealed record AccountRow(long Count,long Median,long Failed);
static class AccountStats {
    public static string Key(Options o){
        string target=o.Provider==CloudVendor.Custom?o.Binding():"";
        string key=$"{Profiles.Id(o)}/{(int)o.Provider}/{target}";
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)));
    }
    public static IEnumerable<Options> Slots(Options raw){
        foreach(var v in Enum.GetValues<CloudVendor>())yield return raw with{Provider=v,AccountId=""};
        foreach(var a in Profiles.List(raw))yield return a.Apply(raw);
    }
    internal static AccountRow[] Summary(Totals t,Options raw)=>Slots(raw).Select(o=>{
        var row=Routes.Summarize(t.AccountOutcomes?.GetValueOrDefault(Key(o)));
        return new AccountRow(row.Count,row.Median,row.Failed);
    }).ToArray();
    internal static Totals Record(Totals t,Options o,int? value){
        if(value==null)return t;
        var buckets=t.AccountOutcomes??new();
        var key=Key(o);
        buckets[key]=Routes.Append(buckets.GetValueOrDefault(key),value.Value);
        return t with{AccountOutcomes=buckets};
    }
    internal static Totals Prune(Totals t,Options raw,Func<Options,bool> configured){
        if(t.AccountOutcomes==null)return t;
        var valid=Slots(raw).Where(configured).Select(Key).ToHashSet();
        var keep=t.AccountOutcomes.Where(p=>valid.Contains(p.Key)&&p.Value!=null)
            .ToDictionary(p=>p.Key,p=>p.Value.TakeLast(30).ToArray());
        return t with{AccountOutcomes=keep};
    }
}
sealed record Totals(long Sessions=0,long Characters=0,long AudioMs=0,long TokensIn=0,long TokensOut=0,long Billed=0,
                     long Offline=0,long Switched=0,long RemoteMs=0,long Restarts=0,long OtherCloud=0,int[][] Outcomes=null,Dictionary<string,int[]> AccountOutcomes=null) {
    public decimal Price=>new Usage(TokensIn,TokensOut).Price;
    public Totals Add(Sample s)=>new(Sessions+1,Characters+s.Characters,AudioMs+s.AudioMs,
        TokensIn+(s.Bill?.Input??0), TokensOut+(s.Bill?.Output??0), Billed+(s.Bill==null?0:1),
        Offline+(s.Offline&&!s.Cloud?1:0),Switched+(s.Offline&&s.Cloud?1:0),RemoteMs+s.CloudMs,Restarts+s.Reopens,OtherCloud+(s.Cloud&&(s.Server||s.Provider!=CloudVendor.Qwen)?1:0),Routes.Add(Outcomes,s),AccountOutcomes);
}
sealed record Latency(long Count=0,long Median=0,long P90=0,long Worst=0,long Second=0,long Third=0,
    long Silent=0,long Missing=0,long Blocked=0,long Cold=0,long Reused=0,long ColdP90=0,long ReusedP90=0);
sealed class History {
    readonly SortedDictionary<long,Sample> valid=new();
    public Sample Latest {get;private set;}
    long silent,missing,blocked;
    public void Add(Sample s){
        if(Latest==null||s.Sequence>Latest.Sequence)Latest=s;
        if(s.Speech==0)silent++;
        else if(s.Written==0)missing++;
        if(s.Blocked)blocked++;
        if(s.Speech<=0||s.Written<s.Speech||s.Blocked)return;
        valid[s.Sequence]=s;
        if(valid.Count>30)valid.Remove(valid.Keys.First());
    }
    public Latency Snapshot(){
        var all=valid.Values.OrderBy(x=>x.FromSpeech).ToArray();
        static long Median(Sample[] a)=>a.Length==0?0:(a[(a.Length-1)/2].FromSpeech+a[a.Length/2].FromSpeech)/2;
        static long P90(Sample[] a)=>a.Length==0?0:a[(a.Length*9-1)/10].FromSpeech;
        long Slow(int i)=>all.Length>=i?all[^i].FromSpeech:0;
        var cold=all.Where(s=>!s.Offline&&!s.Reused).ToArray();
        var warm=all.Where(s=>!s.Offline&&s.Reused).ToArray();
        return new(all.Length,Median(all),P90(all),Slow(1),Slow(2),Slow(3),silent,missing,blocked,Median(cold),Median(warm),P90(cold),P90(warm));
    }
}
static class Metrics {
    static string PathName=>Path.Combine(Local.Home,"totals.json");
    static Totals Load(){
        try {
            if(Local.Current.SaveStats&&File.Exists(PathName))
                return AccountStats.Prune(JsonSerializer.Deserialize<Totals>(File.ReadAllBytes(PathName))??new(),Local.Current,Profiles.Has);
        }catch{}
        return new();
    }
    public static event Action Changed;
    public static Totals All {get;private set;}=Load();
    public static Sample Last {get;private set;}
    static History history=new();
    public static Latency Speed {get;private set;}=new();
    public static AccountRow[] Accounts {get;private set;}=AccountStats.Summary(All,Local.Current);
    public static void Receive(Totals totals,Sample last,Latency speed,bool error,RouteRow[] comparison,AccountRow[] accounts){
        Accounts=accounts;Comparison=comparison;
        All=totals;Last=last;Speed=speed;StorageError=error;
        Changed?.Invoke();
    }
    public static RouteRow[] Comparison {get;private set;}=Routes.Summary(All.Outcomes);
    public static bool StorageError {get;private set;}
    // Called on the UI thread at the end of a session or from the preferences panel.
    public static void Record(Sample s,Options account) {
        if(s.Cloud&&!s.Server)All=AccountStats.Record(All,account,Routes.Outcome(s));
        RefreshAccounts();
        history.Add(s);Last=history.Latest;Speed=history.Snapshot();All=All.Add(s);Comparison=Routes.Summary(All.Outcomes);
        if(Local.Current.SaveStats)PersistSoon();
        Changed?.Invoke();
    }
    // The UI thread also dispatches the low-level keyboard hook. Session ends write
    // totals.json on a pool thread, coalesced, so a slow disk cannot stall the hook.
    static readonly object persistLock=new();
    static System.Threading.Timer flushTimer;
    static bool pending;
    static void PersistSoon(){
        lock(persistLock){
            pending=true;
            flushTimer??=new(_=>FlushPending());
            flushTimer.Change(500,Timeout.Infinite);
        }
    }
    // Writes a queued save now. Also called on exit so the last session is kept.
    public static void FlushPending(){
        lock(persistLock){
            if(!pending)return;
            pending=false;
            flushTimer?.Change(Timeout.Infinite,Timeout.Infinite);
            if(Local.Current.SaveStats)Write(true);
        }
    }
    public static void Persist(bool enabled) {
        lock(persistLock){
            // An explicit save or delete replaces any queued background write.
            pending=false;
            flushTimer?.Change(Timeout.Infinite,Timeout.Infinite);
            Write(enabled);
        }
    }
    static void Write(bool enabled) {
        try {
            if(enabled) Local.Put(PathName,JsonSerializer.SerializeToUtf8Bytes(All));
            else if(File.Exists(PathName))File.Delete(PathName);
            StorageError=false;
        }catch{StorageError=true;}
    }
    public static void RefreshAccounts(){
        All=AccountStats.Prune(All,Local.Current,Profiles.Has);
        Accounts=AccountStats.Summary(All,Local.Current);
    }
    public static void Reject(Options rejected){
        All=AccountStats.Record(All,rejected,0);
        var failure=new Sample(0,0,0,0,0,0,0,0,0,null,false,Provider:rejected.Provider,Streaming:rejected.Streaming,Failed:true);
        All=All with{Outcomes=Routes.Add(All.Outcomes,failure)};
    }
    public static void ResetCustom(){
        if(All.Outcomes is not {Length:>=5} rows)return;
        rows[4]=[];
        Comparison=Routes.Summary(rows);
        if(Local.Current.SaveStats)Persist(true);
    }
    public static void Clear() {
        Last=null;All=new();Accounts=[];Comparison=Routes.Summary(null);history=new();Speed=new();Persist(false);Changed?.Invoke();
    }
}
