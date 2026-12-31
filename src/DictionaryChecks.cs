// Synthetic terms only. No selection, user dictionary, service or clipboard access.
static class DictionaryChecks {
    internal static void Run(Action<bool,string> check){
        check(CandidateBook.Compare("打开GitHUB",2,"打开GitHub")==("GitHUB","GitHub")&&
              CandidateBook.Compare("这个APi",1,"这个API")==("APi","API")&&
              CandidateBook.Compare("使用科德克斯",4,"使用Codex")==("科德克斯","Codex"),
              "keep a whole technical word on partial or mixed-language corrections");
        check(CandidateBook.Compare("切换G P U",5,"切换GPU")==("G P U","GPU")&&
              CandidateBook.Compare("打开模型",2,"打开Qwen3-ASR")==("模型","Qwen3-ASR"),
              "learn spaced acronyms and short technical model names");
        check(CandidateBook.Compare("这个App",1,"这个Api")==null&&
              CandidateBook.Compare("项目GitHub",6,"其他Code")==null&&
              CandidateBook.Compare("文件/test",4,"文件/Text")==null&&
              CandidateBook.Compare("试用版本",2,"试用123456")==null&&
              CandidateBook.Compare("编辑地址",2,"编辑abc@test.com")==null&&
              CandidateBook.Compare("打开程序",2,"打开hello world")==null,
              "skip unrelated or ambiguous edits, paths, numbers and addresses");
        var suggestions=new CandidateBook();
        var sample=("切换模型","切换设备");
        check(!suggestions.Offer(sample)&&suggestions.Pending==null&&suggestions.Offer(sample)&&
              suggestions.Pending==sample,"require repeated changes and explicit review");
        suggestions.Dismiss();
        check(!suggestions.Offer(sample)&&suggestions.Pending==null,"dismiss suppresses repeats for this session");
        check(DictionaryChange.Suggest("g p u")=="GPU"&&DictionaryChange.Suggest("git hub")=="GitHub"&&
              DictionaryChange.Suggest("科德克斯")=="Codex"&&DictionaryChange.Suggest(null)==""&&
              DictionaryChange.Suggest("GitHub")=="","manual correction suggests known spellings only");
        const string initial="词条=VoxLocal\n# note\n术语=PublicTerm";
        var edit=DictionaryChange.Create(initial,"词条","MyLocalName");
        var options=new Options(Words:edit.After,SendWords:true);
        var lex=new Lexicon(options);
        check(lex.Apply("词条和术语")=="MyLocalName和PublicTerm"&&lex.PersonalCount==2&&
              !lex.Vocabulary.ContainsKey("MyLocalName")&&lex.Vocabulary.ContainsKey("PublicTerm"),
              "locally taught entries are excluded from hotwords while normal entries still work");
        check(edit.AppliesTo(edit.After)&&!edit.AppliesTo(edit.After+"\nnew")&&edit.Before==initial,
              "guard dictionary undo against later changes");
        var replaced=DictionaryChange.Create(edit.After,"词条","GPU");
        var merged=Lexicon.Merge("保留词条",replaced.After);
        var imported=new Lexicon(options with{Words=merged.text,Profile=AppProfile.Development});
        check(imported.Apply("词条")=="GPU"&&!imported.Vocabulary.ContainsKey("GPU")&&
              merged.added==2&&Lexicon.Merge(merged.text,"词条=重复").skipped==1,
              "local-only marker survives replacement and import, including built-in aliases");
        suggestions.Undo=edit;suggestions.Clear();
        check(suggestions.Undo==null,"lock clears the dictionary undo record");
    }
}
