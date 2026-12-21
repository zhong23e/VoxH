using System.Text.Json;
using System.Text;
using System.Security.Cryptography;

sealed record VoiceAccount(string Id,string Name,CloudVendor Vendor,bool Streaming=false,string Url="",string Model="",int Protocol=0,
    int LanguageMode=-1,int TimeoutMs=0,string Terms="",bool? Hotwords=null){
    public bool ValidId=>Guid.TryParseExact(Id,"N",out var id)&&id.ToString("N")==Id;
    public string PathName()=>ValidId?"account-"+Id+".bin":throw new InvalidDataException();
    public Options Apply(Options o)=>o with{AccountId=Id,Provider=Vendor,Streaming=Vendor==CloudVendor.Qwen&&Streaming,
        CustomUrl=Url,CustomModel=Model,CustomProtocol=Protocol,
        SpeechLanguage=LanguageMode<0?o.SpeechLanguage:LanguageMode,FailoverMs=TimeoutMs==0?o.FailoverMs:TimeoutMs,
        AccountWords=Terms??"",SendWords=Vendor==CloudVendor.Qwen&&(Hotwords??o.SendWords)};
    public byte[] Entropy()=>Encoding.UTF8.GetBytes($"VoxH/{PathName()}/{(int)Vendor}/{(Vendor==CloudVendor.Custom?Apply(new()).Binding():"")}");
    public bool SameTarget(VoiceAccount other)=>other!=null&&Id==other.Id&&Vendor==other.Vendor&&
        (Vendor!=CloudVendor.Custom||Apply(new()).Binding()==other.Apply(new()).Binding());
}
sealed record AppRule(string Process,string Mode="auto",string Words="",bool Enabled=true,string Style="inherit");
static class Profiles {
    public static VoiceAccount[] List(Options o)=>o.Accounts??[];
    public static string Id(Options o)=>string.IsNullOrEmpty(o.AccountId)?((int)o.Provider).ToString():o.AccountId;
    public static Options Resolve(Options o,string id){
        if(id is "0" or "1" or "2" or "3")return o with{Provider=(CloudVendor)(id[0]-'0'),AccountId=""};
        var a=List(o).FirstOrDefault(a=>a.Id==id&&a.ValidId);
        return a==null?throw new InvalidDataException():a.Apply(o);
    }
    public static Options Primary(Options raw){
        var resolved=Resolve(raw,Id(raw));
        return raw.Mode==RecognitionMode.Offline?resolved with{SpeechLanguage=raw.SpeechLanguage,AccountWords="",SendWords=false}:resolved;
    }
    public static IEnumerable<Options> Chain(Options raw){
        var first=Primary(raw);yield return first;
        if(raw.Mode!=RecognitionMode.Auto||!raw.CloudFallback)yield break;
        var seen=new HashSet<string>{Id(first)};
        foreach(string id in raw.Backups??[])if(seen.Add(id))yield return Resolve(raw,id) with{Fast=false,WarmIdle=false,SendWords=false};
    }
    public static bool Allows(Options raw,Options requested)=>raw.Mode!=RecognitionMode.Offline&&Chain(raw).Any(x=>
        Id(x)==Id(requested)&&x.Provider==requested.Provider&&(x.Provider!=CloudVendor.Custom||x.Binding()==requested.Binding()));
    public static bool Valid(Options o){
        var ids=new HashSet<string>{"0","1","2","3"};
        foreach(var a in List(o)){
            if(a==null||!a.ValidId||!ids.Add(a.Id)||!Enum.IsDefined(a.Vendor)||string.IsNullOrWhiteSpace(a.Name)||
               a.LanguageMode is <-1 or >1||a.TimeoutMs is not (0 or 1600 or 2800 or 4500)||a.Name.Length>36||a.Name.Any(char.IsControl)||a.Vendor==CloudVendor.Custom&&!a.Apply(o).ValidEndpoint())return false;
        }
        return (string.IsNullOrEmpty(o.AccountId)||List(o).Any(x=>x.Id==o.AccountId))&&(o.Backups??[]).All(ids.Contains);
    }
    public static string Name(Options o)=>List(o).FirstOrDefault(x=>x.Id==o.AccountId)?.Name??o.Provider.Label();
    public static bool Has(Options o)=>string.IsNullOrEmpty(o.AccountId)?Local.HasKey(o.Provider):
        List(o).Any(a=>a.Id==o.AccountId&&a.ValidId&&File.Exists(Path.Combine(Local.Home,a.PathName())));
    public static string Key(Options o,string home=null){
        home??=Local.Home;
        if(string.IsNullOrEmpty(o.AccountId))return Local.ReadKey(o.Provider,home,o.Binding());
        var a=List(o).Single(x=>x.Id==o.AccountId);
        if(!a.SameTarget(new(o.AccountId,"",o.Provider,o.Streaming,o.CustomUrl,o.CustomModel,o.CustomProtocol)))throw new InvalidDataException();
        var plain=ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(home,a.PathName())),a.Entropy(),DataProtectionScope.CurrentUser);
        try{return Encoding.UTF8.GetString(plain);}finally{CryptographicOperations.ZeroMemory(plain);}
    }
    public static Dictionary<string,byte[]> Changes(Options initial,Options next,IReadOnlyDictionary<string,string> edits,string home=null){
        home??=Local.Home;
        var pending=new Dictionary<string,byte[]>();
        if(!Valid(next))throw new ArgumentException("账号名、地址或备用顺序不正确。");
        foreach(var a in List(initial))if(!List(next).Any(n=>n.Id==a.Id))pending[a.PathName()]=null;
        foreach(var a in List(next)){
            if(!edits.TryGetValue(a.Id,out string key)){
                if(!a.SameTarget(List(initial).FirstOrDefault(x=>x.Id==a.Id))||!File.Exists(Path.Combine(home,a.PathName())))
                    throw new ArgumentException("新增账号或修改服务地址后请重新填写密钥。");
                continue;
            }
            if(key==null||!Local.ValidKey(key.Trim()))throw new ArgumentException("请检查账号密钥的长度和格式。");
            var b=Encoding.UTF8.GetBytes(key.Trim());
            try{pending[a.PathName()]=ProtectedData.Protect(b,a.Entropy(),DataProtectionScope.CurrentUser);}
            finally{CryptographicOperations.ZeroMemory(b);}
        }
        return pending;
    }
    public static AppRule Rule(Options o,string app)=>(o.AppRules??[]).FirstOrDefault(x=>x.Enabled&&
        x.Process.Equals(app,StringComparison.OrdinalIgnoreCase));
    public static bool Compatible(Options o,string app)=>Rule(o,app)?.Mode switch{
        "block" or "strict"=>false,"compat"=>true,_=>o.UniversalInput};
    public static bool Blocked(Options o,string app)=>Rule(o,app)?.Mode=="block";
    public static bool SensitiveHost(string app)=>app.ToLowerInvariant() is "windowsterminal" or "cmd" or "powershell" or "pwsh" or "conhost" or "mstsc" or "msrdc" or "keepass" or "keepassxc" or "1password" or "bitwarden";
    // Terminals where a spoken "new line" would press Enter. Kept apart from SensitiveHost,
    // which also turns off universal input, so dictation itself keeps working there.
    static bool TerminalHost(string app)=>app.ToLowerInvariant() is "alacritty" or "wezterm-gui" or "putty" or "mintty" or "openconsole";
    public static bool NoVoiceActions(string app)=>SensitiveHost(app)||TerminalHost(app);
    static bool Shaped(AppRule r)=>r!=null&&!string.IsNullOrWhiteSpace(r.Process)&&r.Process.Length<=100&&
        r.Process.IndexOfAny(Path.GetInvalidFileNameChars())<0&&r.Style is ("inherit" or "plain" or "chat" or "code" or "document" or "search")&&r.Mode is "block" or "auto" or "strict" or "compat";
    public static void CheckRules(Options o){
        foreach(var a in List(o))_=new Lexicon(new(Words:a.Terms??""));
        MicPreset.Validate(o.Devices);
        var apps=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var r in o.AppRules??[]){
            if(!Shaped(r)||!apps.Add(r.Process))throw new FormatException("应用名重复或模式无效。请使用程序名，例如 Code。");
            _=new Lexicon(new(Words:r.Words??""));
        }
    }
    // Keeps the first valid rule per program and drops the rest, so one bad hand edit
    // does not discard every other setting.
    public static Options DropInvalidRules(Options o){
        var apps=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var kept=new List<AppRule>();
        foreach(var r in o.AppRules??[]){
            if(!Shaped(r)||apps.Contains(r.Process))continue;
            try{_=new Lexicon(new(Words:r.Words??""));}catch(FormatException){continue;}
            apps.Add(r.Process);kept.Add(r);
        }
        return o with{AppRules=kept.ToArray()};
    }
}
