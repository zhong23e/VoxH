using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

sealed class Lexicon {
    // Literal rules only. One longest match at each position, never re-process a replacement.
    internal const string Defaults = """
        Codex
        ChatGPT
        Chat GPT=ChatGPT
        OpenAI
        Open AI=OpenAI
        Claude
        Gemini
        SkyDive
        ClawChat
        Blender
        Cycles
        Eevee
        ComfyUI
        Comfy UI=ComfyUI
        Premiere Pro
        GitHub
        Git Hub=GitHub
        Windows
        Win + H
        Win加H=Win + H
        Windows加H=Win + H
        Win+H=Win + H
        VoxH
        Vox H=VoxH
        沃克斯 H=VoxH
        VoicePaste
        Antigravity
        Anti Gravity=Antigravity
        Python
        API
        Windows 11
        盖特哈布=GitHub
        科德克斯=Codex
        安提格拉维蒂=Antigravity
        克劳德=Claude
        吉特哈布=GitHub
        杰米奈=Gemini
        维艾斯扣德=VS Code
        布兰德=Blender
        VS Code
        GitLab
        DeepSeek
        deep seek=DeepSeek
        OpenCode
        Qwen
        GPT
        RTX
        布兰德的插件=Blender 的插件
        叉特吉皮提=ChatGPT
        """;
    readonly Dictionary<char,List<(string from,string to)>> rules=new();
    readonly Dictionary<string,int> cloud=new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyDictionary<string,int> Vocabulary=>cloud;
    // These rules are usable offline and in post-processing, never as request
    // vocabulary. Older versions ignore the whole line as a comment.
    internal const string LocalMarker="# VoxH-local: ";
    internal static string Rule(string raw,out bool local){
        var line=raw.Trim();
        local=line.StartsWith(LocalMarker,StringComparison.Ordinal)&&line.Contains('=');
        return local?line[LocalMarker.Length..].Trim():line.StartsWith('#')?"":line;
    }
    public static (string text,int added,int skipped) Merge(string current,string incoming){
        _=new Lexicon(new(Words:current));
        var existing=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lines=new List<string>();
        int skipped=0;
        for(int n=0;n<2;n++){
            string block=n==0?current:incoming;
            foreach(var raw in block.Split('\n')){
                string line=Rule(raw,out _);
                if(line=="")continue;
                var name=line.Split('=',2)[0].Trim();
                if(!existing.Add(name)){skipped++;continue;}
                if(n==1)lines.Add(raw.Trim());
            }
        }
        var merged=(current.TrimEnd()+"\n"+string.Join("\n",lines)).Trim();
        if(merged.Length>39000)throw new FormatException("词典长度超过限制。");
        _=new Lexicon(new(Words:merged));
        return (merged,lines.Count,skipped);
    }
    public int PersonalCount {get;private set;}
    public Lexicon(Options cfg,bool validateBuiltIns=false) {
        var entries=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var localWords=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Read(string text,bool personal) {
            int row=0;
            var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var raw in text.Replace("\r","").Split('\n')) {
                row++;
                var line=Rule(raw,out bool local);
                if(line.Length==0)continue;
                var pair=line.Split('=',2,StringSplitOptions.TrimEntries);
                string from=pair[0],to=pair[^1];
                if(from.Length is 0 or >64||to.Length is 0 or >64||line.Any(char.IsControl)||to.Contains('='))
                    throw new FormatException($"第 {row} 行格式有误，请用「原词=正确写法」，每侧 1 至 64 个字符。");
                if(!used.Add(from)){
                    // Bundled lists must never block dictation. Reject duplicates in tests,
                    // and keep the first entry in production. Personal rules still override.
                    if(personal)throw new FormatException($"个人词典第 {row} 行的原词重复了。");
                    if(validateBuiltIns)throw new FormatException($"内置词表 {cfg.Profile} 第 {row} 行的原词重复了。");
                    continue;
                }
                if(personal)PersonalCount++;
                if(personal&&used.Count>300)throw new FormatException("个人词典最多 300 条。");
                if(local)localWords.Add(to);
                entries[from]=to;
            }
        }
        if(cfg.BuiltIn)Read(Defaults,false);
        if(cfg.BuiltIn&&cfg.Profile==AppProfile.Development)Read("""
            TypeScript
            Type Script=TypeScript
            Java Script=JavaScript
            Web Socket=WebSocket
            Git Hub Actions=GitHub Actions
            GitHub Actions
            Git Hub Desktop=GitHub Desktop
            Windows Terminal
            Codex CLI
            C Plus Plus=C++
            反重力编辑器=Antigravity编辑器
            JavaScript
            C Sharp=C#
            C 加加=C++
            dot net=.NET
            visual studio code=Visual Studio Code
            VS Code
            vscode=VS Code
            Node.js
            Node JS=Node.js
            React
            SQLite
            PowerShell
            Docker
            Git
            JSON
            HTML
            CSS
            SQL
            SDK
            CPU
            GPU
            VRAM
            WebSocket
            PowerToys
            GitHub Copilot
            MCP
            WebView2
            NuGet
            WebView
            JSONL
            npm
            Web View 2=WebView2
            Power Shell=PowerShell
            Git Hub Copilot=GitHub Copilot
            Next JS=Next.js
            React JS=React.js
            TS Config 点 JSON=tsconfig.json
            Package 点 JSON=package.json
            Read Me 点 MD=README.md
            C S S=CSS
            H T M L=HTML
            A P I=API
            G P T=GPT
            J S O N=JSON
            M C P=MCP
            S D K=SDK
            千问
            """,false);
        if(cfg.BuiltIn&&cfg.Profile==AppProfile.Graphics)Read("""
            Geometry Nodes
            几何节点
            Shader
            Houdini
            Subdivision
            UV
            HDRI
            EXR
            PNG
            PBR
            DaVinci Resolve
            Cinema 4D
            Unreal Engine
            Blender MCP
            EEVEE Next
            RTX
            GPU
            Blender Cycles
            布兰得=Blender
            """,false);
        if(cfg.BuiltIn&&cfg.Profile==AppProfile.Search)Read("""
            Wikipedia
            Google
            YouTube
            Bilibili
            Microsoft Edge
            Chromium
            """,false);
        if(cfg.English()&&cfg.BuiltIn)Read("""
            English
            Chinese
            Microsoft
            iPhone
            iPad
            macOS
            iOS
            Wi-Fi
            """,false);
        Read(cfg.Words??"",true);
        if(!string.IsNullOrWhiteSpace(cfg.AccountWords))Read(cfg.AccountWords,true);
        if(!string.IsNullOrWhiteSpace(cfg.ScopedWords))Read(cfg.ScopedWords,true);
        foreach(var pair in entries) {
            char index=char.ToUpperInvariant(pair.Key[0]);
            if(!rules.TryGetValue(index,out var list))rules[index]=list=new();
            list.Add((pair.Key,pair.Value));
            if(cfg.SendWords&&!localWords.Contains(pair.Value)&&CloudTerm(pair.Value))cloud[pair.Value]=4;
        }
        foreach(var list in rules.Values)list.Sort((a,b)=>b.from.Length.CompareTo(a.from.Length));
    }
    public static Options ForApp(Options cfg,string process,bool search){
        var rule=Profiles.Rule(cfg,process);
        cfg=cfg with{ScopedWords=rule?.Words??""};
        // Explicit per-app choices take precedence over automatic classification.
        switch(rule?.Style){
          case "plain":return cfg;
          case "chat":case "code":return cfg with {Profile=rule.Style=="code"?AppProfile.Development:AppProfile.Chat,
             InnerCommas=true,Commas=true,Periods=false,Questions=false,Exclamations=false,Polish=false};
          case "document":return cfg with{Profile=AppProfile.Document,Stable=true,InnerCommas=false,Commas=true,Periods=true,Questions=true,Exclamations=true};
          case "search":return cfg with{Profile=AppProfile.Search,Commas=false,Periods=false,Questions=false,Exclamations=false};
        }
        if(!cfg.SmartApps)return cfg;
        string p=(process??"").ToLowerInvariant();
        var profile=search?AppProfile.Search:p switch{
          "codex" or "antigravity" or "code" or "cursor" or "devenv" or "windsurf" or "pycharm64" or "idea64"=>AppProfile.Development,
          "blender" or "houdini" or "houdinifx" or "afterfx"=>AppProfile.Graphics,
          "wechat" or "weixin" or "qq" or "tim" or "telegram" or "discord" or "feishu"=>AppProfile.Chat,
          "winword" or "wps" or "onenote"=>AppProfile.Document,
          _=>AppProfile.General
        };
        return profile switch{
          AppProfile.Search=>cfg with {Profile=profile,Periods=false,Commas=false,Questions=false,Exclamations=false},
          AppProfile.Chat=>cfg with {Profile=profile,Polish=false},
          AppProfile.Document=>cfg with {Profile=profile,Stable=true},
          _=>cfg with {Profile=profile}
        };
    }
    static bool CloudTerm(string s) => s.Length is >=2 and <=20 &&
        s.Any(char.IsLetter)&&s.All(c=>char.IsAsciiLetterOrDigit(c)||c is >= '\u4e00' and <= '\u9fff');
    static bool WordChar(char c)=>char.IsAsciiLetterOrDigit(c)||c=='_';
    static bool Inside(string s,int i)=>i>0&&i<s.Length&&WordChar(s[i-1])&&WordChar(s[i]);
    public string Apply(string source) {
        if(rules.Count==0||source.Length==0)return source;
        StringBuilder sb=null;int free=0;
        for(int i=0;i<source.Length;) {
            if(!Inside(source,i)&&rules.TryGetValue(char.ToUpperInvariant(source[i]),out var list)) {
                bool found=false;
                foreach(var (from,to) in list) {
                    int next=i+from.Length;
                    if(next>source.Length||Inside(source,next)||!source.AsSpan(i,from.Length).Equals(from,StringComparison.OrdinalIgnoreCase))continue;
                    // Leave ASCII addresses, extensions and path segments unchanged.
                    if(WordChar(from[0])&&((i>0&&source[i-1] is '.' or '@' or '/' or '\\')||
                        (next<source.Length&&(source[next] is '@' or '/' or '\\'||source[next]=='.'&&next+1<source.Length&&WordChar(source[next+1])))))continue;
                    if(!source.AsSpan(i,from.Length).SequenceEqual(to)) {
                        sb??=new(source.Length+8);
                        sb.Append(source,free,i-free).Append(to);free=next;
                    }
                    i=next;found=true;break;
                }
                if(found)continue;
            }
            i++;
        }
        return sb==null?source:sb.Append(source,free,source.Length-free).ToString();
    }
}

sealed class StreamText {
    readonly Options cfg;
    readonly Lexicon lex;
    readonly VoiceActions actions;
    readonly PhraseBook phrases;
    public Action<VoiceAction,string> Command {get;set;}
    readonly SortedDictionary<int,(string text,bool done,char comma)> parts=new();
    int latest=-1;
    string last="";
    public StreamText(bool periods=false):this(new Options(Periods:periods)){}
    public StreamText(Options options,Lexicon lexicon=null){cfg=options;lex=lexicon??new(options);if(cfg.VoiceCommands)actions=new(cfg.CommandMap,cfg.English());if(cfg.QuickPhrases)phrases=new(cfg);}
    static readonly Regex unsafeChars=new(@"[\p{Cc}\p{Zl}\p{Zp}]");
    static readonly Regex trailingDot=new(@"(?<![.．])[.．](?=$|[\s”’」』）)""'])");
    static string Digits(string spoken)=>string.Concat(spoken.Select(c=>c switch{
        '点'=>'.','两'=>'2','〇'=>'0',_ when char.IsAsciiDigit(c)=>c,
        _=>(char)('0'+"零一二三四五六七八九".IndexOf(c))
    }));
    static readonly Regex versions=new(@"(版本号?|版号)(改成|改为|升级到|更新到|是|为|到)?(\s*)([零〇一二两三四五六七八九0-9]{1,4}(?:点[零〇一二两三四五六七八九0-9]{1,4}){1,3})(?![点零〇一二两三四五六七八九十百0-9])");
    static readonly Regex gpu=new(@"(?i)(?<![a-z0-9_])(RTX|GTX|RX)\s*([零〇一二两三四五六七八九0-9]{4})(?![零〇一二两三四五六七八九十百0-9])");
    static readonly Regex unitPattern=new(@"(?<n>\d+(?:\.\d+)?|(?<![零〇一二两三四五六七八九十百千万亿点\d])(?:[一二两三四五六七八九]?十[一二三四五六七八九]?|[一二两三四五六七八九]))\s*(?<u>吉字节|毫秒|秒钟|分钟|小时|千赫兹|兆赫兹|赫兹|兆字节|毫安时|毫升|厘米|毫米|公里|千克|公斤|摄氏度|像素)");
    static string Quantity(string n){
        if(char.IsAsciiDigit(n[0]))return n;
        int pos=n.IndexOf('十');
        if(pos<0)return Digits(n);
        return (pos==0?"1":Digits(n[..pos]))+(pos==n.Length-1?"0":Digits(n[(pos+1)..]));
    }
    static readonly Dictionary<string,string> units=new(){
        ["吉字节"]="GB",["毫秒"]="ms",["秒钟"]="s",["分钟"]="min",["小时"]="h",["赫兹"]="Hz",["千赫兹"]="kHz",["兆赫兹"]="MHz",
        ["兆字节"]="MB",["毫安时"]="mAh",["毫升"]="mL",["厘米"]="cm",["毫米"]="mm",["公里"]="km",
        ["千克"]="kg",["公斤"]="kg",["摄氏度"]="℃",["像素"]="px"
    };
    static readonly Dictionary<string,string> symbols=new(){
        ["输入逗号"]="，",["输入句号"]="。",["输入问号"]="？",["输入感叹号"]="！",["输入顿号"]="、",
        ["输入冒号"]="：",["输入空格"]=" ",["输入斜杠"]="/",["输入横杠"]="-",["输入省略号"]="……"
    };
    public static string WithoutPeriods(string text)=>trailingDot.Replace(text.Replace("。","").Replace("｡",""),"");
    // Normalize spoken GPU model numbers only when there is a hardware
    // marker. Keep prices, years, decimal points and phone numbers intact.
    static readonly Regex modelNumbers=new(@"(?<![零一二三四五六七八九十百千万亿])(?<k>[一二三四五六七八九])千(?:零|(?<h>[一二三四五六七八九])百零?)(?:(?<t>[一二三四五六七八九])十)?(?<u>[一二三四五六七八九])?(?=\s*(?:显卡|Ti\b|[Ss]uper\b|独显))");
    static int Digit(Group g)=>g.Success?"零一二三四五六七八九".IndexOf(g.Value[0]):0;
    internal static string Models(string t)=>modelNumbers.Replace(t,m=>{
        int v=Digit(m.Groups["k"])*1000+Digit(m.Groups["h"])*100+Digit(m.Groups["t"])*10+Digit(m.Groups["u"]);
        return v%10==0&&v%100>=30?v.ToString(CultureInfo.InvariantCulture):m.Value;
    });
    // Skip tokens that are parts of paths, source identifiers or web addresses.
    static readonly Regex chunks=new(@"[A-Za-z][A-Za-z0-9]*(?:[+#]{1,2})?");
    static bool Han(char c)=>c is >= '\u4e00' and <= '\u9fff';
    internal static bool NeedsSpace(char left,char right,bool english,bool spacing)=>
        char.IsAsciiLetterOrDigit(left)&&char.IsAsciiLetterOrDigit(right)||
        spacing&&".?!".Contains(left)&&char.IsAsciiLetter(right)||
        english&&(".,?!:;)”".Contains(left)&&char.IsAsciiLetterOrDigit(right)||right=='('&&char.IsAsciiLetterOrDigit(left))||
        spacing&&(Han(left)&&char.IsAsciiLetter(right)||char.IsAsciiLetter(left)&&Han(right));
    static bool Code(char c)=>c is '.' or '/' or '\\' or ':' or '@' or '_' or '=' or '-' or '#' or '+' or '%' or '$' or '?' or '&' or '\u0060' or '[' or ']' or '(' or ')';
    internal static string Spaced(string t){
        if(t.Length<2||!t.Any(Han))return t;
        return chunks.Replace(t,m=>{
            int end=m.Index+m.Length;
            char a=m.Index>0?t[m.Index-1]:' ',b=end<t.Length?t[end]:' ';
            if(Code(a)||Code(b)||char.IsAsciiDigit(a))return m.Value;
            return (Han(a)?" ":"")+m.Value+(Han(b)?" ":"");
        });
    }
    // Split before any word, punctuation or spacing rule, including personal rules.
    // Keep separators in the surrounding prose so paired literals round-trip.
    static readonly Regex literal=new("""
        \x60[^\x60]*\x60|["“](?:[a-z]:[\\/]|\\\\)[^"”]+["”]|(?:https?://|www\.|[a-z]:[\\/]|\\\\|\.\.?[\\/])[^\s，。！？；、<>"“”\x60]+|[a-z0-9._%+\-]+@[a-z0-9.-]+\.[a-z]{2,}|--[a-z0-9][a-z0-9_-]*(?:=[^\s，。！？；、]+)?|[a-z0-9][a-z0-9_-]*\.(?:json|js|ts|py|cs|txt|exe|md|yaml|yml|html|dll|zip|onnx)|[a-z][a-z0-9]*(?:[-_][a-z0-9]+)+
        """,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
    static readonly Dictionary<string,string> englishSymbols=new(StringComparer.OrdinalIgnoreCase){
        ["insert comma"]=",",["insert period"]=".",["insert full stop"]=".",["insert question mark"]="?",
        ["insert exclamation mark"]="!",["insert space"]=" ",["insert colon"]=":",["insert semicolon"]=";",
        ["insert slash"]="/",["insert dash"]="-",["insert ellipsis"]="…"
    };
    static readonly Dictionary<string,string> englishUnits=new(StringComparer.OrdinalIgnoreCase){
        ["millisecond"]="ms",["second"]="s",["minute"]="min",["hour"]="h",
        ["kilobyte"]="KB",["megabyte"]="MB",["gigabyte"]="GB",["terabyte"]="TB",
        ["kilohertz"]="kHz",["megahertz"]="MHz",["gigahertz"]="GHz",["hertz"]="Hz",
        ["pixel"]="px",["millimeter"]="mm",["centimeter"]="cm",["kilometer"]="km",
        ["kilogram"]="kg",["milliliter"]="mL"
    };
    static readonly Regex englishMeasure=new(@"(?<![\w.])(\d+(?:\.\d+)?)\s+([a-z]+)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static string Measure(Match m){
        var name=m.Groups[2].Value.TrimEnd('s','S');
        return englishUnits.TryGetValue(name,out var unit)?m.Groups[1].Value+unit:m.Value;
    }
    static string EnglishProse(string text){
        text=text.Replace('，',',').Replace('。','.').Replace('？','?').Replace('！','!').Replace('：',':').Replace('；',';');
        text=Regex.Replace(text,@"\s+([,;:!?])","$1");
        text=Regex.Replace(text,@"([,;:!?])(?=[A-Za-z])","$1 ");
        text=Regex.Replace(text,@"(?i)\b([a-z]+)\s*['’]\s*(s|d|re|m|ll|ve|t)\b","$1'$2");
        text=Regex.Replace(text,@"([.!?]\s+)([a-z])(?=[a-z]+\b)",m=>m.Groups[1].Value+m.Groups[2].Value.ToUpperInvariant());
        return Regex.Replace(text,@"(?<![\w./_-])i(?![\w./_-])","I");
    }
    // Treat automatic punctuation separately from dictated commands and literal
    // spans. A comma is provisional until the next character actually arrives.
    bool InnerOnly=>cfg.InnerCommas&&cfg.Commas&&!cfg.Periods&&!cfg.Questions&&!cfg.Exclamations;
    static readonly Regex autoMarks=new(@"[。｡．！？!?；;、…“”‘’「」『』《》【】（）～]+|\.{2,}|(?<![a-zA-Z0-9])\.|\.(?![a-zA-Z0-9])|(?<!\d)[:：]|[:：](?!\d)");
    static readonly Regex repeatedComma=new(@"[,，](?:\s*[,，])+");
    static string InnerProse(string text){
        text=autoMarks.Replace(text,m=>{
            int a=m.Index-1,b=m.Index+m.Length;
            return a>=0&&b<text.Length&&char.IsAsciiLetterOrDigit(text[a])&&char.IsAsciiLetterOrDigit(text[b])?" ":"";
        });
        return repeatedComma.Replace(text,m=>m.Value[..1]);
    }
    public string Format(string source,bool final)=>Format(source,final,true,out _);
    string Format(string source,bool final,bool startSentence,out char comma){
        string value=Formatted(source,final,out bool explicitSymbol);
        comma='\0';
        if(InnerOnly&&!explicitSymbol){
            value=value.Trim().TrimStart(',', '，').TrimStart();
            if(value.Length>0&&value[^1] is ',' or '，'){
                comma=value[^1];
                value=value.TrimEnd(',', '，',' ');
            }
        }
        if(cfg.English()&&startSentence&&value.Length>0&&char.IsAsciiLetterLower(value[0])&&
           !value.StartsWith("npm",StringComparison.Ordinal)&&!literal.IsMatch(value.Split(' ',2)[0])&&
           (value.Length==1||!char.IsUpper(value[1]))&&cfg.Profile!=AppProfile.Search)
           return char.ToUpperInvariant(value[0])+value[1..];
        return value;
    }
    string Formatted(string source,bool final,out bool explicitSymbol) {
        explicitSymbol=false;
        string t=unsafeChars.Replace(source," ").Trim();
        if(cfg.Symbols){
            string key=t.TrimEnd('。','，','！','？','.','!','?',',',' ');
            if(englishSymbols.TryGetValue(key,out var symbol)||symbols.TryGetValue(key,out symbol)){
                explicitSymbol=true;return final?symbol:"";
            }
        }
        if(t.AsSpan().IndexOfAny(":/\\@\x60-_.")<0)return FormatWords(t);
        int start=0;
        StringBuilder result=null;
        foreach(Match match in literal.Matches(t)){
            result??=new(t.Length);
            if(match.Index>start)result.Append(FormatWords(t[start..match.Index]));
            int n=match.Length;
            if(!cfg.Periods&&n>1&&match.ValueSpan[^1]=='.'&&match.ValueSpan[^2]!='.')n--;
            result.Append(t,match.Index,n);
            start=match.Index+match.Length;
        }
        if(result==null)return FormatWords(t);
        if(start<t.Length)result.Append(FormatWords(t[start..]));
        return result.ToString();
    }
    string FormatWords(string t){
        if(cfg.English()){
            t=EnglishProse(t);
            if(cfg.Units)t=englishMeasure.Replace(t,Measure);
        }
        if(InnerOnly)t=InnerProse(t);
        if(!cfg.Periods)t=WithoutPeriods(t);
        if(!cfg.Commas)t=Regex.Replace(t,@"，|(?<!\d),|,(?!\d)","");
        if(!cfg.Questions)t=Regex.Replace(t,@"？|\?(?=$|[\s”’」』）)""'])","");
        if(!cfg.Exclamations)t=Regex.Replace(t,@"！|!(?=$|[\s”’」』）)""'])","");
        if(cfg.Units) t=unitPattern.Replace(t,m=>Quantity(m.Groups["n"].Value)+units[m.Groups["u"].Value]);
        if(cfg.SmartApps&&cfg.BuiltIn){
            t=Models(t);
            t=versions.Replace(t,m=>m.Groups[1].Value+m.Groups[2].Value+m.Groups[3].Value+Digits(m.Groups[4].Value));
            t=gpu.Replace(t,m=>m.Groups[1].Value.ToUpperInvariant()+" "+Digits(m.Groups[2].Value));
            t=Regex.Replace(t,@"(?<![\d.])([0-9]+)点([0-9]{1,2})(?=元|美元|人民币)","$1.$2");
        }
        t=lex.Apply(t);
        return cfg.Spacing?Spaced(t):t;
    }
    // The service can resend earlier intermediate results. A completed sentence is immutable.
    public string Update(JsonNode sentence) {
        if(sentence==null||(bool?)sentence["heartbeat"]==true)return null;
        int id=(int?)sentence["sentence_id"]??-1;if(id<0)return null;
        bool done=(bool?)sentence["sentence_end"]==true;
        if(parts.TryGetValue(id,out var previous)&&previous.done||id<latest&&!parts.ContainsKey(id))return last;
        string source=(string)sentence["text"]??"";
        if(source.Length==0&&!done)return null;
        bool startSentence=true;
        if(cfg.English()&&parts.Count>0){
            var prior=parts.LastOrDefault(p=>p.Key<id&&p.Value.text.Length>0).Value.text;
            if(!string.IsNullOrEmpty(prior)&&",;:(".Contains(prior[^1]))startSentence=false;
            if(InnerOnly&&parts.LastOrDefault(p=>p.Key<id&&p.Value.text.Length>0).Value.comma!=0)startSentence=false;
        }
        char comma='\0';
        var t=(id>=latest?phrases?.Match(source,done)??actions?.Transform(source,done,act=>{
            var prior=parts.Where(p=>p.Key<id&&p.Value.done&&p.Value.text.Length>0).LastOrDefault().Value.text;
            Command?.Invoke(act,prior);
        }):null)??Format(source,done,startSentence,out comma);
        latest=Math.Max(latest,id);
        parts[id]=(t,done,comma);
        var sb=new StringBuilder(last.Length+16);
        char deferred='\0';
        foreach(var part in parts.Values) {
            t=part.text;
            if(t.Length==0)continue;
            if(deferred!=0&&t[0] is not ('，' or ',' or '\n' or ' ')){
                sb.Append(deferred);
                if(deferred==','&&!cfg.English()&&char.IsAsciiLetter(t[0]))sb.Append(' ');
            }
            deferred=part.comma;
            if(sb.Length>0&&NeedsSpace(sb[^1],t[0],cfg.English(),cfg.Spacing))sb.Append(' ');
            sb.Append(t);
        }
        return last=sb.ToString();
    }
    public static (int erase,string add) Diff(string a,string b) {
        if(a==b)return (0,"");
        if(a.Length==0)return (0,b);
        // Common Chinese and ASCII append path. Preserve full grapheme boundaries otherwise.
        if(b.Length>a.Length&&b.StartsWith(a,StringComparison.Ordinal)&&
             (char.IsAsciiLetterOrDigit(b[a.Length])||b[a.Length] is >= '\u4e00' and <= '\u9fff'))return (0,b[a.Length..]);
        var x=StringInfo.ParseCombiningCharacters(a);var y=StringInfo.ParseCombiningCharacters(b);int i=0;
        while(i<x.Length&&i<y.Length) {
            var u=a.AsSpan(x[i],(i+1<x.Length?x[i+1]:a.Length)-x[i]);
            var v=b.AsSpan(y[i],(i+1<y.Length?y[i+1]:b.Length)-y[i]);
            if(!u.SequenceEqual(v))break;
            i++;
        }
        return (x.Length-i,b[(i<y.Length?y[i]:b.Length)..]);
    }
}
