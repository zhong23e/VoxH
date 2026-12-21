// One uncommitted, append-only fragment. Never copy the editor, audio or a
// replacement that would require erasing already delivered text.
sealed class PendingFragment {
    string text;
    long expires;
    public string Peek(long now)=>now<expires?text:null;
    public void Clear(){text=null;expires=0;}
    public bool Store(string shown,string pending,long now){
        Clear();
        if(string.IsNullOrEmpty(pending)||!pending.StartsWith(shown,StringComparison.Ordinal))return false;
        string rest=pending[shown.Length..];
        if(rest.Length is 0 or >2000||string.IsNullOrWhiteSpace(rest)||rest.Any(char.IsControl))return false;
        text=rest;expires=now+60000;return true;
    }
}

partial class Live {
 readonly PendingFragment fragment=new();
 readonly System.Windows.Forms.Timer forgetFragment=new(){Interval=60000};
 bool restoreHeld,restoring;
 void ClearFragment(){fragment.Clear();forgetFragment.Stop();}
 void Interrupted(Session x){
    if(!x.cfg.Rescue||!Local.Current.Rescue||!x.started||x.stopped||x!=session||x.target==null||
       sleeping||sessionLocked||exiting||!fragment.Store(x.shown,x.pending,Environment.TickCount64))return;
    forgetFragment.Start();
    Tip("还有未写入的字。60 秒内在输入框按 Ctrl + Alt + Shift + V 恢复。");
 }
 void EndAfterFocusLoss(Session x){
    bool early=x.written==0&&x.clock.ElapsedMilliseconds<3500&&x.window==GetForegroundWindow();
    Interrupted(x);
    Cancel(true);
    if(early){
        Bridge.Issue=2;bridge.Publish();
        if(fragment.Peek(Environment.TickCount64)==null)
            Tip(Language.English?"Dictation stopped because the input field lost focus.":"听写已停止，启动后没能持续确认输入框焦点。");
    }
 }
 internal static bool SafeDestination(EditorTarget original,EditorTarget current)=>
    original!=null&&current!=null&&original.SameAs(current)&&!original.Selected&&!current.Selected&&
    !original.Composing&&!current.Composing&&original.Offset==current.Offset;
 async void RestoreFragment(nint window,int action){
    if(restoring||window==0||session!=null||OwnPanel(window))return;
    restoring=true;
    try{
        bool Here()=>!sessionLocked&&!sleeping&&!exiting&&session==null&&action==physicalAction&&
            window==GetForegroundWindow()&&Local.Current.Rescue&&fragment.Peek(Environment.TickCount64)!=null;
        if(!Here())return;
        string app=AppName(window);
        if(app.Length==0||Profiles.Blocked(Local.Current,app))return;
        nint hwnd=TargetFocus();
        if(hwnd==0)return;
        EditorTarget ProbeDest(int step)=>EditorTarget.Read(false,hwnd,step);
        var first=await FocusAcquisition.GatedRead(()=>ProbeDest(1),550);
        if(!Here()||first==null||first.Selected||first.Composing)return;
        long until=Environment.TickCount64+1600;
        while(Here()&&(Mod()||Down(86))&&Environment.TickCount64<until)await Task.Delay(18);
        if(!Here()||Mod()||Down(86)||TargetFocus()!=hwnd)return;
        var second=await FocusAcquisition.GatedRead(()=>ProbeDest(2),550);
        if(!Here()||!SafeDestination(first,second)||Down(1)||Down(2)||Composing(hwnd))return;
        var value=fragment.Peek(Environment.TickCount64);
        if(value==null)return;
        var keys=new Input[value.Length*2];
        int i=0;
        foreach(char c in value){keys[i++]=K(0,4,c);keys[i++]=K(0,6,c);}
        if(!Here()||TargetFocus()!=hwnd||Mod())return;
        uint sent=SendInput((uint)i,keys,40);
        if(sent>0)ClearFragment();
        if(sent!=i)Tip("输入框没有接收全部文字。");
    }catch{}finally{restoring=false;}
 }
}
