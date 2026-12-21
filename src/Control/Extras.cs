using System.Net.NetworkInformation;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text;

sealed partial class WebSettingsForm {
    readonly CancellationTokenSource closed=new();
    CancellationTokenSource measuring;
    bool probing;
    bool inspecting;
    async void CheckField(){
        if(inspecting)return;
        if(renderMode){Post(new{type="fieldResult",note="预览模式不检测其他窗口"});return;}
        inspecting=true;
        string note="检测未完成，请重试。";
        using var child=new System.Diagnostics.Process{StartInfo=new(Bridge.EnginePath,"/inspect-field"){
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8}};
        bool started=false;
        try{
            started=child.Start();
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
            limit.CancelAfter(7400);
            await child.WaitForExitAsync(limit.Token);
            if(child.ExitCode==0){
                string result=await child.StandardOutput.ReadToEndAsync(limit.Token);
                if(result.Length>0)note=result;
            }
        }catch{
            try{if(started&&!child.HasExited)child.Kill();}catch{}
        }finally{
            inspecting=false;
            if(!closed.IsCancellationRequested&&!IsDisposed)Post(new{type="fieldResult",note});
        }
    }
    async void RunMicrophone(){
        if(renderMode)return;
        if(measuring!=null||Bridge.Check(Bridge.Active)){
            Post(new{type="micDone",ok=false,note="麦克风正在使用，请先结束听写，稍后再试。"});return;
        }
        using var source=measuring=CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
        var progress=new Progress<float>(n=>{if(!source.IsCancellationRequested)Post(new{type="level",level=n});});
        try{
            var ok=await Task.Run(()=>MicSample.Measure(((IProgress<float>)progress).Report,source.Token));
            if(!source.IsCancellationRequested)Post(new{type="micDone",ok,note=ok?"已收到清晰的声音":"未检测到说话声，请检查麦克风或静音键"});
        }catch{if(!closed.IsCancellationRequested)Post(new{type="micDone",ok=false,note="无法使用麦克风，请检查 Windows 麦克风权限"});}
        finally{measuring=null;}
    }
    async void InspectDevice(bool save){
        if(renderMode)return;
        var input=await Task.Run(CaptureDevice.Read);
        if(IsDisposed)return;
        var o=Local.Current;
        bool engine=Bridge.Check(Bridge.Ready);
        var data=new Dictionary<string,string>{
            ["VoxH"]=typeof(WebSettingsForm).Assembly.GetName().Version.ToString(3),
            ["Windows"]=Environment.OSVersion.Version.ToString(),
            ["后台与 Win + H"]=engine?"已就绪":"未就绪",
            ["设置通信"]=engine&&Bridge.Fetch()?"正常":"未连接",
            ["默认麦克风"]=input.Id==null?"无可用设备":input.Muted?"已静音":"已找到",
            ["本机网络接口"]=NetworkInterface.GetIsNetworkAvailable()?"已连接":"未连接",
            ["当前识别"]=o.Mode==RecognitionMode.Offline?"仅本地":Profiles.Primary(o).Provider.Label(),
            ["密钥文件"]=Local.Configured?"已配置":"未配置",
            ["离线组件"]=Local.Available()?"文件齐全":"未安装完整",
            ["开机启动"]=Startup.Enabled?"已配置":"已关闭",
            ["最近首字"]=Sample.Ms(Metrics.Last?.FromSpeech??0),
            ["最近识别路径"]=Metrics.Last?.RouteNote??"暂无记录",
            ["最近分段耗时"]=Metrics.Last?.TimingNote??"暂无记录",
            ["最近连接"]=Sample.Ms(Metrics.Last?.Connected??0),
            ["写入检查"]=Bridge.Check(Bridge.Active)?"听写中":"在试写窗口验证",
            ["最近异常"]=Bridge.LastIssue
        };
        if(save){
            using var dialog=new SaveFileDialog{Filter="JSON|*.json",FileName="VoxH-diagnostics.json",RestoreDirectory=true};
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try{File.WriteAllText(dialog.FileName,JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}),new UTF8Encoding(false));}
            catch{Post(new{type="saveError",message="诊断报告写入失败。"});}
        }
        Post(new{type="report",data});
    }
    async void TestService(JsonNode msg){
        if(renderMode||probing)return;
        probing=true;
        string note;
        try{
            var raw=ParseOptions(msg["options"],false);
            string id=(string)msg["id"];
            var route=Profiles.Resolve(raw,id);
            if(route.Provider==CloudVendor.Custom&&!route.ValidEndpoint())throw new InvalidDataException();
            string entered=((string)msg["key"]??"").Trim();
            string key;
            if(entered.Length==0){
                var original=Profiles.Resolve(initial,id);
                if(original.Provider!=route.Provider||route.Provider==CloudVendor.Custom&&original.Binding()!=route.Binding())
                    throw new InvalidDataException();
                key=Profiles.Key(original);
            }else key=entered;
            note=await ServiceSpec.Probe(route,key,closed.Token);
        }catch{note="请核对密钥、服务地址和模型。变更服务后需重填密钥。";}
        finally{probing=false;}
        if(!IsDisposed)Post(new{type="probeResult",note,id=(string)msg["id"]});
    }
}
