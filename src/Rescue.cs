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
 // What a partly accepted batch left in the editor: every Backspace and
 // character before the first refused event (a half-sent one is released).
 internal static string OnScreen(string shown,uint sent,int erase,string add){
    int done=(int)Math.Min((sent+1)/2,(uint)(erase+add.Length));
    int gone=Math.Min(done,erase),typed=done-gone;
    if(gone>shown.Length)return null;
    var text=shown[..^gone]+add[..typed];
    return text.Length>0&&char.IsHighSurrogate(text[^1])?null:text;
 }
 bool Interrupted(Session x,string shown=null){
    if(!x.cfg.Rescue||!Local.Current.Rescue||!x.started||x.stopped||x!=session||x.target==null||
       sleeping||sessionLocked||exiting||!fragment.Store(shown??x.shown,x.pending,Environment.TickCount64))return false;
    forgetFragment.Start();
    Tip("还有未写入的字。60 秒内在输入框按 Ctrl + Alt + Shift + V 恢复。");
    return true;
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
    !original.Composing&&!current.Composing&&original.Offset==current.Offset&&Restorable(original);
 // A generic compatibility target has no caret offset (-1 on both sides), so
 // a moved caret would go unnoticed. Only ClawChat (click identity) and the
 // append-only KuGou search box carry enough evidence to restore blindly.
 static bool Restorable(EditorTarget e)=>!e.Fallback||e.ClawChat||e.Search;
 async void RestoreFragment(nint window,int action,int changes){
    if(restoring||window==0||session!=null||OwnPanel(window))return;
    restoring=true;
    try{
        bool Here()=>!sessionLocked&&!sleeping&&!exiting&&session==null&&action==physicalAction&&
            changes==Volatile.Read(ref focusChanges)&&window==GetForegroundWindow()&&
            Local.Current.Rescue&&fragment.Peek(Environment.TickCount64)!=null;
        if(!Here())return;
        string app=AppName(window);
        if(app.Length==0||Profiles.Blocked(Local.Current,app))return;
        nint original=TargetFocus();
        if(original==0)return;
        // Use the same compatibility rules as dictation. No preparatory
        // audio capture, no focus changes, and never read editor contents.
        bool denied=false;
        Task<FocusMatch> Probe()=>LocateField(window,app,false,()=>Here()&&!denied,()=>denied=true,CancellationToken.None);
        var first=await Probe();
        nint hwnd=first.Handle;
        if(!Here()||denied||hwnd!=original||first.Editor==null||first.Editor.Selected||first.Editor.Composing||!Restorable(first.Editor)){
            if(Here())Tip(Language.English?"Choose a writable field or open Dictation pad from the tray.":"请选中可写输入框，或从托盘打开听写草稿后恢复。");
            return;
        }
        long until=Environment.TickCount64+1600;
        while(Here()&&(Mod()||Down(86))&&Environment.TickCount64<until)await Task.Delay(18);
        if(!Here()||Mod()||Down(86)||TargetFocus()!=hwnd)return;
        await Task.Delay(45);
        var second=await Probe();
        if(!Here()||denied||hwnd!=second.Handle||!SafeDestination(first.Editor,second.Editor)||
           Down(1)||Down(2)||Composing(hwnd))return;
        var value=fragment.Peek(Environment.TickCount64);
        if(value==null)return;
        var keys=new Input[value.Length*2];
        int i=0;
        foreach(char c in value){keys[i++]=K(0,4,c);keys[i++]=K(0,6,c);}
        if(!Here()||TargetFocus()!=hwnd||!second.Editor.MatchesClick(chatClick)||Mod()||Down(1)||Down(2)||Down(86))return;
        uint sent=SendInput((uint)i,keys,40);
        if(sent%2==1)SendInput(1,[keys[sent]],40); // never leave a key down
        int typed=(int)((sent+1)/2);
        if(typed>=value.Length)ClearFragment();
        else if(sent>0){
            // Keep what was not accepted for another Ctrl + Alt + Shift + V.
            string rest=value[typed..];
            if(char.IsLowSurrogate(rest[0]))rest=rest[1..];
            if(fragment.Store("",rest,Environment.TickCount64)){forgetFragment.Stop();forgetFragment.Start();}
            else ClearFragment();
        }
        if(sent!=i)Tip(fragment.Peek(Environment.TickCount64)!=null&&sent>0?
            "输入框没有接收全部文字。剩余文字可在 60 秒内再按 Ctrl + Alt + Shift + V 恢复。":"输入框没有接收全部文字。");
    }catch{
        if(!exiting&&!sessionLocked&&!sleeping&&fragment.Peek(Environment.TickCount64)!=null)
            Tip(Language.English?"Could not restore. Try again in Dictation pad.":"恢复失败，请打开托盘中的「听写草稿」重试。");
    }finally{restoring=false;}
 }
}
