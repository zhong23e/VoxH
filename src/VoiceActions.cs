enum VoiceAction { Line, Paragraph, Comma, Left, Right, Previous, Undo, Stop }
sealed class VoiceActions {
    public const string Defaults="换行=换行\n下一段=下一段\n逗号=逗号\n左括号=左括号\n右括号=右括号\n删除上一句话=删上句\n撤销刚才的输入=撤销\n停止听写=停止";
    public const string EnglishDefaults="new line=line\nnew paragraph=paragraph\ncomma=comma\nopen parenthesis=left\nclose parenthesis=right\ndelete previous sentence=previous\nundo dictation=undo\nstop dictation=stop";
    static readonly string[] names=["line","paragraph","comma","left","right","previous","undo","stop"];
    readonly bool english;
    static readonly string[] targets=["换行","下一段","逗号","左括号","右括号","删上句","撤销","停止"];
    readonly Dictionary<string,VoiceAction> map=new(StringComparer.OrdinalIgnoreCase);
    public VoiceActions(string source,bool english=false){
        this.english=english;
        foreach(var raw in (string.IsNullOrWhiteSpace(source)?(english?EnglishDefaults:Defaults):source).Split('\n')){
            if(string.IsNullOrWhiteSpace(raw))continue;
            var pair=raw.Split('=',2,StringSplitOptions.TrimEntries);
            int kind=Array.IndexOf(targets,pair[^1]);
            if(kind<0)kind=Array.IndexOf(names,pair[^1].ToLowerInvariant());
            if(pair.Length!=2||pair[0].Length is <2 or >32||kind<0||map.Count>=64||!map.TryAdd(pair[0],(VoiceAction)kind))
                throw new FormatException("指令需使用「口令=动作」，口令为 2 至 32 字，不可重复。");
        }
    }
    public bool Contains(string word)=>map.ContainsKey(word);
    public string Transform(string raw,bool final,Action<VoiceAction> action){
        var text=raw.Trim().TrimEnd('。','，','！','？',',','.','!','?',' ');
        if(!final)return map.Keys.Any(k=>k.StartsWith(text,StringComparison.OrdinalIgnoreCase))?"":null;
        if(!map.TryGetValue(text,out var id))return null;
        switch(id){
            case VoiceAction.Line:return "\n";
            case VoiceAction.Paragraph:return "\n\n";
            case VoiceAction.Comma:return english?",":"，";
            case VoiceAction.Left:return english?"(":"（";
            case VoiceAction.Right:return english?")":"）";
            default:action?.Invoke(id);return "";
        }
    }
}

// Shortcuts are plain, single-line text. Never feed them into command parsing,
// punctuation conversion, the clipboard, vocabulary uploads or shell execution.
sealed class PhraseBook {
    readonly Dictionary<string,string> items=new(StringComparer.OrdinalIgnoreCase);
    public PhraseBook(Options options) {
        var commands=options.VoiceCommands?new VoiceActions(options.CommandMap,options.English()):null;
        int line=0;
        foreach(string raw in (options.PhraseMap??"").Split('\n')){
            line++;
            if(string.IsNullOrWhiteSpace(raw))continue;
            var pair=raw.TrimEnd('\r').Split('=',2,StringSplitOptions.TrimEntries);
            string key=pair[0];
            if(pair.Length!=2||key.Length is <2 or >32||key!=Clean(key)||pair[1].Length is <1 or >512||
                raw.TrimEnd('\r').Any(c=>char.IsControl(c)||c is '\u2028' or '\u2029'))
                throw new FormatException($"快捷短语第 {line} 行应为「口令=文字」。口令 2 至 32 字，末尾不要加标点，正文 1 至 512 字。");
            if(commands?.Contains(key)==true||!items.TryAdd(key,pair[1]))
                throw new FormatException($"快捷短语第 {line} 行的口令重复或与语音指令冲突。");
            if(items.Count>100)throw new FormatException("最多保存 100 条快捷短语。");
        }
    }
    static string Clean(string s)=>s.Trim().TrimEnd('。','，','！','？',',','.','!','?',' ');
    public string Match(string source,bool final){
        var key=Clean(source);
        if(key.Length is 0 or >32)return null;
        if(final)return items.GetValueOrDefault(key);
        return items.Keys.Any(k=>k.StartsWith(key,StringComparison.OrdinalIgnoreCase))?"":null;
    }
}
