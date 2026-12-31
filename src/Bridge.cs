using System.IO.MemoryMappedFiles;
using System.Diagnostics;
using System.Runtime.InteropServices;

// No network port, shared files or resident helper. Objects live in this Windows logon session.
// The only shared payload is a fixed-length array of counters. No strings or command lines.
sealed class Bridge:IDisposable {
    const string Prefix=@"Local\ZhongVoice_2_";
    public const string Reload="Reload",Clear="Clear",Settings="Settings",Activate="Activate",Changed="Changed",Ready="Ready",Active="Active";
    const string Counters=Prefix+"Counters51";
    const int IssueOffset=49+Routes.Count*5,HealthOffset=IssueOffset+4,CaptureOffset=HealthOffset+Routes.Count*2,Count=CaptureOffset+3;
    const int MapBytes=65536,MaxRows=(MapBytes/8-Count-2)/3;
    public static int Issue;
    internal static (string title,string advice) Diagnosis(int code,bool en)=>(code,en) switch{
        (1,true)=>("E01 · App blocked","Review app rules and inherited restrictions."),
        (1,false)=>("E01 · 应用禁止听写","查看应用规则及继承的输入权限。"),
        (2,true)=>("E02 · Focus unconfirmed","Run the input field check. Keep the caret in an editable field."),
        (2,false)=>("E02 · 未确认可编辑焦点","点击检测输入框，在目标输入框内停留，确认光标可见。"),
        (3,true)=>("E03 · Write rejected","Check that both apps run with matching privileges."),
        (3,false)=>("E03 · 目标未接受写入","检查目标应用与 VoxH 的权限级别是否一致。"),
        (4,true)=>("E04 · Microphone","Check input permissions, selected device and mute state."),
        (4,false)=>("E04 · 麦克风","检查录音权限、当前设备和静音状态，然后测试收音。"),
        (5,true)=>("E05 · Connection lost","Check network and test the selected account connection."),
        (5,false)=>("E05 · 网络连接中断","确认网络可用，再测试当前账号的连接。"),
        (6,true)=>("E06 · Backup account used","Test the primary account and check its timeout."),
        (6,false)=>("E06 · 已切换备用服务","检查主账号的连接和等待时间。"),
        (7,true)=>("E07 · Switched to offline","Check cloud connectivity."),
        (7,false)=>("E07 · 云端故障，切换本地","检查云端连接。"),
        (8,true)=>("E08 · Account or service","Check the selected model, key, quota and service permissions."),
        (8,false)=>("E08 · 账号或服务商","检查所选模型、密钥、额度和服务权限。"),
        (9,true)=>("E09 · Invalid response","Check the provider protocol and model."),
        (9,false)=>("E09 · 服务响应异常","检查服务商协议和模型是否匹配。"),
        (10,true)=>("E10 · Audio send stalled","Check network upload and proxy stability."),
        (10,false)=>("E10 · 音频发送停滞","检查网络上传和代理连接是否稳定。"),
        (11,true)=>("E11 · Transcript timeout","Check speech language and first-result timeout."),
        (11,false)=>("E11 · 等待识别结果超时","核对听写语言及账号的等待时间。"),
        (12,true)=>("E12 · Local recognition","Check local model files or the loopback service."),
        (12,false)=>("E12 · 本地识别异常","检查离线模型文件或本机服务是否已启动。"),
        (13,true)=>("E13 · Protected input","Use an enabled, writable, non-password field."),
        (13,false)=>("E13 · 输入受保护","请选择已启用、可编辑的非密码输入框。"),
        (14,true)=>("E14 · API access denied","Check the API key and model permissions."),
        (14,false)=>("E14 · 公网 API 拒绝访问","检查 API Key 和模型权限。"),
        (15,true)=>("E15 · API rate limit","Check quota or wait before retrying."),
        (15,false)=>("E15 · 公网 API 限流","检查额度或稍后重试。"),
        (16,true)=>("E16 · API connection","Check the network and HTTPS address."),
        (16,false)=>("E16 · 公网 API 连接失败","检查网络及 HTTPS 地址。"),
        (17,true)=>("E17 · API timeout","Check latency or use local recognition."),
        (17,false)=>("E17 · 公网 API 超时","检查响应速度或切换到本地识别。"),
        (18,true)=>("E18 · API request rejected","Check the model name and transcription URL."),
        (18,false)=>("E18 · 公网 API 请求被拒绝","检查模型和转写地址。"),
        (19,true)=>("E19 · Invalid API response","Check the transcription response format."),
        (19,false)=>("E19 · 公网 API 返回格式异常","检查是否返回带 text 字段的 JSON。"),
        (20,true)=>("E20 · Empty API response","Check the model and language."),
        (20,false)=>("E20 · 公网 API 没有返回文字","检查模型和识别语言。"),
        (21,true)=>("E21 · API backlog","Check network latency. Text already written was kept."),
        (21,false)=>("E21 · 公网 API 积压","请检查网络延迟，已保留写入的文字。"),
        _=>(en?"No issue this run":"本次运行未记录异常","")
    };
    public static string LastIssue=>Diagnosis(Issue,Language.English).title;
    readonly List<EventWaitHandle> events=new();
    readonly List<RegisteredWaitHandle> listeners=new();
    MemoryMappedFile map;
    int serial;
    public static string EnginePath=>Path.Combine(AppContext.BaseDirectory,"VoxH.exe");
    public static string PanelPath=>Path.Combine(AppContext.BaseDirectory,"VoxH.Settings.exe");
    public static bool Signal(string name){
        try{
            if(!EventWaitHandle.TryOpenExisting(Prefix+name,out var handle))return false;
            using(handle)return handle.Set();
        }catch{return false;}
    }
    public EventWaitHandle Flag(string name) {
        var value=new EventWaitHandle(false,EventResetMode.ManualReset,Prefix+name);
        value.Reset();events.Add(value);return value;
    }
    public static bool Check(string name){
        try{
            if(!EventWaitHandle.TryOpenExisting(Prefix+name,out var handle))return false;
            using(handle)return handle.WaitOne(0);
        }catch{return false;}
    }
    public void Listen(string name,Control target,Action action){
        var evt=new EventWaitHandle(false,EventResetMode.AutoReset,Prefix+name);
        events.Add(evt);
        listeners.Add(ThreadPool.RegisterWaitForSingleObject(evt,(_,_)=>{
            try{if(!target.IsDisposed)target.BeginInvoke(()=>{if(!target.IsDisposed)action();});}
            catch(InvalidOperationException){}
        },null,Timeout.Infinite,false));
    }
    public static void Launch(string program,string arg="") {
        using var p=Process.Start(new ProcessStartInfo(program,arg){
            UseShellExecute=false,WorkingDirectory=AppContext.BaseDirectory,CreateNoWindow=true
        });
    }
    public void Publish(){
        try{
            map??=MemoryMappedFile.CreateOrOpen(Counters,MapBytes);
            using var view=map.CreateViewAccessor();
            int stamp=++serial;
            var speed=Metrics.Speed;var total=Metrics.All;var s=Metrics.Last;
            long[] nums={
                total.Sessions,total.Characters,total.AudioMs,total.TokensIn,total.TokensOut,total.Billed,
                s?.Focus??0,s?.Mic??0,s?.Connected??0,s?.Ready??0,s?.Heard??0,s?.Written??0,
                s?.Speech??0,s?.AudioMs??0,s?.Characters??0,s?.Bill?.Input??-1,s?.Bill?.Output??-1,
                s?.Retried==true?1:0,speed.Median,Metrics.StorageError?1:0,s==null?0:1,s?.Reused==true?1:0,
                total.Offline,total.Switched,total.RemoteMs,total.Restarts,
                s?.Cloud==true?1:0,s?.Offline==true?1:0,s?.LocalReady??0,s?.CloudMs??0,s?.Reopens??0,
                speed.Count,speed.P90,speed.Worst,speed.Second,speed.Third,speed.Silent,speed.Missing,speed.Blocked,
                speed.Cold,speed.Reused,speed.ColdP90,speed.ReusedP90,s?.Sequence??0,s?.Blocked==true?1:0,s?.Corrections??0,s?.Streaming==true?1:0,(int)(s?.Provider??CloudVendor.Qwen),total.OtherCloud
            };
            nums=nums.Concat(Metrics.Comparison.SelectMany(r=>new[]{r.Count,r.Median,r.P90,r.Failed,r.Spread})).Append((long)Issue).Append((long)(s?.Reason??Handoff.None)).Append((long)(s?.Swaps??0)).Append(s?.Failed==true?1L:0L)
                .Concat(Metrics.Comparison.SelectMany(r=>new long[]{r.LastSuccess,r.Streak})).Append((long)(s?.Capture??CapturePath.Unknown)).Append(s?.Server==true?1L:0L).Append((long)(s?.Parts??1)).ToArray();
            if(nums.Length!=Count)throw new InvalidDataException("Counter layout");
            var accounts=Metrics.Accounts.Take(MaxRows).ToArray();
            nums=nums.Append((long)accounts.Length).Concat(accounts.SelectMany(a=>new[]{a.Count,a.Median,a.Failed})).ToArray();
            view.Write(0,-stamp);
            Thread.MemoryBarrier();view.WriteArray(8,nums,0,nums.Length);Thread.MemoryBarrier();
            view.Write(0,stamp);
            Signal(Changed);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public static bool Fetch(){
        try {
            using var source=MemoryMappedFile.OpenExisting(Counters,MemoryMappedFileRights.Read);
            using var view=source.CreateViewAccessor(0,MapBytes,MemoryMappedFileAccess.Read);
            long[] n=new long[Count];
            for(int i=0;i<3;i++){
                int a=view.ReadInt32(0);Thread.MemoryBarrier();
                view.ReadArray(8,n,0,n.Length);
                long count=view.ReadInt64(8*(Count+1));
                if(count is <0 or >MaxRows)continue;
                long[] data=new long[3*count];
                if(data.Length>0)view.ReadArray(8*(Count+2),data,0,data.Length);
                Thread.MemoryBarrier();
                if(a<=0||view.ReadInt32(0)!=a)continue;
                var total=new Totals(n[0],n[1],n[2],n[3],n[4],n[5],n[22],n[23],n[24],n[25],n[48]);
                Sample sample=n[20]==0?null:new(n[6],n[7],n[8],n[9],n[10],n[11],n[12],n[13],
                    (int)n[14],n[15]<0?null:new Usage(n[15],n[16]),n[17]==1,n[21]==1,n[26]==1,n[27]==1,n[28],n[29],(int)n[30],n[43],n[44]==1,(int)n[45],n[46]==1,(CloudVendor)n[47],n[IssueOffset+3]==1,(Handoff)n[IssueOffset+1],(int)n[IssueOffset+2],(CapturePath)n[CaptureOffset],n[CaptureOffset+1]==1,(int)n[CaptureOffset+2]);
                var speed=new Latency(n[31],n[18],n[32],n[33],n[34],n[35],n[36],n[37],n[38],n[39],n[40],n[41],n[42]);
                var rows=Enumerable.Range(0,Routes.Names.Length).Select(i=>{
                    int j=49+i*5,k=HealthOffset+i*2;
                    return new RouteRow(n[j],n[j+1],n[j+2],n[j+3],n[j+4],n[k],(int)n[k+1]);
                }).ToArray();
                Issue=(int)n[IssueOffset];
                var accounts=Enumerable.Range(0,(int)count).Select(i=>new AccountRow(data[3*i],data[3*i+1],data[3*i+2])).ToArray();
                Metrics.Receive(total,sample,speed,n[19]==1,rows,accounts);return true;
            }
        }catch{}
        return false;
    }
    public void Dispose(){
        foreach(var listener in listeners)listener.Unregister(null);
        foreach(var evt in events)evt.Dispose();
        map?.Dispose();
    }
}
