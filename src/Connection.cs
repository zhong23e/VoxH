using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Http;
using System.Net.WebSockets;
using System.IO.MemoryMappedFiles;

static class Connection {
    const string Host="cn-beijing.maas.qianwenaiapi.com/api-ws/v1/inference";
    static readonly Uri Ws=new("wss://"+Host);
    static readonly HttpMessageInvoker Pool=new(new SocketsHttpHandler{
        UseCookies=false,AllowAutoRedirect=false,ConnectTimeout=TimeSpan.FromSeconds(7),
        PooledConnectionIdleTimeout=TimeSpan.FromMinutes(15),
        PooledConnectionLifetime=TimeSpan.FromMinutes(15)
    });
    static readonly object gate=new();
    static Task warming=Task.CompletedTask;
    static WebSocket idle;
    static string idleAccount;
    static TaskCompletionSource returned=new(TaskCreationOptions.RunContinuationsAsynchronously);
    static long deadline;
    static bool primeAfterReuse;
    static int generation;
    static readonly System.Threading.Timer expiry=new(_=>Expire());
    internal const int ReuseMs=55_000;
    static int reuseWindow=ReuseMs,networkFailures;
    static long retryAfter;
    internal static int ReuseWindow=>Volatile.Read(ref reuseWindow);
    // Only completed Qwen task-started acknowledgments on a reused socket.
    // One cache generation corresponds to one active service/account and network.
    static readonly Queue<int> acknowledgments=new();
    // Only successful speech-to-first-result intervals. Reset on network/account change.
    static readonly Dictionary<(CloudVendor,bool,string),Queue<int>> firstHistory=new();
    internal static void SampleFirst(int epoch,Options o,long ms){
        if(ms is <=0 or >12000)return;
        lock(gate){
            if(generation!=epoch)return;
            var key=(o.Provider,o.Streaming,Profiles.Id(o));
            if(!firstHistory.TryGetValue(key,out var q))firstHistory[key]=q=new();
            if(q.Count==12)q.Dequeue();
            q.Enqueue((int)ms);
        }
    }
    internal static int FirstBudget(Options o){
        lock(gate){
            int cap=Math.Max(4000,o.FailoverMs+1200);
            if(!firstHistory.TryGetValue((o.Provider,o.Streaming,Profiles.Id(o)),out var q)||q.Count<4)return cap;
            int p90=q.Order().ElementAt((9*q.Count-1)/10);
            return Math.Clamp(p90*2+650,Math.Max(2300,o.FailoverMs),cap);
        }
    }
    internal static void ObservedAck(int epoch,long elapsed){
        lock(gate)if(epoch==generation){
            if(acknowledgments.Count==8)acknowledgments.Dequeue();
            acknowledgments.Enqueue((int)Math.Clamp(elapsed,1,3000));
        }
    }
    internal static int ReuseDeadline(int epoch,int ceiling){
        lock(gate){
            if(epoch!=generation||acknowledgments.Count<3)return ceiling;
            return Math.Min(ceiling,Math.Max(650,acknowledgments.Max()*3+200));
        }
    }
    internal static void ReuseFailed(int epoch){
        lock(gate)if(epoch==generation){reuseWindow=Math.Max(8000,reuseWindow/2);acknowledgments.Clear();}
    }
    internal static void Accepted(int epoch,bool used){
        lock(gate)if(epoch==generation){
            if(used)reuseWindow=Math.Min(ReuseMs,reuseWindow+5000);
            networkFailures=0;retryAfter=0;
        }
    }
    internal static void NetworkFailure(int epoch){
        lock(gate)if(epoch==generation){
            networkFailures=Math.Min(4,networkFailures+1);
            if(networkFailures>=2)retryAfter=Environment.TickCount64+(5000L<<(networkFailures-2));
        }
    }
    public static int Generation=>Volatile.Read(ref generation);
    static readonly System.Threading.Timer keepWarm=new(_=>RunIfDue());
    static int inFlight,failures;
    static long due,lastUse=Environment.TickCount64;
    static bool suspended;
    static int attempts,completed;
    static volatile bool linkDown;
    static long badUntil,accountNotified;
    static CancellationTokenSource warmCancel;
    static readonly System.Threading.Timer networkChanged=new(_=>OnChange());
    static bool observed;
    public static bool LinkDown=>linkDown;
    public static bool OfflineLikely=>linkDown||Environment.TickCount64<Math.Max(Volatile.Read(ref badUntil),Volatile.Read(ref retryAfter));
    public static bool AccountNotice(){
        long now=Environment.TickCount64;
        if(Volatile.Read(ref accountNotified)>now)return false;
        Volatile.Write(ref accountNotified,now+180000);return true;
    }
    public static void ObserveNetwork(){
        try{
            linkDown=!NetworkInterface.GetIsNetworkAvailable();
            observed=true;
            NetworkChange.NetworkAvailabilityChanged+=Availability;
            NetworkChange.NetworkAddressChanged+=Address;
        }catch{linkDown=false;}
    }
    public static void StopObserving(){
        observed=false;
        NetworkChange.NetworkAvailabilityChanged-=Availability;
        NetworkChange.NetworkAddressChanged-=Address;
        networkChanged.Change(Timeout.Infinite,Timeout.Infinite);
    }
    static void Availability(object sender,NetworkAvailabilityEventArgs a){
        linkDown=!a.IsAvailable;
        networkChanged.Change(a.IsAvailable?600:10,Timeout.Infinite);
    }
    static void Address(object sender,EventArgs a)=>networkChanged.Change(700,Timeout.Infinite);
    static void OnChange(){
        if(!observed)return;
        try{linkDown=!NetworkInterface.GetIsNetworkAvailable();}catch{}
        lock(gate) {
            if(!observed)return;
            Invalidate();
            if(!linkDown){lastUse=Environment.TickCount64;Prepare();}
        }
    }
    internal static bool CanWarm(Options o,bool available,bool configured)=>o.Provider==CloudVendor.Qwen&&o.Mode!=RecognitionMode.Offline&&o.Fast&&available&&configured;
    internal static int AdaptiveDelay(int failures,int elapsed,long idleMs=0){
        if(failures>0)return DelayMs(failures);
        if(idleMs>=30*60000)return 240000;
        if(idleMs>=5*60000)return 110000;
        return elapsed>1800?44000:50000;
    }
    static MemoryMappedFile warmInfo;
    internal static int DelayMs(int failures)=>failures switch{0=>50000,1=>100000,2=>200000,_=>300000};
    internal static bool MayPrime(bool suspended,int inFlight,bool hasSocket,bool busy)=>
        !suspended&&inFlight==0&&!hasSocket&&!busy;
    static void Unschedule(){
        due=0;keepWarm.Change(Timeout.Infinite,Timeout.Infinite);
    }
    public static void BeginCapture(){
        lock(gate){inFlight++;lastUse=Environment.TickCount64;Unschedule();}
    }
    public static void EndCapture(){
        lock(gate){inFlight=Math.Max(0,inFlight-1);lastUse=Environment.TickCount64;Prepare();}
    }
    public static void Suspend(){
        lock(gate){suspended=true;Invalidate();}
    }
    public static void Resume(){
        lock(gate){
            if(!suspended)return;
            suspended=false;lastUse=Environment.TickCount64;
            if(observed)networkChanged.Change(600,Timeout.Infinite);else Prepare();
        }
    }
    static void RunIfDue(){
        lock(gate) {
            if(due<=0||!Local.Current.WarmIdle||!Local.Current.Fast||suspended)return;
            long left=due-Environment.TickCount64;
            if(left>0){keepWarm.Change((int)left,Timeout.Infinite);return;}
            due=0;Prepare();
        }
    }
    public static void Prepare() {
        lock(gate) {
            if(suspended||inFlight!=0||!CanWarm(Profiles.Primary(Local.Current),!linkDown,Local.Configured))return;
            // A parked, finished socket needs no pings. Defer one anonymous request until it expires.
            if(idle!=null){primeAfterReuse=true;return;}
            if(!MayPrime(suspended,inFlight,idle!=null,!warming.IsCompleted))return;
            Unschedule();
            int epoch=generation;
            warmCancel?.Dispose();warmCancel=new();
            var token=warmCancel.Token;
            warming=Task.Run(async()=>{
                var result=await AnonymousHead(token).ConfigureAwait(false);
                lock(gate){
                    if(epoch!=generation)return;
                    attempts++;if(result.ok)completed++;
                    failures=result.ok?0:Math.Min(3,failures+1);
                    Volatile.Write(ref badUntil,result.ok?0:Environment.TickCount64+(failures>1?30000:8000));
                    bool repeat=Local.Current.Fast&&Local.Current.WarmIdle&&MayPrime(suspended,inFlight,idle!=null,false);
                    if(repeat) {
                        long elapsedIdle=Environment.TickCount64-lastUse;
                        int delay=AdaptiveDelay(failures,result.elapsed,elapsedIdle);
                        if(failures==0&&elapsedIdle<300000&&FirstBudget(Profiles.Primary(Local.Current))<=2800&&reuseWindow<ReuseMs)
                            delay=Math.Min(delay,40000);
                        due=Environment.TickCount64+delay;
                        keepWarm.Change(delay,Timeout.Infinite);
                    }
                    ReportWarm(result.code,result.elapsed);
                }
            });
        }
    }
    static void ReportWarm(int status,int elapsed){
        try{
            warmInfo??=MemoryMappedFile.CreateOrOpen(@"Local\ZhongVoice_2_Warm",64);
            using var info=warmInfo.CreateViewAccessor();
            info.Write(0,attempts);info.Write(4,completed);info.Write(8,status);info.Write(12,elapsed);
        }catch{}
    }
    static async Task<(bool ok,int code,int elapsed)> AnonymousHead(CancellationToken token=default) {
        // A single HEAD. No Authorization, cookies, audio, task or transcript.
        var watch=Stopwatch.StartNew();
        try{
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);timeout.CancelAfter(8000);
            using var request=new HttpRequestMessage(HttpMethod.Head,"https://"+Host);
            using var response=await Pool.SendAsync(request,timeout.Token).ConfigureAwait(false);
            int code=(int)response.StatusCode;
            return (code is >=200 and <300 or 400 or 401 or 403 or 404 or 405 or 426,code,(int)watch.ElapsedMilliseconds);
        }catch{return (false,0,(int)watch.ElapsedMilliseconds);}
    }
    internal static async Task WarmOnce(){await AnonymousHead().ConfigureAwait(false);}
    public static void Invalidate(){
        lock(gate){
            Interlocked.Increment(ref generation);
            warmCancel?.Cancel();warmCancel?.Dispose();warmCancel=null;
            firstHistory.Clear();acknowledgments.Clear();Unschedule();networkFailures=0;retryAfter=0;reuseWindow=ReuseMs;failures=0;badUntil=0;accountNotified=0;warming=Task.CompletedTask;Drop();
        }
    }
    static void Drop(){
        expiry.Change(Timeout.Infinite,Timeout.Infinite);
        idle?.Dispose();idle=null;idleAccount=null;primeAfterReuse=false;
    }
    static void Expire() {
        lock(gate) {
            if(idle==null)return;
            long left=deadline-Environment.TickCount64;
            if(left<=0) {
                bool prime=primeAfterReuse;
                Drop();
                if(prime)Prepare();
            }
            else expiry.Change((int)left,Timeout.Infinite);
        }
    }
    // Only task-finished sockets may enter this single-slot cache. No WebSocket pings or new recognition tasks when idle.
    internal static bool Return(WebSocket socket,int version,int ttl=ReuseMs,string account="") {
        lock(gate){
            if(suspended||version!=generation||socket.State!=WebSocketState.Open)return false;
            ttl=Math.Min(ttl,reuseWindow);
            Unschedule();Drop();idle=socket;idleAccount=account;deadline=Environment.TickCount64+ttl;
            expiry.Change(ttl,Timeout.Infinite);
            returned.TrySetResult();
            returned=new(TaskCreationOptions.RunContinuationsAsynchronously);
            return true;
        }
    }
    internal static WebSocket Take(int version,string account="") {
        lock(gate) {
            if(version!=generation)return null;
            if(idle?.State!=WebSocketState.Open||Environment.TickCount64>=deadline) {Drop();return null;}
            if(idleAccount!=account)return null;
            var ws=idle;idle=null;idleAccount=null;primeAfterReuse=false;expiry.Change(Timeout.Infinite,Timeout.Infinite);
            return ws;
        }
    }
    // Sessions per account whose socket may still come back after task-finished.
    static readonly Dictionary<string,int> draining=new();
    internal static void Draining(string account,int delta){
        lock(gate){
            int n=(draining.TryGetValue(account??"",out int c)?c:0)+delta;
            if(n>0)draining[account??""]=n;else draining.Remove(account??"");
        }
    }
    // A rapid restart can beat the previous task's final receipt. Only race
    // the handshake, and only while a same-account session can still return
    // its socket. Neither socket gets a task or audio until one wins.
    internal static async Task<(WebSocket socket,bool reused)> Acquire(int version,string account,
        Func<CancellationToken,Task<WebSocket>> connect,CancellationToken token){
        token.ThrowIfCancellationRequested();
        Task receipt;bool pending;
        lock(gate){
            if(Take(version,account) is {} ready)return (ready,true);
            receipt=returned.Task;
            pending=draining.ContainsKey(account??"");
        }
        if(!pending)return (await connect(token),false);
        // Most receipts arrive within ~100 ms: avoid a second handshake on the same key.
        if(await Task.WhenAny(receipt,Task.Delay(150,token))==receipt&&!token.IsCancellationRequested&&
           Take(version,account) is {} early)return (early,true);
        token.ThrowIfCancellationRequested();
        lock(gate){
            if(Take(version,account) is {} ready)return (ready,true);
            receipt=returned.Task;
        }
        using var opening=CancellationTokenSource.CreateLinkedTokenSource(token);
        var fresh=connect(opening.Token);
        // A refused handshake (429, network) must not discard a socket that is about to return.
        if(await Task.WhenAny(fresh,receipt)==fresh&&!fresh.IsCompletedSuccessfully&&!receipt.IsCompleted)
            await Task.WhenAny(receipt,Task.Delay(600,token));
        if(receipt.IsCompleted&&!fresh.IsCompletedSuccessfully&&!token.IsCancellationRequested&&
           Take(version,account) is {} late){
            opening.Cancel();
            _=DisposeUnused(fresh);
            return (late,true);
        }
        return (await fresh,false);
    }
    static async Task DisposeUnused(Task<WebSocket> opening){
        // A handshake may complete concurrently with cancellation.
        try{(await opening.ConfigureAwait(false))?.Dispose();}catch{}
    }
    internal static Uri Endpoint(Options o)=>ServiceSpec.Endpoint(o);
    internal static Dictionary<string,string> Headers(CloudVendor vendor,string key,Options config=null)=>ServiceSpec.Headers(vendor,key,config);
    public static async Task<WebSocket> Connect(Options options,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        if(!Profiles.Allows(Local.Current,options))throw new OperationCanceledException();
        return await OpenAccount(options,token);
    }
    internal static async Task<WebSocket> OpenAccount(Options options,CancellationToken token){
        var socket=new ClientWebSocket();
        try {
            socket.Options.KeepAliveInterval=Timeout.InfiniteTimeSpan;
            socket.Options.CollectHttpResponseDetails=true;
            var endpoint=Endpoint(options);
            foreach(var (name,value) in Headers(options.Provider,Profiles.Key(options),options))socket.Options.SetRequestHeader(name,value);
            await socket.ConnectAsync(endpoint,Pool,token).ConfigureAwait(false);
            return socket;
        }catch {
            var status=socket.HttpStatusCode;
            socket.Dispose();
            if(status==HttpStatusCode.Unauthorized||status==HttpStatusCode.Forbidden)
                throw new ProviderFailure(options.Provider.Label()+"未接受密钥，请检查密钥和服务权限。");
            if(status==HttpStatusCode.PaymentRequired)throw new ProviderFailure(options.Provider.Label()+"额度不足，请检查账号余额。");
            if(status==HttpStatusCode.TooManyRequests)
                throw new ProviderFailure(options.Provider.Label()+"请求频率已达上限，请稍后再试。");
            throw;
        }
    }
    static async Task Open(ClientWebSocket socket,CancellationToken token) {
        // A HEAD in progress must never block a real session.
        await socket.ConnectAsync(Ws,Pool,token).ConfigureAwait(false);
    }
    public static async Task<int> Benchmark() {
        var sw=Stopwatch.StartNew();
        await WarmOnce();long cold=sw.ElapsedMilliseconds;
        using var socket=new ClientWebSocket();socket.Options.CollectHttpResponseDetails=true;
        using var timeout=new CancellationTokenSource(10000);sw.Restart();
        try{await Open(socket,timeout.Token);}catch(WebSocketException){}
        var warm=sw.ElapsedMilliseconds;
        File.WriteAllText("network-test.txt",$"HEAD={cold}ms WS={warm}ms status={(int)socket.HttpStatusCode}");
        return socket.HttpStatusCode==HttpStatusCode.Unauthorized?0:23;
    }
}
