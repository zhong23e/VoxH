// Process memory only. No timestamps, audio, identifiers, clipboard or text
// from the editor. This buffer is never sent to the settings WebView or diagnostics.
sealed class RecentDictations {
    readonly List<string> entries=new();
    public int Count=>entries.Count;
    public void Add(string text){
        if(string.IsNullOrWhiteSpace(text))return;
        int start=Math.Max(0,text.Length-4096);
        if(start>0&&char.IsLowSurrogate(text[start]))start++;
        entries.Insert(0,text[start..]);
        if(entries.Count>10)entries.RemoveAt(10);
    }
    public void Clear()=>entries.Clear();
    public override string ToString()=>string.Join("\r\n\r\n────────────\r\n\r\n",entries);
}
partial class Live {
    readonly RecentDictations history=new();
    Form historyView;
    void ClearHistory(){
        history.Clear();
        historyView?.Close();
    }
    void ShowHistory(){
        if(session!=null||sessionLocked||sleeping||!Local.Current.KeepHistory||history.Count==0)return;
        if(historyView!=null){historyView.Activate();return;}
        bool en=Language.English;
        var form=historyView=new Form{
            Text=en?"VoxH · Recent dictations":"VoxH · 最近听写",StartPosition=FormStartPosition.CenterScreen,
            ClientSize=new(570,400),MinimumSize=new(400,280),Padding=new Padding(18),Font=new Font("Microsoft YaHei UI",10)
        };
        var list=new TextBox{Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,Text=history.ToString(),ScrollBars=ScrollBars.Vertical};
        var clear=new Button{Text=en?"Clear history":"清空历史",Dock=DockStyle.Bottom,Height=36};
        form.Controls.Add(list);
        form.Controls.Add(new Label{Dock=DockStyle.Top,Height=38,Text=en?"Newest first. Select text and press Ctrl + C to copy.":"最新内容在上方。选中文字后按 Ctrl + C 复制。"});
        form.Controls.Add(clear);
        clear.Click+=(_,_)=>ClearHistory();
        form.FormClosed+=(_,_)=>{list.Clear();historyView=null;};
        form.Show();
    }
}
