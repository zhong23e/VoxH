// The log contains counters and enums only. It never retains a Session, Options,
// target, dictated text, endpoint, title, audio, exception, or user dictionary.
enum RunEnd { None, Cancelled, EarlyStop, Focus, Protected, NoField, Configuration, Silence,
              TimedOut, Rejected, Device, Transport, Pending, NoVoice, NoWords, Written, Editing, Unknown }

sealed partial class Session {
    internal RunEnd endCause;
    internal int runIssue;
    internal bool partialWrite;
    internal volatile bool quietEnded,tailWarning;
    internal long settledAt;
    internal bool loadingShown;
    internal long pressedDelay;
    internal bool TimedOutFinishing=>Finishing&&cancel.IsCancellationRequested&&micError==null&&!mic.IsCancellationRequested;
    internal void EndReason(RunEnd cause,int issue=0){
        if(endCause==RunEnd.None)endCause=cause;
        if(issue!=0)runIssue=issue;
    }
}

readonly record struct RunEntry(DateTime Time,Sample Data,RunEnd Cause,int Issue,bool Started,
    bool Partial,long ReadyToSpeak,long FinishMs,int GpuStarts,bool GpuReady,int Accepted,int Rejected,int Timeout,int Skipped,int Releases) {
    internal static RunEntry From(Session x){
        var s=x.Report();
        var cause=x.endCause;
        if(cause==RunEnd.None)cause=!x.started?RunEnd.NoField:
            x.apiIssue>0?RunEnd.Transport:x.tailWarning?RunEnd.Pending:
            s.Written>0?RunEnd.Written:s.Blocked?RunEnd.Editing:
            s.Heard>0?RunEnd.Pending:s.Speech==0?RunEnd.NoVoice:x.quietEnded?RunEnd.Silence:RunEnd.NoWords;
        int issue=x.runIssue!=0?x.runIssue:x.apiIssue!=0?x.apiIssue:x.cloudIssue;
        long setup=x.started&&s.Mic>0?x.pressedDelay+Math.Max(s.Focus,s.Mic):0;
        long finish=x.finishStarted>0&&x.settledAt>0?Math.Max(1,x.settledAt-x.finishStarted):0;
        return new(DateTime.Now,s,cause,issue,x.started,x.partialWrite,setup,finish,x.gpuStarts,x.gpuReady,
            x.gpuAccepted,x.gpuRejected,x.gpuTimeouts,x.gpuSkipped,x.gpuReleases);
    }
    internal string Route=>!Started||!Data.Offline&&!Data.Cloud?"—":Language.T(Data.Route);
    internal string Outcome {
        get {
            bool en=Language.English;
            string detail=Cause switch {
                RunEnd.Cancelled=>en?"Cancelled":"主动取消",
                RunEnd.EarlyStop=>en?"Stopped before output":"出字前停止",
                RunEnd.Focus=>en?"Focus changed":"焦点变化",
                RunEnd.Protected=>en?"Protected field":"输入框受保护",
                RunEnd.NoField=>en?"Unverified field":"未确认输入框",
                RunEnd.Configuration=>en?"Check settings":"配置不可用",
                RunEnd.Silence=>en?"Idle timeout":"静音自动停止",
                RunEnd.TimedOut=>en?"Final result timeout":"收尾超时",
                RunEnd.Rejected=>en?"Write failed":"写入未完成",
                RunEnd.Device=>en?"Microphone issue":"麦克风异常",
                RunEnd.Transport=>en?"Service issue":"服务异常",
                RunEnd.Pending=>en?"Unconfirmed text":"尾字未确认",
                RunEnd.NoVoice=>en?"No speech detected":"没检测到讲话",
                RunEnd.NoWords=>en?"Sound, no result":"有声音，未返回文字",
                RunEnd.Written=>en?"Written":"已上屏",
                RunEnd.Editing=>en?"Editing or composing":"编辑或选词中",
                _=>en?"Unconfirmed":"原因未确认"
            };
            if(Partial)return (en?"Partial · ":"部分写入 · ")+detail;
            return Data.Written>0&&Cause!=RunEnd.Written?(en?"Written · ":"已上屏 · ")+detail:detail;
        }
    }
    internal string Details {
        get{
            var en=Language.English;
            string info=Issue>0?Bridge.Diagnosis(Issue,en).title:Data.Reason!=Handoff.None?Language.T(Data.RouteNote):"";
            string timing=Started?Language.T(Data.TimingNote):"";
            if(Data.LocalReady>0)timing+=(en?" · Local ready ":" · 本地就绪 ")+Sample.Ms(Data.LocalReady);
            string gpu=GpuStarts>0||Skipped>0?
              en?$"GPU starts {GpuStarts} · Ready {(GpuReady?"yes":"no")} · Accepted {Accepted} · Kept CPU {Rejected} · Timeouts {Timeout} · Skipped {Skipped} · Releases {Releases}":
              $"GPU 启动 {GpuStarts} · 就绪 {(GpuReady?"是":"否")} · 采纳 {Accepted} · 保留首轮 {Rejected} · 超时 {Timeout} · 跳过 {Skipped} · 释放 {Releases}":
              Data.Offline&&!Data.Server?(en?"CPU only":"本次仅 CPU 识别"):"";
            return string.Join(Environment.NewLine,new[]{info,timing,gpu}.Where(s=>s.Length>0));
        }
    }
}

sealed class RunLog {
    readonly SortedDictionary<long,RunEntry> entries=new();
    public RunEntry? Last=>entries.Count==0?null:entries.Last().Value;
    public IEnumerable<RunEntry> Recent=>entries.Values.Reverse();
    public void Clear()=>entries.Clear();
    public void Add(Session x){
        entries[x.sequence]=RunEntry.From(x);
        while(entries.Count>20)entries.Remove(entries.Keys.First());
    }
}

partial class Live {
    static string SwitchCaption(Handoff reason)=>reason switch{
        Handoff.Timeout=>Language.English?"Timeout · Local":"云端超时，已转本地",
        Handoff.Interrupted=>Language.English?"Offline · Local":"云端中断，已转本地",
        Handoff.NoResult=>Language.English?"No text · Local":"云端无字，已转本地",
        _=>Language.English?"Switched to local":"已切到本地"
    };
    readonly RunLog diagnostics=new();
    Form logWindow;
    Action refreshLog;
    void RecordRun(Session x){
        if(exiting||sessionLocked||sleeping)return;
        diagnostics.Add(x);
        refreshLog?.Invoke();
    }
    void ClearLog(){diagnostics.Clear();logWindow?.Close();}
    void ShowLog(){
        if(exiting||sessionLocked||sleeping||session!=null)return;
        if(logWindow!=null){logWindow.Activate();return;}
        bool en=Language.English;
        var form=logWindow=new Form{
            Text=en?"VoxH · Dictation diagnostics":"VoxH · 听写诊断",StartPosition=FormStartPosition.CenterScreen,
            AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new(886,532),MinimumSize=new(710,445),
            Font=new Font("Microsoft YaHei UI",10),Padding=new Padding(20),
            BackColor=SystemColors.Window,ForeColor=SystemColors.WindowText
        };
        var grid=new ListView{View=View.Details,Dock=DockStyle.Fill,MultiSelect=false,HideSelection=false,
            FullRowSelect=true,HeaderStyle=ColumnHeaderStyle.Nonclickable,BorderStyle=BorderStyle.FixedSingle};
        string[] labels=en?["Time","Service","Outcome","Mic ready","First text","Finish","Chars"]:
            ["时间","实际识别","结果","按键到可说","开口到首字","收尾用时","字数"];
        int[] widths=[84,140,194,106,110,100,62];
        for(int i=0;i<labels.Length;i++)grid.Columns.Add(labels[i],widths[i]);
        var detail=new Label{Dock=DockStyle.Bottom,Height=103,Padding=new Padding(0,12,0,0)};
        var note=new Label{Dock=DockStyle.Top,Height=42,Text=en?
            "Last 20 attempts in memory. Select a row for details. No audio or transcribed text.":
            "最近 20 次尝试 · 选择一行查看耗时和 GPU 复核情况。仅保存在本次运行内存中，不含录音或原文。"};
        grid.SelectedIndexChanged+=(_,_)=>detail.Text=grid.SelectedItems.Count==1?((RunEntry)grid.SelectedItems[0].Tag).Details:"";
        form.Controls.AddRange([grid,detail,note]);
        refreshLog=()=>{
            grid.BeginUpdate();grid.Items.Clear();
            foreach(var r in diagnostics.Recent){
                var row=new ListViewItem(new string[]{r.Time.ToString("HH:mm:ss"),r.Route,r.Outcome,
                    Sample.Ms(r.ReadyToSpeak),Sample.Ms(r.Data.FromSpeech),Sample.Ms(r.FinishMs),r.Data.Characters.ToString()}){Tag=r};
                grid.Items.Add(row);
            }
            grid.EndUpdate();
            if(grid.Items.Count>0)grid.Items[0].Selected=true;
            else detail.Text=en?"No attempts this session.":"本次运行暂无听写记录。";
        };
        form.FormClosed+=(_,_)=>{logWindow=null;refreshLog=null;};
        form.Shown+=(_,_)=>refreshLog?.Invoke();
        form.Show();
    }
}
