using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

sealed partial class WebSettingsForm : Form {
    const int DwmUseImmersiveDarkMode = 20, DwmCaptionColor = 35, DwmTextColor = 36;
    bool guideVisible;
    bool loadingEmbeddedPage;
    string embedded;
    // Use the native renderer so these always match the actual floating overlay.
    static string CapsuleOptions(){
        var buttons=new StringBuilder();
        foreach(var (theme,label) in Indicator.Styles.OrderByDescending(t=>Indicator.Styled(t.Theme))){
            const int scale=2;
            var size=Indicator.FaceSize(theme);
            using var bitmap=Indicator.Base(scale,theme);
            using(var g=Graphics.FromImage(bitmap))
                Indicator.Content(g,scale,1,.24,Phase.Listening,theme);
            using var png=new MemoryStream();
            bitmap.Save(png,System.Drawing.Imaging.ImageFormat.Png);
            string image=Convert.ToBase64String(png.GetBuffer(),0,(int)png.Length);
            buttons.Append($"""
                <button class="capsule-opt" type="button" data-capsule="{(int)theme}" data-width="{size.Width}" data-height="{size.Height}">
                  <span class="capsule-stage" aria-hidden="true"><img alt="" draggable="false" width="{bitmap.Width/scale}" height="{bitmap.Height/scale}" src="data:image/png;base64,{image}"></span>
                  <span>{label}</span>
                </button>
                """);
        }
        return buttons.ToString();
    }
    void LoadPage(){
        loadingEmbeddedPage=true;
        using var code=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("VoxH.five.js"),Encoding.UTF8);
        string page=Language.T(embedded).Replace("/*five*/",code.ReadToEnd());
        web.NavigateToString(Language.English?page.Replace("lang=\"zh-CN\"","lang=\"en\""):page);
    }
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    static readonly JsonSerializerOptions JsonOpts = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    static string ThemeFile => Path.Combine(Local.Home, "ui-theme.txt");

    readonly bool renderMode;
    Options initial;
    readonly WebView2 web = new() { Dock = DockStyle.Fill };
    TaskCompletionSource<bool> webReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    TaskCompletionSource<bool> renderStepDone;
    TaskCompletionSource<JsonNode> renderSave;
    Indicator previewBar;
    bool playing;
    string uiTheme;

    protected override bool ShowWithoutActivation => renderMode;

    public WebSettingsForm(Icon icon, bool renderMode = false) {
        this.renderMode = renderMode;
        initial = renderMode ? new Options(Words: Language.English?"code ex=Codex\nanti gravity=Antigravity":"科德克斯=Codex\r\n反重力=Antigravity") : Local.Current;
        uiTheme = LoadUiTheme();
        guideVisible = !renderMode && Local.FirstUse;

        Icon = icon;
        Text = "VoxH";
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ApplyWindowChrome();

        Controls.Add(web);
        HandleCreated += (_, _) => ApplyWindowChrome();
        Load += (_, _) => PositionWindowCentered();
        DpiChanged += (_, e) => { if (!IsDisposed) BeginInvoke(() => { if (!IsDisposed) ApplyWindowScale(e.DeviceDpiNew, recenter: false); }); };
        Shown += async (_, _) => await InitWebViewAsync();
        Deactivate += (_, _) => { previewBar?.Hide(); playing = false; };
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        if (!renderMode) Metrics.Changed += OnMetricsChanged;
    }

    void PositionWindowCentered() {
        var screen = Screen.FromPoint(Cursor.Position);
        if (Screen.FromControl(this).DeviceName != screen.DeviceName) {
            Location = screen.WorkingArea.Location;
        }
        ApplyWindowScale(DeviceDpi, recenter: true, targetScreen: screen);
    }

    void ApplyWindowScale(int dpi, bool recenter, Screen targetScreen = null) {
        float scale = Math.Max(1f, dpi / 96f);
        var area = (targetScreen ?? Screen.FromControl(this)).WorkingArea;
        int w = Math.Min((int)Math.Round(900 * scale), Math.Max(780, area.Width - 48));
        int h = Math.Min((int)Math.Round(640 * scale), Math.Max(540, area.Height - 64));
        MinimumSize = new Size(
            Math.Min((int)Math.Round(780 * scale), area.Width - 48),
            Math.Min((int)Math.Round(540 * scale), area.Height - 64));
        ClientSize = new Size(w, h);
        if (recenter) {
            int x = area.Left + Math.Max(0, (area.Width - Width) / 2);
            int y = area.Top + Math.Max(0, (area.Height - Height) / 2);
            Location = new Point(x, y);
        }
    }

    static bool IsSystemAppsDark() {
        if (SystemInformation.HighContrast) return SystemColors.Window.GetBrightness() < 0.5f;
        try {
            var val = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1);
            return val is int mode && mode == 0;
        } catch {
            return false;
        }
    }

    static string LoadUiTheme() {
        try {
            if (File.Exists(ThemeFile)) {
                string raw = File.ReadAllText(ThemeFile).Trim().ToLowerInvariant();
                if (raw is "system" or "light" or "dark") return raw;
            }
        } catch { }
        return "system";
    }

    static void SaveUiTheme(string mode) {
        try {
            if (mode is not ("system" or "light" or "dark")) return;
            Local.Put(ThemeFile, Encoding.UTF8.GetBytes(mode));
        } catch { }
    }

    bool ResolvedDark => uiTheme == "dark" || (uiTheme == "system" && IsSystemAppsDark());

    void ApplyWindowChrome() {
        bool dark = ResolvedDark;
        Color canvas = guideVisible
            ? (dark ? Color.FromArgb(25,25,24) : Color.FromArgb(248,247,243))
            : (dark ? Color.FromArgb(25,25,25) : Color.FromArgb(250,249,246));
        BackColor = canvas;
        try { web.DefaultBackgroundColor = canvas; } catch { }
        if (IsHandleCreated) {
            int flag = dark ? 1 : 0;
            try {
                DwmSetWindowAttribute(Handle, DwmUseImmersiveDarkMode, ref flag, sizeof(int));
                if (OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)) {
                    int caption = SystemInformation.HighContrast ? -1 : ColorTranslator.ToWin32(canvas);
                    int ink = SystemInformation.HighContrast ? -1 : dark ? 0xEBEFEF : 0x1F2121;
                    DwmSetWindowAttribute(Handle, DwmCaptionColor, ref caption, sizeof(int));
                    DwmSetWindowAttribute(Handle, DwmTextColor, ref ink, sizeof(int));
                }
            } catch (DllNotFoundException) { }
        }
    }

    void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) {
        if (IsDisposed || !IsHandleCreated) return;
        try {
            BeginInvoke(() => {
                if (IsDisposed) return;
                ApplyWindowChrome();
                Post(new { type = "systemTheme", dark = IsSystemAppsDark() });
            });
        } catch { }
    }

    void OnMetricsChanged() {
        if (IsDisposed || !IsHandleCreated) return;
        try {
            BeginInvoke(() => {
                if (!IsDisposed) Post(new { type = "metrics", metrics = BuildMetricsPayload() });
            });
        } catch { }
    }

    async Task InitWebViewAsync() {
        try {
            string userData = renderMode
                ? Path.Combine(Path.GetTempPath(), "VoxH-Render-WV2")
                : Path.Combine(Local.Home, "SettingsWebView2");
            Directory.CreateDirectory(userData);

            var env = await CoreWebView2Environment.CreateAsync(null, userData);
            await web.EnsureCoreWebView2Async(env);

            var s = web.CoreWebView2.Settings;
            s.AreDevToolsEnabled = false;
            s.IsStatusBarEnabled = false;
            s.IsZoomControlEnabled = false;
            s.AreBrowserAcceleratorKeysEnabled = false;
            s.AreDefaultContextMenusEnabled = true;

            s.IsPasswordAutosaveEnabled = false;
            s.IsGeneralAutofillEnabled = false;

            web.CoreWebView2.NavigationStarting += (_, e) => {
                e.Cancel = !loadingEmbeddedPage || !(e.Uri == "about:blank" || e.Uri.StartsWith("data:text/html", StringComparison.OrdinalIgnoreCase));
                loadingEmbeddedPage = false;
            };
            web.CoreWebView2.NewWindowRequested += (_, e) => e.Handled = true;
            web.CoreWebView2.WebMessageReceived += OnWebMessage;

            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("VoxH.ui.html")
                ?? throw new InvalidOperationException("Missing embedded UI resource.");
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string Asset(string name){
                using var a=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("VoxH."+name),Encoding.UTF8);
                return a.ReadToEnd();
            }
            embedded=reader.ReadToEnd().Replace("<!--capsule-options-->",CapsuleOptions()).Replace("/*welcome-styles*/",Asset("welcome.css")).Replace("/*features*/",Asset("soundfield.js")+"\n"+Asset("features.js"));
            LoadPage();

            if (renderMode) {
                await RunRenderCaptureAsync();
            }
        } catch (Exception ex) {
            if (renderMode) {
                Environment.ExitCode=17;
                File.WriteAllText("ui-state.txt","FAIL "+ex.GetType().Name+" "+ex.Message);
            }
            if (!renderMode) {
                MessageBox.Show(this,
                    Language.T("无法初始化 WebView2 设置界面，请确认系统已安装 Microsoft Edge WebView2 运行时。\n\n") + ex.Message,
                    "VoxH", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            Close();
        }
    }

    void Post(object payload) {
        if (IsDisposed || web.CoreWebView2 == null) return;
        try {
            string body=JsonSerializer.Serialize(payload,JsonOpts);
            // High-frequency mic level updates carry only numbers; skip re-parsing and translation.
            bool level=body.StartsWith("{\"type\":\"level\",",StringComparison.Ordinal);
            if(Language.English&&!level&&JsonNode.Parse(body) is JsonObject msg){
                void Translate(JsonNode node){
                    if(node is JsonObject obj)foreach(var k in obj.Select(p=>p.Key).ToArray()){
                        if(obj[k] is JsonValue v&&v.TryGetValue<string>(out var str))obj[k]=Language.T(str);
                        else Translate(obj[k]);
                    }else if(node is JsonArray arr)foreach(var n in arr)Translate(n);
                }
                Translate(msg["metrics"]);
                foreach(string key in new[]{"message","note","error","summary"})
                    if(msg[key] is JsonValue v&&v.TryGetValue<string>(out var str))msg[key]=Language.T(str);
                if((bool?)msg["isError"]==true&&msg["text"]!=null)msg["text"]=Language.T((string)msg["text"]);
                body=msg.ToJsonString(JsonOpts);
            }
            web.CoreWebView2.PostWebMessageAsJson(body);
        } catch { }
    }

    void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e) {

        if (e.Source != "about:blank") return;
        JsonNode root;
        try { root = JsonNode.Parse(e.WebMessageAsJson); } catch { return; }
        string type = (string)root?["type"];
        if (string.IsNullOrEmpty(type)) return;

        switch (type) {
            case "compare":if(!renderMode)CompareModels(root);break;
            case "stopCompare":comparison?.Cancel();break;
            case "findReleases":if(!renderMode)FindReleases((bool?)root["preview"]==true);break;
            case "downloadRelease":case "skipVersion":if(!renderMode)DownloadRelease(root);break;
            case "stopDownload":download?.Cancel();break;
            case "copyReport":
                if(!renderMode&&lastReport!=null){
                    try{Clipboard.SetText(lastReport);Post(new{type="reportCopy",ok=true});}
                    catch{Post(new{type="reportCopy",ok=false});}
                }
                break;
            case "testLocal":
                if(!renderMode)TestLocal(root);
                break;
            case "displayLanguage":
                try{
                    Language.Select((bool?)root["english"]==true,renderMode);
                    if(!renderMode)Bridge.Signal("Language");
                    LoadPage();
                }catch{Post(new{type="saveError",message="保存失败，请检查文件权限。"});}
                break;
            case "ready":
                SendInitialState();
                break;
            case "rendered":
                webReady.TrySetResult(true);
                renderStepDone?.TrySetResult(true);
                break;
            case "guideVisibility":
                guideVisible = (bool?)root["visible"] == true;
                ApplyWindowChrome();
                break;
            case "setUiTheme":
                string mode = (string)root["mode"] ?? "system";
                if (mode is "system" or "light" or "dark") {
                    uiTheme = mode;
                    if (!renderMode) SaveUiTheme(mode);
                    ApplyWindowChrome();
                }
                break;
            case "tryPhrase":
                try{
                    var cfg=ParseOptions(root["options"],false);
                    var word=(string)root["word"]??"";
                    string expansion=new PhraseBook(Profiles.Primary(cfg)).Match(word,true);
                    Post(new{type="phraseResult",text=expansion??Language.T("未匹配，请单独输入完整口令。")});
                }catch(FormatException ex){Post(new{type="phraseResult",text=Language.T(ex.Message)});}
                break;
            case "tryRule":
                HandleTryRule(root);
                break;
            case "diagnostics":InspectDevice((bool?)root["export"]==true);break;
            case "testService":TestService(root);break;
            case "micList":ListMicrophones((int?)root["revision"]??0);break;
            case "testMic":RunMicrophone(root);break;
            case "fullEdition":
                if(!renderMode)try{
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/zhong23e/VoxH/releases/latest"){UseShellExecute=true});
                }catch{MessageBox.Show(this,Language.T("无法启动系统浏览器，请查看使用指南。"),"VoxH");}
                break;
            case "keyHelp":
                if(renderMode)break;
                string url=(int?)root["vendor"] switch{
                    0=>"https://platform.qianwenai.com/home/api-keys",
                    1=>"https://docs.volcengine.com/docs/doubao-voice/bidirectional-streaming-automatic-speech-recognition-websocket?lang=zh",
                    2=>"https://console.deepgram.com/",
                    _=>null
                };
                if(url!=null)try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});}
                catch{MessageBox.Show(this,Language.T("无法启动系统浏览器，请查看使用指南。"),"VoxH");}
                break;
            case "stopMic":measuring?.Cancel();break;
            case "inspect-field":CheckField();break;
            case "practice":if(!renderMode)Bridge.Signal("Practice");break;
            case "wordFile":
                if(!renderMode) WordFile((string)root["action"],(string)root["words"]??"");
                break;
            case "addRule":
                HandleAddRule(root);
                break;
            case "preview":
                _ = HandlePreviewAsync(ParseOptions(root["options"], false));
                break;
            case "clearStats":
                if (!renderMode) {
                    if (!Bridge.Signal(Bridge.Clear)) Metrics.Clear();
                    Post(new { type = "metrics", metrics = BuildMetricsPayload() });
                }
                break;
            case "save":
                HandleSave(root);
                break;
            case "cancel":
                Close();
                break;
        }
    }

    void SendInitialState(bool saved=false) {
        string version = Assembly.GetExecutingAssembly().GetName().Version is { } v
            ? $"{v.Major}.{v.Minor}.{v.Build}"
            : "5.0.1";
        int initialTab = !Local.Configured && !renderMode && initial.Mode == RecognitionMode.Cloud ? 1 : 0;
        Post(new {
            type = "init", saved,
            version,
            initialTab,
            openUpdates=!renderMode&&Environment.GetCommandLineArgs().Contains("/updates"),
            preview = renderMode,
            firstUse = !renderMode && Local.FirstUse,
            commandDefaults=VoiceActions.Defaults,englishCommands=VoiceActions.EnglishDefaults,hasServerKey=!renderMode&&LocalEndpoint.HasKeyFor(initial with{Mode=RecognitionMode.Offline}),
            hasApiKey=!renderMode&&LocalEndpoint.HasKeyFor(initial with{Mode=RecognitionMode.Api}),
            onlineFeed = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Any(a=>a.Key=="UpdateFeed"&&!string.IsNullOrEmpty(a.Value)),
            managed = renderMode || File.Exists(Path.Combine(AppContext.BaseDirectory,"sq.version")) && File.Exists(Path.Combine(AppContext.BaseDirectory,"..","Update.exe")),
            uiTheme,
            systemDark = IsSystemAppsDark(),
            startup = renderMode || Startup.Enabled,
            configured = renderMode || Local.Configured,
            keyStatus = renderMode ? new[]{true,true,false,false} : Enum.GetValues<CloudVendor>().Select(Local.HasKey).ToArray(),
            localAvailable = Local.Available(),
            license = Local.License(),
            options = ToOptionsDto(initial),
            metrics = BuildMetricsPayload()
        });
    }

    static object ToOptionsDto(Options o) => new {
        devices=o.Devices??[],previewUpdates=o.PreviewUpdates,gitHubUpdates=o.GitHubUpdates,correctionKey=o.CorrectionKey,
        shortcut=o.Shortcut,finishKey=o.FinishKey,keepHistory=o.KeepHistory,
        localFinish=o.LocalFinish,apiFinish=o.ApiFinish,
        accounts=Profiles.List(o),accountId=o.AccountId,backups=o.Backups??[],cloudFallback=o.CloudFallback,
        appRules=o.AppRules??[],voiceCommands=o.VoiceCommands,commandMap=o.CommandMap,quickPhrases=o.QuickPhrases,phraseMap=o.PhraseMap,
        speechLanguage=o.SpeechLanguage,localServer=o.LocalServer,serverUrl=o.ServerUrl,serverModel=o.ServerModel,apiUrl=o.ApiUrl,apiModel=o.ApiModel,
        chime = o.Chime,
        periods = o.Periods,
        polish = o.Polish,
        theme = (int)o.Theme,
        place = (int)o.Place,
        offsetX = o.OffsetX,
        offsetY = o.OffsetY,
        volume = o.Volume,
        softCue = o.SoftCue,
        motion = o.Motion, refraction = o.Refraction,
        compact = o.Compact,
        innerCommas = o.InnerCommas,
        commas = o.Commas,
        questions = o.Questions,
        exclamations = o.Exclamations,
        units = o.Units,
        symbols = o.Symbols,
        builtIn = o.BuiltIn,
        words = o.Words ?? "",
        sendWords = o.SendWords,
        saveStats = o.SaveStats,
        micMode = (int)o.MicMode,
        silence = o.Silence,
        stable = o.Stable,
        dialect = o.Dialect,
        fast = o.Fast,
        warmIdle = o.Fast && o.WarmIdle,
        mode = (int)o.Mode,
        failoverMs = o.FailoverMs,
        quietSeconds = o.QuietSeconds,
        denoise = o.Denoise,
        captureId=o.CaptureId,
        speechCapture = o.SpeechCapture,
        smartApps = o.SmartApps,
        stopOnEnter = o.StopOnEnter,
        stopOnBackspace = o.StopOnBackspace,
        continueOnSend = o.ContinueOnSend,
        followFields = o.FollowFields,
        learn = o.Learn,
        gameMode = o.GameMode,
        retryMic = o.RetryMic,
        undo = o.Undo,
        recovery = o.Recovery,
        rescue = o.Rescue,
        spacing = o.Spacing,
        streaming = o.Streaming,
        customUrl=o.CustomUrl, customModel=o.CustomModel, customProtocol=o.CustomProtocol, autoUpdate=o.AutoUpdate,
        provider = (int)o.Provider,
        universalInput = o.UniversalInput
    };

    Options ParseOptions(JsonNode node, bool positionEdited) {
        bool B(string k, bool d) => node?[k]?.GetValue<bool>() ?? d;
        int I(string k, int d) => node?[k]?.GetValue<int>() ?? d;
        string S(string k, string d) => node?[k]?.GetValue<string>() ?? d;
        var o = initial;
        bool fast = B("fast", o.Fast);
        bool warm = fast && B("warmIdle", o.WarmIdle);
        return new Options(
            SpeechLanguage:I("speechLanguage",o.SpeechLanguage),LocalServer:B("localServer",o.LocalServer),
            ApiUrl:S("apiUrl",o.ApiUrl),ApiModel:S("apiModel",o.ApiModel),
            LocalFinish:B("localFinish",o.LocalFinish),ApiFinish:B("apiFinish",o.ApiFinish),
            ServerUrl:S("serverUrl",o.ServerUrl),ServerModel:S("serverModel",o.ServerModel),
            Devices:node?["devices"]?.Deserialize<MicPreset[]>(JsonOpts)??o.Devices,
            PreviewUpdates:B("previewUpdates",o.PreviewUpdates),GitHubUpdates:B("gitHubUpdates",o.GitHubUpdates),CorrectionKey:B("correctionKey",o.CorrectionKey),
            Shortcut:S("shortcut",o.Shortcut),FinishKey:B("finishKey",o.FinishKey),KeepHistory:B("keepHistory",o.KeepHistory),
            Accounts:node?["accounts"]?.Deserialize<VoiceAccount[]>(JsonOpts)??o.Accounts,AccountId:S("accountId",o.AccountId),
            CloudFallback:B("cloudFallback",o.CloudFallback),Backups:node?["backups"]?.Deserialize<string[]>(JsonOpts)??o.Backups,
            AppRules:node?["appRules"]?.Deserialize<AppRule[]>(JsonOpts)??o.AppRules,
            VoiceCommands:B("voiceCommands",o.VoiceCommands),CommandMap:S("commandMap",o.CommandMap),Guided:true,
            QuickPhrases:B("quickPhrases",o.QuickPhrases),PhraseMap:S("phraseMap",o.PhraseMap),
            Chime: B("chime", o.Chime),
            Periods: B("periods", o.Periods),
            Polish: B("polish", o.Polish),
            Theme: (GlassTheme)I("theme", (int)o.Theme),
            Place: (Placement)I("place", (int)o.Place),
            OffsetX: I("offsetX", o.OffsetX),
            OffsetY: I("offsetY", o.OffsetY),
            Volume: I("volume", o.Volume),
            SoftCue: B("softCue", o.SoftCue),
            Motion: B("motion", o.Motion), Refraction: B("refraction", o.Refraction),
            Compact: B("compact", o.Compact),
            InnerCommas: B("innerCommas",o.InnerCommas),
            Commas: B("commas", o.Commas),
            Questions: B("questions", o.Questions),
            Exclamations: B("exclamations", o.Exclamations),
            Units: B("units", o.Units),
            Symbols: B("symbols", o.Symbols),
            BuiltIn: B("builtIn", o.BuiltIn),
            Words: S("words", o.Words),
            SendWords: B("sendWords", o.SendWords),
            SaveStats: B("saveStats", o.SaveStats),
            MicMode: (CaptureMode)I("micMode", (int)o.MicMode),
            Silence: I("silence", o.Silence),
            Stable: B("stable", o.Stable),
            Dialect: B("dialect", o.Dialect),
            Fast: fast,
            WarmIdle: warm,
            Mode: (RecognitionMode)I("mode", (int)o.Mode),
            FailoverMs: I("failoverMs", o.FailoverMs),
            QuietSeconds: I("quietSeconds", o.QuietSeconds),
            Denoise: B("denoise", o.Denoise),
            CaptureId:S("captureId",o.CaptureId),
            SpeechCapture: B("speechCapture", o.SpeechCapture),
            SmartApps: B("smartApps", o.SmartApps),
            StopOnEnter: B("stopOnEnter", o.StopOnEnter),
            StopOnBackspace: B("stopOnBackspace", o.StopOnBackspace),
            ContinueOnSend: B("continueOnSend", o.ContinueOnSend),
            FollowFields: B("followFields", o.FollowFields),
            Learn: B("learn", o.Learn),
            GameMode: B("gameMode", o.GameMode),
            RetryMic: B("retryMic", o.RetryMic),
            Undo: B("undo", o.Undo),
            Recovery: B("recovery", o.Recovery),
            Rescue: B("rescue", o.Rescue),
            Spacing: B("spacing", o.Spacing),
            Streaming: B("streaming", o.Streaming),
            CustomUrl:S("customUrl",o.CustomUrl).Trim(), CustomModel:S("customModel",o.CustomModel).Trim(),
            CustomProtocol:I("customProtocol",o.CustomProtocol), AutoUpdate:B("autoUpdate",o.AutoUpdate),
            Provider: (CloudVendor)I("provider", (int)o.Provider),
            UniversalInput: B("universalInput", o.UniversalInput)
        ) { Pin = positionEdited ? null : initial.Pin }.Normalize();
    }

    object BuildMetricsPayload() {
        var totals = renderMode ? new Totals() : Metrics.All;
        var last = renderMode
            ? new Sample(31,84,290,427,640,661,173,3160,12,null,true,Swaps:1)
            : Metrics.Last;
        var speed = renderMode ? new Latency() : Metrics.Speed;

        int durationSec = (int)Math.Min(totals.AudioMs / 1000, int.MaxValue);
        string durText = durationSec < 60 ? $"{durationSec} 秒" : $"{durationSec / 60} 分 {durationSec % 60} 秒";
        string priceText = totals.Billed == 0 ? "—" : $"¥{totals.Price:0.00000}";

        string[] labels = {
            "输入框就绪",
            "麦克风就绪",
            last?.Offline == true ? "本地就绪" : last?.Reused == true ? "复用连接" : last?.Retried == true ? "重连成功" : "连接成功",
            "云端就绪",
            "首个结果",
            "首次上屏"
        };
        long[] vals = {
            last?.Focus ?? 0,
            last?.Mic ?? 0,
            last?.Offline == true ? last.LocalReady : last?.Connected ?? 0,
            last?.Ready ?? 0,
            last?.Heard ?? 0,
            last?.Written ?? 0
        };
        long max = Math.Max(vals.Max(), 1);
        var bars = new object[vals.Length];
        for (int i = 0; i < vals.Length; i++) {
            double pct = vals[i] > 0 ? Math.Max(2.0, vals[i] * 100.0 / max) : 0;
            bars[i] = new { label = labels[i], pct = Math.Round(pct, 1), text = Sample.Ms(vals[i]) };
        }

        string lastFoot = last==null ? "完成一次听写后，这里会显示各阶段耗时。" :
            $"{last.RouteNote} · 开口到首字 {Sample.Ms(last.FromSpeech)}";
        string totalsFoot = $"仅云端 {totals.Sessions - totals.Offline - totals.Switched} · 仅本地 {totals.Offline} · 断线接续 {totals.Switched} · 千问回执 {totals.Billed}/{totals.Sessions - totals.Offline - totals.OtherCloud} · 输入/输出 {totals.TokensIn:N0}/{totals.TokensOut:N0}";
        string billingNote = !renderMode&&Metrics.StorageError
            ? "统计文件写入失败，请检查本地权限"
            : "只估算千问回执费用。其他服务用量请查看对应平台账单。";

        return new {
            accounts = AccountStats.Slots(initial).Select((o,i)=>new{
                id=Profiles.Id(o),stats=renderMode?(i==0?new AccountRow(12,523,1):null):Metrics.Accounts.ElementAtOrDefault(i)
            }).ToDictionary(x=>x.id,x=>x.stats),
            routes = (renderMode?Routes.Summary(null):Metrics.Comparison).Select((row,i)=>new {
                label=Routes.Names[i], count=row.Count, median=Sample.Ms(row.Median), p90=Sample.Ms(row.P90),
                latest=Sample.Ms(row.LastSuccess),health=row.Count==0?"—":row.Streak>0?$"连续 {row.Streak} 次失败":"成功",
                spread=row.Count-row.Failed>=2?$"{row.Spread:N0} ms":"—",
                failure=row.Count>0?$"{row.Count-row.Failed}/{row.Count} · {100.0*(row.Count-row.Failed)/row.Count:0.#}%":"—"
            }).ToArray(),
            sessions = $"{totals.Sessions:N0}",
            characters = $"{totals.Characters:N0}",
            duration = durText,
            price = priceText,
            lastTitle = last == null ? "最近一次听写" : "最近一次 · " + last.Route,
            speedSummary = $"开口到首字 中位 {Sample.Ms(speed.Median)} · P90 {Sample.Ms(speed.P90)}",
            bars,
            lastFoot,
            timings=last?.TimingNote??"",
            totalsFoot,
            billingNote,
            detail = new {
                count = speed.Count,
                median = Sample.Ms(speed.Median),
                p90 = Sample.Ms(speed.P90),
                worst = Sample.Ms(speed.Worst),
                second = Sample.Ms(speed.Second),
                third = Sample.Ms(speed.Third),
                cold = Sample.Ms(speed.Cold),
                coldP90 = Sample.Ms(speed.ColdP90),
                reused = Sample.Ms(speed.Reused),
                reusedP90 = Sample.Ms(speed.ReusedP90),
                silent = speed.Silent,
                missing = speed.Missing,
                blocked = speed.Blocked,
                lastSpeech = Sample.Ms(last?.Speech ?? 0),
                lastCorrections = last?.Corrections ?? 0
            }
        };
    }

    void HandleTryRule(JsonNode root) {
        try {
            var raw = ParseOptions(root["options"], false);
            string app = (string)root["trialApp"] ?? "";
            bool search = app == "msedge:search";
            if(search)app="msedge";
            var cfg=Profiles.Primary(Profiles.RouteFor(raw,app));
            if(app.Length>0)cfg=Lexicon.ForApp(cfg,app,search);
            var lex = new Lexicon(cfg);
            string trial = (string)root["trialText"] ?? "";
            string summary = $"自定义 {lex.PersonalCount} 条" + (cfg.SendWords && cfg.Provider == CloudVendor.Qwen && cfg.UsesCloudAccounts() ? $" · 云端热词 {lex.Vocabulary.Count} 条" : " · 仅本机处理");
            string text = Profiles.Blocked(cfg,app) ? Language.T("此应用已禁止听写") : trial.Length == 0 ? Language.T(summary) : new StreamText(cfg, lex).Format(trial, true);
            Post(new { type = "tryRuleResult", text, summary, isError = false });
        } catch (InvalidDataException) {
            Post(new { type = "tryRuleResult", text = Language.English?"Check the account in app rules.":"请检查应用规则中的账号。", isError = true });
        } catch (FormatException ex) {
            Post(new { type = "tryRuleResult", text = ex.Message, isError = true });
        }
    }

    void HandleAddRule(JsonNode root) {
        string left = ((string)root["left"] ?? "").Trim();
        string right = ((string)root["right"] ?? "").Trim();
        if (left == "" && right == "") return;

        var cfg = ParseOptions(root["options"], false);
        string line = left == "" ? right : right == "" ? left : left + "=" + right;
        string nextWords = (cfg.Words ?? "").TrimEnd();
        if (nextWords != "") nextWords += Environment.NewLine;
        nextWords += line;

        try {
            _ = new Lexicon(cfg with { Words = nextWords });
            Post(new { type = "addRuleResult", ok = true, words = nextWords });
        } catch (FormatException ex) {
            Post(new { type = "addRuleResult", ok = false, error = ex.Message });
        }
    }

    void WordFile(string action,string words){
        try {
            if(action=="import"){
                using var open=new System.Windows.Forms.OpenFileDialog { Filter=Language.T("UTF-8 文本|*.txt"),Title=Language.T("合并个人词典"),RestoreDirectory=true };
                if(open.ShowDialog(this)!=DialogResult.OK)return;
                if(new FileInfo(open.FileName).Length>256*1024)throw new FormatException("请选择小于 256 KB 的词典。");
                var result=Lexicon.Merge(words,File.ReadAllText(open.FileName,new UTF8Encoding(false,true)));
                Post(new{type="wordResult",words=result.text, note=$"新增 {result.added} 条，跳过 {result.skipped} 条重复原词。保存后生效。"});
            } else if(action=="export"){
                _=new Lexicon(new(Words:words));
                using var save=new System.Windows.Forms.SaveFileDialog { Filter=Language.T("UTF-8 文本|*.txt"),FileName=Language.English?"VoxH-dictionary.txt":"VoxH-词典.txt",RestoreDirectory=true };
                if(save.ShowDialog(this)!=DialogResult.OK)return;
                File.WriteAllText(save.FileName,words,new UTF8Encoding(false));
                Post(new{type="wordResult",note="已导出个人词典。"});
            }
        }catch(Exception ex){Post(new {type="saveError",message=ex is FormatException?ex.Message:"词典文件读写失败，请检查文件权限和 UTF-8 编码。"});}
    }

    async Task HandlePreviewAsync(Options cfg) {
        if (playing) return;
        playing = true;
        Post(new { type = "previewState", playing = true });
        using var view = new Indicator();
        previewBar = view;
        var meter = new Meter();
        try {
            Cue.Play(true, cfg);
            int anchorW = Math.Max(260, ClientSize.Width - 260);
            var anchor = new Rectangle(PointToScreen(new Point(220, Math.Max(120, ClientSize.Height - 136))), new Size(anchorW, 45));
            view.Start(Handle, cfg, meter, anchor, allowLens:!renderMode);
            for (int i = 0; i < 34 && !IsDisposed && playing; i++) {
                meter.Level = (float)(0.58 + 0.42 * Math.Sin(i * 0.67));
                if(cfg.Theme==GlassTheme.Record)meter.Bytes=i*78*32;
                if (i == 5) view.State(Phase.Listening);
                if (i == 15) view.State(Phase.Offline);
                if (i == 22) view.State(Phase.Editing);
                if (i == 28) { view.State(Phase.Finishing); Cue.Play(false, cfg); }
                await Task.Delay(78);
            }
        } finally {
            playing = false;
            previewBar = null;
            if (!IsDisposed) Post(new { type = "previewState", playing = false });
        }
    }

    // Only commit the visible endpoint. Hidden drafts must never retarget or remove a saved key.
    static Options PrepareEndpoint(Options saved,Options draft,JsonNode root,Dictionary<string,byte[]> edits){
        if(draft.PublicApi()){
            LocalEndpoint.Prepare(saved,draft,((string)root["apiKey"]??"").Trim(),(bool?)root["removeApiKey"]==true,edits);
            return draft with{LocalServer=saved.LocalServer,ServerUrl=saved.ServerUrl,ServerModel=saved.ServerModel};
        }
        draft=draft with{ApiUrl=saved.ApiUrl,ApiModel=saved.ApiModel};
        if(!draft.LocalServer)return draft with{ServerUrl=saved.ServerUrl,ServerModel=saved.ServerModel};
        LocalEndpoint.Prepare(saved,draft,((string)root["serverKey"]??"").Trim(),(bool?)root["removeServerKey"]==true,edits);
        return draft;
    }

    void HandleSave(JsonNode root) {
        if (renderMode) {
            renderSave?.TrySetResult(root["options"]);
            return;
        }
        try {
            bool positionEdited = root["positionEdited"]?.GetValue<bool>() ?? false;
            bool startup = root["startup"]?.GetValue<bool>() ?? Startup.Enabled;

            string pendingLeft = ((string)root["pendingLeft"] ?? "").Trim();
            string pendingRight = ((string)root["pendingRight"] ?? "").Trim();

            var next = ParseOptions(root["options"], positionEdited);
            var endpointEdits=new Dictionary<string,byte[]>();
            next=PrepareEndpoint(initial,next,root,endpointEdits);
            if(next.CaptureId.Length>0&&initial.CaptureId!=next.CaptureId&&!CaptureDevice.ListInputs().Any(x=>x.Id==next.CaptureId)){
                Post(new { type="saveError",tab=5,field="device-id",message="未找到麦克风，请检查连接并刷新设备。" });return;
            }
            if (pendingLeft != "" || pendingRight != "") {
                string line = pendingLeft == "" ? pendingRight : pendingRight == "" ? pendingLeft : pendingLeft + "=" + pendingRight;
                string merged = (next.Words ?? "").TrimEnd();
                if (merged != "") merged += Environment.NewLine;
                merged += line;
                next = next with { Words = merged };
            }

            _ = new Lexicon(next);

            try{Profiles.CheckRules(next);}
            catch(FormatException ex){Post(new{type="saveError",tab=4,message=ex.Message});return;}
            try{
                var customRoutes=(next.AppRules??[]).Where(r=>r.Enabled&&r.Route!=""&&r.Mode!="block")
                    .Select(r=>Profiles.Primary(Profiles.RouteFor(next,r.Process)));
                foreach(var route in Profiles.Chain(next).Concat(customRoutes)){
                    if(route.VoiceCommands)_=new VoiceActions(route.CommandMap,route.English());
                    if(route.QuickPhrases)_=new PhraseBook(route);
                }
            }catch(FormatException ex){
                bool phrase=ex.Message.Contains("快捷短语");
                Post(new {type="saveError",tab=phrase?4:2,field=phrase?"phrases-map":"commands-map",message=ex.Message});
                return;
            }
            var extra=Profiles.Changes(initial,next,root["accountKeys"]?.Deserialize<Dictionary<string,string>>()??new());
            foreach(var entry in endpointEdits)extra.Add(entry.Key,entry.Value);
            var edits = new Dictionary<CloudVendor,string>();
            if (root["keys"] is not JsonArray changes || changes.Count != Enum.GetValues<CloudVendor>().Length)
                throw new InvalidDataException();
            foreach (CloudVendor vendor in Enum.GetValues<CloudVendor>()) {
                var value = changes[(int)vendor];
                if (value == null) continue;
                if (value is JsonObject obj && (bool?)obj["remove"] == true) { edits[vendor] = null; continue; }
                string key = ((string)value ?? "").Trim();
                if (!Local.ValidKey(key)) {
                    Post(new { type = "saveError", tab = 1, message = vendor.Label() + " 的 API Key 格式无效，请检查长度和空格。" });
                    return;
                }
                edits[vendor] = key;
            }
            const CloudVendor custom=CloudVendor.Custom;
            bool changed=initial.Binding()!=next.Binding();
            if ((next.UsesCloudAccounts() && next.Provider==custom && string.IsNullOrEmpty(next.AccountId) || changed && (next.CustomUrl!="" || next.CustomModel!="") ||
                 edits.GetValueOrDefault(custom)!=null) && !next.ValidEndpoint()) {
                Post(new { type="saveError",tab=1, message="自定义服务需要完整的 wss:// 地址（不含参数、密码或片段）和有效的模型名或资源 ID。" });
                return;
            }
            if (changed && Local.HasKey(custom) && !edits.ContainsKey(custom)) {
                Post(new { type="saveError",tab=1,message="自定义地址、模型或鉴权方式已变更。请重新输入自定义密钥，或移除旧密钥。" });
                return;
            }
            bool Available(Options o)=>!string.IsNullOrEmpty(o.AccountId)||(edits.TryGetValue(o.Provider,out var draft)?draft!=null:Local.HasKey(o.Provider));
            bool enabled=Available(Profiles.Primary(next));
            foreach(var rule in next.AppRules??[]){
                if(!rule.Enabled||rule.Mode=="block"||rule.Route=="")continue;
                var preferred=Profiles.Primary(Profiles.RouteFor(next with{Mode=RecognitionMode.Auto},rule.Process));
                if(preferred.Mode==RecognitionMode.Offline?(!preferred.UseServer()&&!Local.Available()):
                   !Available(preferred)||preferred.Provider==custom&&!preferred.ValidEndpoint()){
                    Post(new{type="saveError",tab=4,message=Language.English?"Check the model or account selected in App rules.":"请检查应用规则中指定的模型或账号是否可用。"});return;
                }
            }
            if(next.CloudFallback&&next.Mode==RecognitionMode.Auto){
                var order=Profiles.Chain(next).ToArray();
                if(order.Length<2||order.Any(x=>!Available(x)))throw new ArgumentException("请为主账号和至少一个不同的备用账号配置密钥，或关闭备用云端。");
            }
            if (next.Mode == RecognitionMode.Offline && !next.UseServer() && !Local.Available()) {
                Post(new { type = "saveError", tab = 1, message = "当前缺少离线模型，无法开启仅本地模式。" });
                return;
            }
            if (!enabled && next.UsesCloudAccounts() &&
                (next.Mode == RecognitionMode.Cloud || !Local.Available() ||
                (next.Provider != initial.Provider && !edits.ContainsKey(next.Provider)))) {
                Post(new { type = "saveError", tab = 1, field = "inp-apikey",
                    message = "请填写" + next.Provider.Label() + "的 API Key，或选择已配置的服务。" });
                return;
            }
            if (startup != Startup.Enabled) Startup.Set(startup);
            if(Local.FirstUse)Language.Select(Language.English);
            Local.SaveKeys(Local.Home, edits, () => Local.Save(next),next.Binding(),extra);
            if (positionEdited && File.Exists(CapsulePosition.FileName)) {
                File.Delete(CapsulePosition.FileName);
            }
            if (!Bridge.Signal(Bridge.Reload)) {
                if (next.SaveStats != initial.SaveStats) Metrics.Persist(next.SaveStats);
                Bridge.Launch(Bridge.EnginePath, "/quiet");
            }
            initial=Local.Current;
            SendInitialState(saved:true);
            if((bool?)root["practice"]==true)Bridge.Signal("Practice");
        } catch (ArgumentException ex) {
            Post(new{type="saveError",tab=1,message=ex.Message});
        } catch (FormatException ex) {
            Post(new { type = "saveError", tab = 4, field = "inp-words", message = ex.Message });
        } catch {
            Post(new { type = "saveError", message = "保存失败，请检查密钥、启动快捷方式和本地写入权限。" });
        }
    }

    async Task RunRenderCaptureAsync() {
        await webReady.Task.WaitAsync(TimeSpan.FromSeconds(12));

        async Task Capture(string file, string theme, int tab, string modal = null) {
            renderStepDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            uiTheme=theme;
            ApplyWindowChrome();
            Post(new { type = "renderStep", theme, tab, modal });
            try{await renderStepDone.Task.WaitAsync(TimeSpan.FromSeconds(8));}
            catch(TimeoutException){throw new TimeoutException("Settings page did not render "+file);}
            await Task.Delay(modal?.StartsWith("guide")==true?560:tab==0?425:220);
            if(modal?.StartsWith("guide")==true){
                var expected = ResolvedDark ? Color.FromArgb(25,25,24) : Color.FromArgb(248,247,243);
                var surface = await web.CoreWebView2.ExecuteScriptAsync("getComputedStyle(document.getElementById('guide')).backgroundColor");
                if(!guideVisible || BackColor!=expected || surface!=$"\"rgb({expected.R}, {expected.G}, {expected.B})\"")
                    throw new InvalidDataException($"Theme mismatch {theme} {surface} {BackColor}");
                if(OperatingSystem.IsWindowsVersionAtLeast(10,0,22000)&&!SystemInformation.HighContrast &&
                    DwmGetWindowAttribute(Handle,DwmCaptionColor,out int value,sizeof(int))==0 &&
                    value!=ColorTranslator.ToWin32(expected))throw new InvalidDataException($"Caption mismatch {theme} {value}");
            }
            using var fs = File.Create(file);
            try{await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs).WaitAsync(TimeSpan.FromSeconds(15));}
            catch(TimeoutException){throw new TimeoutException("WebView capture timed out for "+file);}
        }

        // All helper requests remain blocked in render mode. Exercise the real
        // modal handlers with fixture accounts and local response messages.
        if(await Frame("""
            (()=>{
              const el=id=>document.getElementById(id);
              if(el("account-stats").hidden||!el("account-stats").textContent.includes("523 ms"))return false;
              el("compare").click();
              el("compare-b").value=el("compare-a").value;
              document.querySelector("#modal-foot .btn-primary").click();
              if(!el("compare-warning").textContent||el("compare").disabled)return false;
              el("compare-b").value="1";
              document.querySelector("#modal-foot .btn-primary").click();
              el("stop-compare").click();
              return el("compare").disabled&&!el("stop-compare").hidden;
            })()
            """)!="true")throw new InvalidDataException("Comparison guard");
        Post(new{type="modelResults",results=Array.Empty<object>(),cancelled=true});
        Post(new{type="availableVersions",error=true});
        Post(new{type="report",data=new{VoxH="5.0.1"}});
        await Task.Delay(140);
        if(await Frame("""
            (()=>{
              const el=id=>document.getElementById(id);
              return el("stop-compare").hidden&&!el("compare").disabled&&el("compare-results").textContent.length>0&&
                !el("check-gh").disabled&&!el("release-channel").disabled&&el("release-hint").textContent.length>0&&
                !el("report-copy").disabled&&el("diag-results").textContent.includes("5.0.1");
            })()
            """)!="true")throw new InvalidDataException("Cancel or retry state");
        await Frame("['release-hint','compare-results','diag-results'].forEach(id=>document.getElementById(id).replaceChildren());document.getElementById('report-copy').disabled=true;true");
        if(await Frame("matchMedia('(prefers-reduced-motion: reduce)').matches")=="false"){
            const string position="getComputedStyle(document.querySelector('.wing svg')).transform";
            await Task.Delay(240);
            var beforeWave=await Frame(position);
            await Task.Delay(350);
            if(beforeWave==await Frame(position))throw new InvalidDataException("Shortcut motion did not start");
            await Frame("document.querySelector('.wave-toggle').click();true");
            await Task.Delay(120);
            var still=await Frame(position);
            await Task.Delay(240);
            if(still!=await Frame(position))throw new InvalidDataException("Shortcut motion did not pause");
            await Frame("document.querySelector('.wave-toggle').click();true");
        }
        for (int i = 0; i < 6; i++) {
            await Capture($"Settings-Light-{i}.png", "light", i);
            if(await Frame("Math.abs(document.querySelector('.nav-cursor').getBoundingClientRect().top-document.querySelector('.nav-item.active').getBoundingClientRect().top)<1.5")!="true")
                throw new InvalidDataException("Navigation indicator");
        }
        for (int i = 0; i < 6; i++) {
            await Capture($"Settings-Dark-{i}.png", "dark", i);
        }
        if(await Frame(Language.T("""
            (()=>{
              const el=id=>document.getElementById(id);
              for(const [key,label,initial,hint,normal,changed] of [
                ["stopOnEnter","回车结束听写",true,"enter","停止听写，回车照常生效","在原输入框继续听写"],
                ["stopOnBackspace","退格结束听写",false,"back","删除并继续听写","删除并停止听写"],
                ["continueOnSend","点击发送后继续听写",false,"send","停止听写","确认发送按钮和原输入框后继续"],
                ["followFields","切换输入框后继续听写",true,"field","同窗口内确认新输入框后继续","切换输入框时停止听写"]
              ]){
                const toggle=el("sw-"+key);
                const matches=(on,text)=>toggle.getAttribute("aria-checked")===String(on)&&
                  el(hint+"-hint").textContent===text&&el("sw-learn").disabled===(key==="stopOnBackspace"&&on);
                if(toggle.getAttribute("aria-label")!==label||!matches(initial,normal))return false;
                toggle.click();
                if(!matches(!initial,changed))return false;
                toggle.click();
                if(!matches(initial,normal))return false;
              }
              return true;
            })()
            """))!="true")throw new InvalidDataException("Dictation switches, correction availability or shortcut hints");
        if(await Frame("""
         (()=>{
            const el=id=>document.getElementById(id);
            const mode=id=>document.querySelector('[data-style="'+id+'"]');
            const enabled=id=>el("sw-"+id).getAttribute("aria-checked")==="true";
            if(!mode("chat")||!el("sw-periods").getAttribute("aria-label"))return false;
            mode("inner").click();
            if(enabled("periods")||!enabled("commas")||enabled("questions")||enabled("exclamations")||mode("inner").getAttribute("aria-pressed")!=="true")return false;
            el("sw-questions").click();el("sw-questions").click();
            if(mode("inner").getAttribute("aria-pressed")==="true")return false;
            mode("writing").click();
            if(!enabled("periods")||!enabled("commas"))return false;
            mode("plain").click();
            if(enabled("periods")||enabled("commas")||enabled("questions")||enabled("exclamations"))return false;
            el("sw-commas").click();
            if(document.querySelector('[data-style][aria-pressed=true]'))return false;
            mode("chat").click();
            if(enabled("periods")||!enabled("commas")||!enabled("questions")||!enabled("exclamations"))return false;
            const list=el("device-id"),retry=document.querySelector('[data-toggle-row="retryMic"]');
            if(list.options.length!==3)return false;
            list.value="fixture-2";list.dispatchEvent(new Event("change"));
            if(retry.hidden||list.value!=="fixture-2")return false;
            const extra=el("dictation-key");
            if(!extra||extra.value||[...extra.options].some(o=>["Ctrl+Alt+F8","Ctrl+Alt+F9"].includes(o.value)))return false;
            extra.value="Ctrl+Shift+J";extra.dispatchEvent(new Event("change"));
            for(const id of ["finish-key","keep-history"]){
              if(el(id).getAttribute("aria-checked")!=="false")return false;
              el(id).click();if(el(id).getAttribute("aria-checked")!=="true")return false;el(id).click();
            }
            if(extra.value!=="Ctrl+Shift+J")return false;
            extra.value="";extra.dispatchEvent(new Event("change"));
            el("preset").click();el("mic-gain").value="150";el("mic-filter").value="1";
            document.querySelector('#modal-foot .btn-primary').click();
            if(!el("profile-note").textContent.includes("150%"))return false;
            el("correction-key").click();if(!el("teach-hint").hidden)return false;el("correction-key").click();
            el("gh-check").click();if(el("gh-check").getAttribute("aria-checked")!=="true")return false;el("gh-check").click();
            list.value="";list.dispatchEvent(new Event("change"));
            if(retry.hidden||el("profile-note").textContent.includes("150%"))return false;
            const wrap=document.querySelector('[data-select="quietSeconds"]'),t=wrap.querySelector(".select-trigger");
            t.focus();t.dispatchEvent(new KeyboardEvent("keydown",{key:"ArrowDown",bubbles:true}));
            if(!document.activeElement.matches(".select-opt.active"))return false;
            document.activeElement.dispatchEvent(new KeyboardEvent("keydown",{key:"Escape",bubbles:true}));
            return document.activeElement===t&&!wrap.classList.contains("open");
         })()
         """)!="true")throw new InvalidDataException("Microphone, punctuation or keyboard controls");
        await Frame("document.querySelector('[data-style=inner]').click();true");
        await Capture("Mic-preset.png","light",5,"micPreset");
        await Capture("Inner-commas.png","light",2);
        await Frame("document.querySelector('[data-style=chat]').click();true");
        await Frame("document.querySelector('.keys').click();true");
        await Capture("Shortcut-help.png","light",0);
        await Frame("document.querySelector('.keys').click();true");
        await Capture("More-keys.png","light",0,"moreKeys");
        var normalSize=ClientSize;
        var factor=DeviceDpi/96f;
        ClientSize=new Size((int)Math.Round(780*factor),(int)Math.Round(540*factor));
        try{
            for(int page=0;page<6;page++){
                await Capture($"Compact-{page}.png","light",page);
                var overflow=await Frame("""
                    (()=>{
                       const main=document.getElementById("main-scroll");
                       const nodes=[...document.querySelectorAll(".page.active button,.page.active input,.page.active select,.page.active .seg,.footer button")];
                       const bad=nodes.filter(n=>n.offsetWidth&&n.getBoundingClientRect().right>main.getBoundingClientRect().right+1);
                       return bad.map(n=>n.id||n.className).join("|");
                    })()
                    """);
                if(overflow!="\"\"")throw new InvalidDataException($"Compact page {page} clipped {overflow}");
            }
            if(await Frame("""
                (()=>{
                  const wave=document.querySelector(".wave-toggle"), strip=document.querySelector(".shortcut-strip");
                  wave.click();
                  if(!strip.classList.contains("still"))return false;
                  wave.click();
                  const keys=strip.querySelector(".keys"), help=document.getElementById("key-help");
                  keys.click();
                  if(help.hidden||keys.getAttribute("aria-expanded")!=="true")return false;
                  keys.click();
                  return help.hidden&&!strip.classList.contains("still")&&document.querySelectorAll(".wing svg").length===4;
                })()
                """)!="true")throw new InvalidDataException("Wave controls");
        }finally{ClientSize=normalSize;}
        await Capture("Settings-Overlay.png","dark",3);
        if(await Frame("""
            (()=>{
                const grid=document.getElementById("capsule-grid");
                const buttons=[...grid.querySelectorAll("[data-capsule]")];
                const initial=grid.querySelector(".active");
                if(!initial||buttons.length!==8||!grid.offsetWidth)return false;
                for(let i=0;i<8;i++){
                    const choice=buttons.find(b=>Number(b.dataset.capsule)===i);
                    if(!choice||(i!==3&&!choice.querySelector("img")?.naturalWidth))return false;
                    choice.click();
                    const toggle=document.getElementById("sw-refraction");
                    if(document.getElementById("refraction-row").hidden!==(i!==0))return false;
                    if(i===0){
                        const on=()=>toggle.getAttribute("aria-checked")==="true";
                        if(!on())return false;
                        toggle.click();if(on())return false;
                        toggle.click();if(!on())return false;
                    }
                    if(!choice.matches('.active[aria-pressed="true"]')||grid.querySelectorAll('.active').length!==1)return false;
                }
                initial.click();
                return true;
            })()
            """)!="true")throw new InvalidDataException("Overlay style selection");
        await Capture("Settings-Modal-Speed.png", "dark", 5, "speed");
        await Capture("Settings-Modal-About.png", "light", 0, "about");

        await Capture("Settings-Providers.png", "dark", 1);
        var passed = await web.CoreWebView2.ExecuteScriptAsync("""
            (() => {
              const el = id => document.getElementById(id), key = el("inp-apikey");
              const pick = i => document.querySelector('[data-seg="provider"] [data-val="'+i+'"]').click();
              const put = s => { key.value=s; key.dispatchEvent(new Event("input",{bubbles:true})); };
              pick(1); put("fixture-doubao"); el("btn-toggle-key").click();
              pick(2); if (key.value || key.type !== "password") return false;
              put("fixture-deepgram"); pick(0);
              if (key.value || el("model-row").style.display === "none") return false;
              pick(1);
              const ok = key.value === "fixture-doubao" && el("row-fast").style.display === "none";
              put(""); return ok;
            })()
            """);
        if (passed != "true") throw new InvalidDataException("Provider draft isolation");
        await Capture("Settings-Doubao.png", "dark", 1);
        var custom = await web.CoreWebView2.ExecuteScriptAsync("""
          (() => {
             const el=id=>document.getElementById(id), pick=(name,i)=>document.querySelector('[data-seg="'+name+'"] [data-val="'+i+'"]').click();
             pick("provider",3);
             const input=el("inp-apikey");
             if(input.value || el("custom-row").style.display==="none")return false;
             input.value="test-no-secret";input.dispatchEvent(new Event("input"));
             pick("customProtocol",1);
             const rows=el("route-rows").rows;
             if(input.value||rows.length!==8||rows[6].cells[0].textContent===rows[7].cells[0].textContent)return false;
             pick("customProtocol",0); return true;
          })()
          """);
        if(custom!="true")throw new InvalidOperationException("custom route preview");
        await Capture("Settings-Custom.png","dark",1,"custom");
        await Capture("Settings-Routes.png","dark",5,"routes");
        await Capture("Settings-Timing.png","dark",5,"timing");
        if(await Frame(Language.T("document.getElementById('lat-timings').textContent.includes('467 ms') && document.getElementById('lat-foot').textContent.includes('已切换备用账号')"))!="true")
            throw new InvalidDataException("Timing breakdown");
        await Capture("Accounts.png","light",1);
        var extras=await web.CoreWebView2.ExecuteScriptAsync("""
        (() => {
          const el=id=>document.getElementById(id), accept=()=>document.querySelector('#modal-foot .btn-primary').click();
          el("new-account").click();
          el("a-name").value="Example";
          el("a-vendor").value="0";el("a-vendor").dispatchEvent(new Event("input"));
          el("a-limit").value="4500";el("a-lang").value="1";el("a-terms").value="testo=Test";
          el("a-key").value="sample-only";accept();
          el("edit-account").click();
          if(el("a-limit").value!=="4500"||el("a-lang").value!=="1"||el("a-terms").value!=="testo=Test")return "model overrides";
          accept();
          if(el("active-account").value.length!==32||!el("account-stats").hidden||
             !el("commands-map").value.includes("new line=line")||!el("row-failover").textContent.includes("4500 ms"))return "new account";
          el("backup-enable").click();
          const backup=el("backup-add");
          if(!backup)return "backup toggle";
          backup.value="0";backup.dispatchEvent(new Event("change"));
          if(!el("del0"))return "backup selection";
          el("new-scope").click();el("scope-name").value="Demo.exe";el("scope-mode").value="strict";
          if(el("scope-input").value!=="inherit")return "default input mode";
          const changeInput=value=>{
            const prior=el("scope-input-note").textContent;
            el("scope-input").value=value;el("scope-input").dispatchEvent(new Event("change"));
            return el("scope-input-note").textContent!==prior&&!!el("scope-input-note").textContent;
          };
          if(!changeInput("single"))return "single message note";
          el("scope-style").value="code";el("scope-route").value="stream";el("scope-words").value="example=Example";accept();
          el("scopeEdit0").click();
          if(el("scope-style").value!=="code"||el("scope-route").value!=="stream"||el("scope-input").value!=="single")return "scope style, route or input";
          if(!changeInput("continuous"))return "continuous note";
          accept();
          if(!el("scope-list").textContent.includes("Demo"))return "scope";
          el("commands-enable").click(); return !el("commands-body").hidden;
        })()
        """);
        if(extras!="true")throw new InvalidDataException("Profile form: "+extras);
        await Capture("App-route.png","light",4,"appRoute");
        await Capture("Settings-Trial.png","dark",4,"trial");
        if(await Frame(Language.T("document.getElementById('trial-output').textContent==='TypeScript 和 WebSocket'"))!="true")
            throw new InvalidDataException("Development dictionary preview");
        await Frame("document.getElementById('inp-trial').value='example';document.getElementById('trial-profile').value='Demo';document.getElementById('trial-profile').dispatchEvent(new Event('change'));true");
        for(int attempt=0;attempt<25;attempt++){
            if(await Frame("document.getElementById('trial-output').textContent==='Example'")=="true")break;
            if(attempt==24)throw new InvalidDataException("Scoped dictionary preview");
            await Task.Delay(40);
        }
        await Capture("Settings-Phrases.png","light",4,"phrases");
        if(await Frame(Language.T("document.getElementById('phrase-result').textContent==='检查相关功能，修复问题后运行测试'"))!="true")
            throw new InvalidDataException("Phrase preview");
        await Capture("Welcome-1.png","light",0,"guide1");
        if(!Local.Available()){
            if(await Frame("!!document.getElementById('guide-full')")!="true")throw new InvalidDataException("Lite download path");
            if(await Frame("document.querySelector('[data-pick=local]').disabled && document.querySelector('[data-pick=local]').getAttribute('aria-pressed')==='false' && document.querySelector('[data-seg=mode] [data-val=\"1\"]').disabled")!="true")
                throw new InvalidDataException("Lite local mode enabled");
        }
        async Task<string> Frame(string script)=>await web.CoreWebView2.ExecuteScriptAsync(script);
        var motion=await Frame("!document.getElementById('field-pause').hidden");
        if(motion=="true"){
            await Frame("window.sample= document.querySelector('#guide canvas').toDataURL(); true");
            await Task.Delay(700);
            if(await Frame("window.sample!==document.querySelector('#guide canvas').toDataURL()")!="true")
                throw new InvalidDataException("Static background");
            await Frame("document.getElementById('field-pause').click();window.sample=document.querySelector('#guide canvas').toDataURL();true");
            await Task.Delay(240);
            if(await Frame("window.sample===document.querySelector('#guide canvas').toDataURL()")!="true")
                throw new InvalidDataException("Pause");
            await Frame("delete window.sample;document.getElementById('field-pause').click();true");
        }
        await Capture("Welcome-2.png","light",0,"guide2");
        if(await Frame("""
          (()=>{
            const el=document.getElementById("guide-mic");
            if(el.options.length!==3)return false;
            el.value="fixture-1";el.dispatchEvent(new Event("change"));
            return el.value==="fixture-1"&&document.getElementById("device-id").value==="";
          })()
        """)!="true")throw new InvalidDataException("Microphone wizard isolation");
        await Capture("Welcome-3.png","light",0,"guide3");
        if(await Frame("""
          (()=>{
             const el=id=>document.getElementById(id),startup=el("guide-startup"),before=startup.checked;
             if(document.documentElement.lang==="en"&&!startup.parentElement.textContent.includes("at sign-in"))return false;
             if(before!==(el("sw-startup").getAttribute("aria-checked")==="true"))return false;
             startup.click();el("guide-back").click();
             if(el("guide-mic").value!=="fixture-1")return false;
             el("guide-next").click();
             return el("guide-startup").checked!==before&&
                 (el("sw-startup").getAttribute("aria-checked")==="true")===before;
          })()
        """)!="true")throw new InvalidDataException("Wizard startup draft");
        for(int i=1;i<=3;i++)await Capture($"Welcome-Dark-{i}.png","dark",0,"guide"+i);
        await Capture("Welcome-System.png","system",0,"guide1");
        await Frame("document.querySelector('[data-pick=cloud]').click()");
        await Capture("Welcome-Cloud.png","dark",0,"guide3");
        if(await Frame("document.getElementById('guide-skip').click();!document.querySelector('#guide canvas')")!="true")
            throw new InvalidDataException("Animation cleanup");
        if(await Frame("""
            (()=>{
              const pick=(key,v)=>document.querySelector('[data-seg="'+key+'"] [data-val="'+v+'"]').click();
              const speech=document.getElementById("sw-speechCapture");
              const before=speech.getAttribute("aria-checked");
              speech.click();
              if(speech.getAttribute("aria-checked")===before)return false;
              speech.click();
              if(speech.getAttribute("aria-checked")!==before)return false;
              pick("mode",3);
              if(document.getElementById("api-fields").hidden||!document.getElementById("server-fields").hidden)return false;
              const endpoint=document.getElementById("api-url");
              endpoint.value="https://example.org/v1";endpoint.dispatchEvent(new Event("input"));
              if(document.getElementById("api-target").textContent.indexOf("https://example.org/v1/audio/transcriptions")<0)return false;
              // A Lite build must leave API mode before it can select a loopback server.
              pick("mode",document.querySelector('[data-seg="mode"] [data-val="1"]').disabled?0:1);
              if(!document.getElementById("api-fields").hidden)return false;
              pick("speechLanguage",1);pick("localServer",1);
              pick("mode",0);
              if(!document.querySelector('[data-seg="localServer"] [data-val="1"]').classList.contains("active"))return false;
              pick("mode",1);
              return document.getElementById("commands-map").value.includes("new line=line") &&
                  !document.getElementById("server-fields").hidden &&
                  document.querySelector('[data-seg="mode"] [data-val="1"]').classList.contains("active");
            })()
            """)!="true")throw new InvalidDataException("Local and English mode");
        await Capture("Local-Server.png","light",1);
        await Frame("document.querySelector('[data-seg=mode] [data-val=\"3\"]').click();true");
        await Capture("Public-API.png","light",1);
        // Validate the embedded sample and both end-of-speech preferences without network or a microphone.
        var oldOptions=JsonSerializer.Deserialize<Options>("{}").Normalize();
        if(!oldOptions.StopOnEnter||oldOptions.StopOnBackspace||oldOptions.ContinueOnSend||!oldOptions.FollowFields||
           JsonSerializer.Deserialize<AppRule>("""{"Process":"Legacy"}""").Input!="inherit")
            throw new InvalidDataException("Dictation defaults");
        var savedOptions=JsonSerializer.Deserialize<Options>("""{"StopOnEnter":false,"ContinueOnSend":true}""").Normalize();
        if(savedOptions.StopOnEnter||!savedOptions.ContinueOnSend)
            throw new InvalidDataException("Explicit dictation preferences");
        if(!oldOptions.Refraction||!oldOptions.LocalFinish||oldOptions.ApiFinish||ProbeWave(true).Length!=87360+44||ProbeWave(false).Length!=32000+44||
           SampleOutcome("今天 测试语音输入。")!="match"||SampleOutcome("  ")!="empty"||SampleOutcome("今天测试")!="different")
            throw new InvalidDataException("Offline finish defaults or sample");
        if(await Frame("""
            (()=>{
              const el=id=>document.getElementById(id);
              const checked=id=>el(id).getAttribute("aria-checked")==="true";
              if(!checked("local-finish")||checked("api-finish"))return false;
              for(const key of ["stopOnEnter","stopOnBackspace","continueOnSend","followFields"])el("sw-"+key).click();
              el("local-finish").click();el("api-finish").click();
              if(checked("local-finish")||!checked("api-finish"))return false;
              el("sample-api").click();
              if(!el("modal-body").textContent.includes("example.org")||!el("modal-body").textContent.includes("2.73"))return false;
              document.querySelector("#modal-foot .btn-secondary").click();
              return !el("modal-backdrop").classList.contains("open")&&!el("sample-api").disabled;
            })()
            """)!="true")throw new InvalidDataException("Sample consent and finish switches");
        // Reproduce switching from an invalid local draft after an API test. No disk writes or network.
        renderSave=new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Frame("document.getElementById('btn-save').click();true");
        var fields=await renderSave.Task.WaitAsync(TimeSpan.FromSeconds(6));
        renderSave=null;
        var draft=ParseOptions(fields,false) with{LocalServer=true,ServerUrl="https://example.org/v1",ServerModel=""};
        if(draft.StopOnEnter||!draft.StopOnBackspace||!draft.ContinueOnSend||draft.FollowFields||
           draft.AppRules is not [{Process:"Demo",Mode:"strict",Input:"continuous",Style:"code",Route:"stream",Words:"example=Example"}])
            throw new InvalidDataException("Saved dictation switches or app input mode");
        await Frame("['stopOnEnter','stopOnBackspace','continueOnSend','followFields'].forEach(k=>document.getElementById('sw-'+k).click());true");
        var edits=new Dictionary<string,byte[]>();
        var sample=new JsonObject{["apiKey"]="fixture-only",["serverKey"]="bad draft",["removeServerKey"]=true};
        foreach(bool enabled in new[]{false,true}){
            var original=initial with{LocalServer=enabled};
            var prepared=PrepareEndpoint(original,draft,sample,edits);
            if(!prepared.PublicApi()||prepared.LocalServer!=enabled||prepared.ServerUrl!=original.ServerUrl||
               prepared.ServerModel!=original.ServerModel||prepared.ApiUrl!="https://example.org/v1"||prepared.LocalFinish||!prepared.ApiFinish||
               edits.Count!=1||edits["api-asr.bin"] is not {Length:>0})throw new InvalidDataException("Hidden server draft");
            edits.Clear();
        }
        var local=PrepareEndpoint(initial,draft with{Mode=RecognitionMode.Offline,LocalServer=false},sample,edits);
        if(local.UseServer()||local.ApiUrl!=initial.ApiUrl||local.ServerUrl!=initial.ServerUrl||edits.Count!=0)
            throw new InvalidDataException("Hidden API draft");
        initial=draft with{LocalServer=false,ServerUrl=initial.ServerUrl,ServerModel=initial.ServerModel};
        for(int repeat=0;repeat<2;repeat++){
            await Frame("document.getElementById('api-key').value='fixture-only';document.getElementById('api-key').dispatchEvent(new Event('input'));true");
            renderStepDone=new(TaskCreationOptions.RunContinuationsAsynchronously);
            SendInitialState(saved:true);
            await renderStepDone.Task.WaitAsync(TimeSpan.FromSeconds(6));
            if(await Frame("""
                document.querySelector('.page.active').dataset.page==='1' &&
                document.getElementById('api-key').value==='' &&
                document.getElementById('api-url').value==='https://example.org/v1' &&
                document.getElementById('local-finish').getAttribute('aria-checked')==='false' &&
                document.getElementById('api-finish').getAttribute('aria-checked')==='true' &&
                document.getElementById('sw-stopOnEnter').getAttribute('aria-checked')==='false' &&
                document.getElementById('sw-stopOnBackspace').getAttribute('aria-checked')==='true' &&
                document.getElementById('sw-continueOnSend').getAttribute('aria-checked')==='true' &&
                document.getElementById('sw-followFields').getAttribute('aria-checked')==='false' &&
                !document.getElementById('btn-save').disabled &&
                document.getElementById('dirty-hint').style.display==='none' &&
                !document.getElementById('save-success').hidden
                """)!="true")throw new InvalidDataException("Save did not preserve the settings page");
        }
        bool before=Language.English;
        webReady=new(TaskCreationOptions.RunContinuationsAsynchronously);
        await Frame("document.getElementById('language-switch').click();true");
        await webReady.Task.WaitAsync(TimeSpan.FromSeconds(6));
        if(Language.English==before||await Frame("document.documentElement.lang")!=(before?"\"zh-CN\"":"\"en\""))
            throw new InvalidDataException("Display language switch");
        if(await Frame(Language.T("""
            (() => {
              const el=id=>document.getElementById(id);
              el("scopeEdit0").click();
              const input=el("scope-input");
              return input.value==="continuous"&&input.selectedOptions[0].textContent==="连续模式"&&
                input.options[2].textContent==="单条模式"&&el("scope-list").textContent.includes("连续模式")&&
                el("enter-hint").textContent==="在原输入框继续听写"&&el("back-hint").textContent==="删除并停止听写"&&
                el("send-hint").textContent==="确认发送按钮和原输入框后继续"&&el("field-hint").textContent==="切换输入框时停止听写";
            })()
            """))!="true")throw new InvalidDataException("Dictation settings after display language switch");
        File.WriteAllText("ui-state.txt","PASS settings render, isolated endpoint saves, repeated in-place save, finish preferences, public API URL and sample consent, account history, comparison guards, cancel/retry, report preview, device profiles, app styles, account overrides, correction and GitHub toggles, navigation, shortcut help, compact layout, motion control, Enter and Backspace stop, microphone selection, keyboard, punctuation, isolated drafts, custom, routes, accounts, backup, rules, commands, quick phrases, guide (light/dark/system), caption and cleanup. Motion="+motion);
        Close();
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            closed.Cancel();
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            Metrics.Changed -= OnMetricsChanged;
            playing = false;
            previewBar?.Hide();
            web.Dispose();
        }
        base.Dispose(disposing);
    }
}
