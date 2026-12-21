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
    internal static string ReplaceWord(string source,string wrong,string right){
        if(!WordAllowed(wrong)||!WordAllowed(right)||wrong.Trim()==right.Trim())throw new FormatException();
        var lines=source.Split('\n').ToList();
        string pair=wrong.Trim()+"="+right.Trim();
        int i=lines.FindIndex(row=>row.Split('=',2)[0].Trim().Equals(wrong.Trim(),StringComparison.OrdinalIgnoreCase));
        if(i<0)lines.Add(pair);else lines[i]=pair;
        string result=string.Join("\n",lines).Trim();
        if(result.Length>39000)throw new FormatException();
        _=new Lexicon(new(Words:result));
        return result;
    }
}
partial class Live {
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
                if(Bridge.Check(Bridge.Settings)||Local.Current!=original||session!=null){
                    hint.Text=en?"Settings have changed. Reopen the correction window.":"设置有变化，请关闭设置并重新纠错。";return;
                }
                try{
                    string entries=EditorTarget.ReplaceWord(original.Words,from.Text.Trim(),to.Text.Trim());
                    Local.Save(original with{Words=entries});ui.DialogResult=DialogResult.OK;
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
        var to=new TextBox{Left=20,Top=99,Width=370,MaxLength=64,TabIndex=1};
        var hint=Caption(upload?
            en?"Saves to your dictionary. Enabled Qwen hotwords may be sent.":"保存到个人词典。已启用千问热词的账号可能会发送该词。":
            en?"Applies to future dictation. A matching rule will be replaced.":"下次听写生效。已有同名词条会更新，原文保留。",138,55);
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
