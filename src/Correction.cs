using NativeUI;
using static UiaIds;

sealed partial record EditorTarget {
    // Explicit shortcut only. Never issue Copy or read clipboard/document text.
    internal static string SelectedWord(nint window,nint focus){
        if(focus==0)return null;
        var el=Client.GetFocusedElementBuildCache(Cache);
        if(el==null||el.CachedHasKeyboardFocus==0||el.CachedIsPassword!=0||
           FromCached(el) is not { Selected:true,Composing:false }||
           el.GetCurrentPattern(UIA_TextPatternId) is not IUIAutomationTextPattern tp)return null;
        var ranges=tp.GetSelection();
        if(ranges?.Length!=1)return null;
        var text=ranges.GetElement(0)?.GetText(65);
        return WordAllowed(text)?text.Trim():null;
    }
    internal static bool WordAllowed(string s)=>s is { Length:>0 and <=64 }&&
        s.Any(char.IsLetterOrDigit)&&!s.Any(c=>char.IsControl(c)||c=='=')&&!s.TrimStart().StartsWith('#');
    internal static string ReplaceWord(string source,string wrong,string right,bool localOnly=false){
        if(!WordAllowed(wrong)||!WordAllowed(right)||wrong.Trim()==right.Trim())throw new FormatException();
        var lines=source.Split('\n').ToList();
        string pair=(localOnly?Lexicon.LocalMarker:"")+wrong.Trim()+"="+right.Trim();
        int i=lines.FindIndex(row=>Lexicon.Rule(row,out _).Split('=',2)[0].Trim().Equals(wrong.Trim(),StringComparison.OrdinalIgnoreCase));
        if(i<0)lines.Add(pair);else lines[i]=pair;
        string result=string.Join("\n",lines).Trim();
        if(result.Length>39000)throw new FormatException();
        _=new Lexicon(new(Words:result));
        return result;
    }
}
// A single local dictionary edit can be undone during this unlocked session.
// Never restore other options, or overwrite a dictionary edited in Settings.
sealed record DictionaryChange(string Before,string After,string Wrong,string Right){
    internal static DictionaryChange Create(string original,string from,string to)=>
        new(original,EditorTarget.ReplaceWord(original,from,to,true),from.Trim(),to.Trim());
    internal bool AppliesTo(string current)=>After==current&&After!=Before;
    internal static string Suggest(string selected){
        if(!EditorTarget.WordAllowed(selected))return "";
        string compact=selected.Replace(" ","");
        if(compact.Length is <2 or >32)return "";
        // Only suggest known spellings. Do not guess capitalization of arbitrary names.
        var spelling=compact.ToLowerInvariant() switch{
            "api"=>"API","cpu"=>"CPU","gpu"=>"GPU","cli"=>"CLI","sdk"=>"SDK",
            "url"=>"URL","json"=>"JSON","http"=>"HTTP","https"=>"HTTPS",
            "nodejs" or "node.js"=>"Node.js","vscode"=>"VS Code","qwen3asr"=>"Qwen3-ASR",
            "gpt"=>"GPT","chatgpt"=>"ChatGPT","github"=>"GitHub","voxh"=>"VoxH",
            "openai"=>"OpenAI","codex"=>"Codex","clawchat"=>"ClawChat",
            _=>new Lexicon(new Options{Profile=AppProfile.Development}).Apply(selected)
        };
        return selected==spelling?"":spelling;
    }
}
partial class Live {
    bool CanUndoCorrection=>candidates.Undo?.AppliesTo(Local.Current.Words)==true;
    void SaveCorrection(Options options,string from,string to){
        var edit=DictionaryChange.Create(options.Words,from,to);
        if(edit.After==options.Words)return;
        _=new Lexicon(options with{Words=edit.After});
        Local.Save(options with{Words=edit.After});
        candidates.Undo=edit;
        Tip(Language.English?"Saved locally. Undo from the tray.":"已在本机保存纠词，可从托盘撤回。");
    }
    void UndoCorrection(){
        if(!CanUndoCorrection||exiting||sleeping||sessionLocked)return;
        if(session!=null||teaching||Bridge.Check(Bridge.Settings)){
            Tip(Language.English?"Stop dictation and close Settings first.":"请先停止听写并关闭设置。");return;
        }
        var edit=candidates.Undo;
        string prompt=Language.English?
            $"Undo “{edit.Wrong}” → “{edit.Right}” and restore the previous rule?":
            $"撤回「{edit.Wrong}」→「{edit.Right}」这次修改并恢复原规则？";
        if(MessageBox.Show(prompt,"VoxH",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes||
           candidates.Undo!=edit||!CanUndoCorrection||exiting||sleeping||sessionLocked||teaching||
           session!=null||Bridge.Check(Bridge.Settings))return;
        try{
            Local.Save(Local.Current with{Words=edit.Before});
            candidates.Undo=null;
            Tip(Language.English?"Dictionary restored.":"已撤回上次词典修改。");
        }catch{Tip(Language.English?"Could not restore the dictionary.":"词典未能恢复，请检查设置。");}
    }
    bool correctionHeld,teaching;
    async void TeachWord(nint window,nint focus){
        if(teaching||exiting||sessionLocked||sleeping||window==0||window!=GetForegroundWindow()||OwnPanel(window))return;
        bool en=Language.English;
        var app=AppName(window);
        if(app.Length==0||Profiles.SensitiveHost(app)||Profiles.Blocked(Local.Current,app))return;
        if(Bridge.Check(Bridge.Settings)){Tip(en?"Close Settings before adding a correction.":"请先关闭设置窗口再添加纠错词条。");return;}
        teaching=true;
        try{
            if(focus==0)return;
            string word;
            try{
                var selection=await FocusAcquisition.GatedRead(()=>
                    EditorTarget.IsHardBlocked(window,focus)?(blocked:true,text:(string)null):
                    (blocked:false,text:EditorTarget.SelectedWord(window,focus)),700);
                if(selection.blocked)return;
                word=selection.text;
            }catch{return;}
            if(exiting||session!=null||sessionLocked||sleeping||GetForegroundWindow()!=window||TargetFocus()!=focus)return;
            var original=Local.Current;
            var (form,from,to,hint,ok)=CorrectionDialog(en,word,original.SendWords||Profiles.List(original).Any(a=>a.Hotwords==true));
            using var ui=form;
            ok.Click+=(_,_)=>{
                if(exiting||sessionLocked||sleeping||Bridge.Check(Bridge.Settings)||Local.Current!=original||session!=null){
                    hint.Text=en?"Settings have changed. Reopen the correction window.":"设置有变化，请关闭设置并重新纠错。";return;
                }
                try{
                    SaveCorrection(original,from.Text.Trim(),to.Text.Trim());ui.DialogResult=DialogResult.OK;
                }catch{hint.Text=en?"Check both terms and dictionary size.":"请检查原词、正确写法及词典容量。";}
            };
            ui.ShowDialog();
        }finally{teaching=false;}
    }
    static (Form,TextBox,TextBox,Label,Button) CorrectionDialog(bool en,string word,bool upload){
        var ui=new Form{Text=en?"VoxH · Teach a word":"VoxH · 纠正听写",FormBorderStyle=FormBorderStyle.FixedDialog,
            StartPosition=FormStartPosition.CenterScreen,MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=true,
            AutoScaleMode=AutoScaleMode.None,ClientSize=new(410,250),Font=new Font("Microsoft YaHei UI",10)};
        Label Caption(string message,int y,int height=23){
            var label=new Label{Text=message,Left=20,Top=y,Width=370,Height=height,UseMnemonic=false};
            ui.Controls.Add(label);return label;
        }
        Caption(en?"Heard as":"识别成了",14);
        Caption(en?"Preferred spelling":"以后写作",74);
        var from=new TextBox{Text=word??"",Left=20,Top=39,Width=370,MaxLength=64,TabIndex=0};
        var to=new TextBox{Text=DictionaryChange.Suggest(word),Left=20,Top=99,Width=370,MaxLength=64,TabIndex=1};
        to.SelectAll();
        var hint=Caption(upload?
            en?"Replaces any matching rule locally. This correction will not be sent as a hotword.":"仅在本机替换，不作为云端热词发送。已有同名规则会更新，可从托盘撤回。":
            en?"Updates a matching rule locally. Undo from the tray.":"下次听写生效。已有同名规则会更新，可从托盘撤回。",138,55);
        var ok=new Button{Text=en?"Save":"保存",Left=297,Width=93,Top=200,Height=32,TabIndex=2};
        var cancel=new Button{Text=en?"Cancel":"取消",Left=196,Width=93,Top=200,Height=32,DialogResult=DialogResult.Cancel,TabIndex=3};
        ui.Controls.AddRange([from,to,ok,cancel]);ui.CancelButton=cancel;ui.AcceptButton=ok;
        ui.ActiveControl=word==null?from:to;
        ui.Load+=(_,_)=>{
            if(ui.DeviceDpi!=96)ui.Scale(new SizeF(ui.DeviceDpi/96f,ui.DeviceDpi/96f));
            var area=Screen.FromControl(ui).WorkingArea;
            ui.Location=new Point(area.Left+(area.Width-ui.Width)/2,area.Top+(area.Height-ui.Height)/2);
        };
        return (ui,from,to,hint,ok);
    }
    internal static bool CorrectionLayoutCheck(){
        foreach(bool en in new[]{false,true})foreach(bool selected in new[]{false,true})
        foreach(float factor in new[]{1f,1.25f,1.5f,2f}){
            var (form,from,to,hint,ok)=CorrectionDialog(en,selected?"Example":null,selected);
            using var ui=form;
            ui.Scale(new SizeF(factor,factor));
            if(ui.ActiveControl!=(selected?to:from)||from.Text!=(selected?"Example":"")||
               from.Bottom>=to.Top||to.Bottom>=hint.Top||hint.Bottom>=ok.Top||
               ui.Controls.Cast<Control>().Any(c=>!ui.ClientRectangle.Contains(c.Bounds)))return false;
        }
        return true;
    }
}
