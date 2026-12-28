using System.Net.NetworkInformation;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text;

sealed partial class WebSettingsForm {
    readonly CancellationTokenSource closed=new();
    CancellationTokenSource measuring;
    bool probing;
    bool testingLocal;
    static byte[] ProbeWave(bool sample){
        if(!sample)return LocalEndpoint.Wave(new byte[32000]);
        using var stream=typeof(WebSettingsForm).Assembly.GetManifestResourceStream("VoxH.sample")??throw new InvalidDataException();
        byte[] pcm=new byte[stream.Length];
        stream.ReadExactly(pcm);
        return LocalEndpoint.Wave(pcm);
    }
    // Only the fixed synthetic fixture is compared. Never put provider output in reports or settings.
    static string SampleOutcome(string text){
        if(string.IsNullOrWhiteSpace(text))return "empty";
        string plain=new(text.Where(c=>!char.IsWhiteSpace(c)&&!char.IsPunctuation(c)).ToArray());
        return plain=="今天测试语音输入"?"match":"different";
    }
    async void TestLocal(JsonNode msg){
        if(testingLocal||renderMode)return;
        testingLocal=true;
        string note="";
        object result=null;
        try{
            bool sample=(bool?)msg["sample"]==true;
            var cfg=ParseOptions(msg["options"],false);
            if(sample&&!cfg.PublicApi())throw new InvalidDataException();
            if(sample&&Bridge.Check(Bridge.Active)){
                note=Language.English?"Stop dictation before testing.":"请先停止听写，再测试样句。";
                return;
            }
            if(cfg.PublicApi()!=((bool?)msg["api"]==true))throw new InvalidDataException();
            LocalEndpoint.Validate(cfg);
            var key=((string)msg["serverKey"]??"").Trim();
            if(key.Length==0&&(bool?)msg["removeServerKey"]!=true)key=LocalEndpoint.Read(cfg);
            using var http=new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler{
                AllowAutoRedirect=false,UseProxy=false}){Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=65536};
            var wav=ProbeWave(sample);
            // The sample is Mandarin, even if the user normally dictates in English.
            var timer=System.Diagnostics.Stopwatch.StartNew();
            var text=await LocalEndpoint.Request(http,sample?cfg with{SpeechLanguage=0}:cfg,key,wav,closed.Token);
            if(sample){
                long ms=timer.ElapsedMilliseconds;
                if(!string.IsNullOrEmpty(key))text=text.Replace(key,"••••",StringComparison.Ordinal);
                result=new{status=SampleOutcome(text),ms,text=text.Length>160?text[..160]+"…":text};
            }else note=cfg.PublicApi()?"公网 API 已响应。":"本机服务已响应。";
        }catch(Exception error){note=LocalEndpoint.Failure(error,(bool?)msg["api"]==true);}
        finally{testingLocal=false;if(!IsDisposed)Post(new{type="localTestResult",note,result,api=(bool?)msg["api"]==true,revision=(int?)msg["revision"]});}
    }
    string lastReport;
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
    async void ListMicrophones(int revision){
        if(renderMode){
            Post(new{type="micList",revision,systemMic="fixture-1",inputs=new[]{new MicChoice("fixture-1","Microphone Array"),new MicChoice("fixture-2","USB Audio")}});
            return;
        }
        try{
            var inputs=await Task.Run(CaptureDevice.ListInputs);
            string systemMic=await Task.Run(()=>CaptureDevice.Read().Id);
            if(!closed.IsCancellationRequested)Post(new{type="micList",revision,inputs,systemMic});
        }catch{if(!IsDisposed)Post(new{type="micList",revision,inputs=Array.Empty<MicChoice>()});}
    }
    async void RunMicrophone(JsonNode msg){
        string preferred=(string)msg["captureId"]??"";
        int test=(int?)msg["test"]??0;
        bool speech=(bool?)msg["speech"]??true;
        if(renderMode)return;
        if(measuring!=null||Bridge.Check(Bridge.Active)){
            Post(new{type="micDone",test,ok=false,note="麦克风正在使用，请先结束听写，稍后再试。"});return;
        }
        using var source=measuring=CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
        var progress=new Progress<float>(n=>{if(!source.IsCancellationRequested)Post(new{type="level",test,level=n});});
        try{
            var info=await Task.Run(()=>CaptureDevice.Read(preferred));
            if(source.IsCancellationRequested)return;
            if(info.Id==null||info.Muted){
                Post(new{type="micDone",test,ok=false,note=info.Muted?"麦克风已静音，取消静音后可继续。":"未找到麦克风，请检查连接并刷新设备。"});
                return;
            }
            var options=ParseOptions(msg["options"],false);
            MicPreset.Validate(options.Devices);
            var d=MicPreset.Find(options,info.Id);
            var ok=await Task.Run(()=>MicSample.Measure(((IProgress<float>)progress).Report,source.Token,preferred,d?.Speech??speech,new FrameFilter(options.Denoise,d)));
            if(!source.IsCancellationRequested)Post(new{type="micDone",test,ok,note=ok?"已收到清晰的声音":"未检测到说话声，请检查麦克风或静音键"});
        }catch{if(!closed.IsCancellationRequested)Post(new{type="micDone",test,ok=false,note="无法使用麦克风，请检查 Windows 麦克风权限"});}
        finally{measuring=null;}
    }
    async void InspectDevice(bool save){
        if(renderMode)return;
        var input=await Task.Run(()=>CaptureDevice.Read(Local.Current.CaptureId));
        if(IsDisposed)return;
        var o=Local.Current;
        bool engine=Bridge.Check(Bridge.Ready);
        bool linked=engine&&Bridge.Fetch();
        var diagnosis=Bridge.Diagnosis(linked?Bridge.Issue:0,Language.English);
        var data=new Dictionary<string,string>{
            ["VoxH"]=typeof(WebSettingsForm).Assembly.GetName().Version.ToString(3),
            ["Windows"]=Environment.OSVersion.Version.ToString(),
            ["后台与 Win + H"]=engine?"已就绪":"未就绪",
            ["设置通信"]=linked?"正常":"未连接",
            ["听写建议"]=!linked?"请重新启动后台引擎。":input.Id==null?"未找到麦克风，请检查连接并刷新设备。":input.Muted?"麦克风已静音，取消静音后可继续。":Metrics.Last?.Advice??"请打开试写窗口，按快捷键试说一句话。",
            [o.CaptureId.Length==0?"默认麦克风":"指定麦克风"]=input.Id==null?"无可用设备":input.Muted?"已静音":"已找到",
            ["本机网络接口"]=NetworkInterface.GetIsNetworkAvailable()?"已连接":"未连接",
            ["当前识别"]=o.PublicApi()?"公网 API":o.UseServer()?"本机服务":o.Mode==RecognitionMode.Offline?"仅本地":Profiles.Primary(o).Provider.Label(),
            ["密钥文件"]=o.UseServer()?(LocalEndpoint.HasKeyFor(o)?"已配置":"可选密钥"):Local.Configured?"已配置":"未配置",
            ["离线组件"]=Local.Available()?"文件齐全":"未安装完整",
            ["开机启动"]=Startup.Enabled?"已配置":"已关闭",
            ["最近首字"]=Sample.Ms(Metrics.Last?.FromSpeech??0),
            ["最近收音方式"]=Metrics.Last?.CaptureNote??"暂无记录",
            ["最近识别路径"]=Metrics.Last?.RouteNote??"暂无记录",
            ["最近分段耗时"]=Metrics.Last?.TimingNote??"暂无记录",
            ["识别分段"]=(Metrics.Last?.Parts??0).ToString(),
            ["最近连接"]=Sample.Ms(Metrics.Last?.Connected??0),
            ["写入检查"]=Bridge.Check(Bridge.Active)?"听写中":"在试写窗口验证",
            ["最近异常"]=linked?diagnosis.title:"未连接"
        };
        if(diagnosis.advice.Length>0)data[Language.English?"Suggested fix":"异常处理建议"]=diagnosis.advice;
        if(Language.English)data=data.ToDictionary(p=>Language.T(p.Key),p=>Language.T(p.Value));
        if(save){
            using var dialog=new SaveFileDialog{Filter="JSON|*.json",FileName="VoxH-diagnostics.json",RestoreDirectory=true};
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try{File.WriteAllText(dialog.FileName,JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}),new UTF8Encoding(false));}
            catch{Post(new{type="saveError",message="诊断报告写入失败。"});}
        }
        // Copy only the already reviewed allow-list, never arbitrary WebView content.
        lastReport=string.Join(Environment.NewLine,data.Select(x=>x.Key+"  "+x.Value));
        Post(new{type="report",data});
    }
    async void TestService(JsonNode msg){
        if(renderMode||probing)return;
        probing=true;
        string note;
        try{
            var raw=ParseOptions(msg["options"],false);
            if(raw.Mode==RecognitionMode.Offline||!OnlineAllowed){
                Post(new{type="probeResult",note=Language.English?"Save an online mode and stop dictation first.":"请先保存联网模式并结束听写。",id=(string)msg["id"]});return;
            }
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
