using System.Threading.Channels;
using NativeUI;
using static UiaIds;

sealed partial class Session {
    internal Live.FieldGesture choosing;
    internal Options fieldDefaults;
    internal string inputApp;
    internal bool restrictedInput;
    readonly object audioGate=new();
    Queue<byte[]> heldAudio;
    // The capture thread continues to meter locally. During a click or Tab
    // transition no new audio reaches either a recognizer or a cloud service.
    internal bool QueueAudio(ChannelWriter<byte[]> output,byte[] frame){
        lock(audioGate){
            if(stopped){Array.Clear(frame);return true;}
            if(heldAudio==null)return output.TryWrite(frame);
            if(heldAudio.Count>=60){Array.Clear(frame);return false;}
            heldAudio.Enqueue(frame);return true;
        }
    }
    internal void HoldAudio(){
        lock(audioGate){
            DiscardHeldAudio();
            heldAudio=new();
        }
    }
    internal void DiscardHeldAudio(){
        lock(audioGate){
            if(heldAudio!=null)while(heldAudio.TryDequeue(out var b))Array.Clear(b);
            heldAudio=null;
        }
    }
    internal bool ResumeAudio(){
        lock(audioGate){
            var writer=pipe?.Writer;
            if(heldAudio==null||writer==null||!CanWrite(this))return false;
            while(heldAudio.TryDequeue(out var frame)){
                if(writer.TryWrite(frame))continue;
                Array.Clear(frame);DiscardHeldAudio();return false;
            }
            heldAudio=null;return true;
        }
    }
}

sealed partial record EditorTarget {
    internal bool ReliableIdentity=>!Fallback||ClawChat&&Id.Length>10||
        Id is [-23 or -25,..]&&Id.Length>8;
    internal bool SameBinding(EditorTarget other){
        if(!ReliableIdentity||other?.ReliableIdentity!=true)return false;
        if(SameAs(other))return true;
        // Flutter renews the click timestamp; Chromium resizes its composer
        // after sending. Neither may replace the actual editor's runtime ID.
        if(ClawChat&&other.ClawChat)return Id.AsSpan(0,4).SequenceEqual(other.Id.AsSpan(0,4))&&
            Id.AsSpan(5).SequenceEqual(other.Id.AsSpan(5));
        return Fallback&&other.Fallback&&Id[0] is -23 or -25&&
            Id.AsSpan(0,4).SequenceEqual(other.Id.AsSpan(0,4))&&Id.AsSpan(8).SequenceEqual(other.Id.AsSpan(8));
    }
    internal static bool InWindow(nint root,Point pt){
        nint hit=WindowFromPoint(pt);
        return hit!=0&&root!=0&&GetAncestor(hit,2)==root;
    }
    internal static bool SendLabel(string label,string automationId){
        string value=label?.Trim().ToLowerInvariant();
        if(value is "发送" or "发送消息" or "发送信息" or "发送提示" or "发送提示词" or "send" or "send message" or "send prompt" or
            "发送 (enter)" or "发送（enter）" or "发送消息 (enter)" or "send (enter)" or "send message (enter)")return true;
        return string.IsNullOrEmpty(value)&&automationId?.ToLowerInvariant() is "send-button" or "sendbutton" or "send-message-button";
    }
    // Read the accessible label only for the button actually under a left
    // click. Never query a textbox name or value, log labels, or click controls.
    internal static bool SendButton(nint root,Point pt){
        try{
            if(!InWindow(root,pt))return false;
            var el=Client.ElementFromPointBuildCache(new tagPOINT{x=pt.X,y=pt.Y},Cache);
            var walker=Client.RawViewWalker;
            for(int depth=0;depth<4&&el!=null;depth++){
                if(el.CachedIsPassword!=0||el.CachedIsEnabled==0)return false;
                if(el.CachedControlType==UIA_ButtonControlTypeId)
                    return Rect(el.CachedBoundingRectangle).Contains(pt)&&SendLabel(el.CurrentName,el.CachedAutomationId);
                if(el.CachedControlType is UIA_DocumentControlTypeId or UIA_EditControlTypeId or UIA_ComboBoxControlTypeId)break;
                el=walker.GetParentElementBuildCache(el,Cache);
            }
        }catch{}
        return false;
    }
}

partial class Live {
    internal sealed class FieldGesture(Point? point,int tolerance,long now){
        internal readonly Point? DownAt=point;
        internal readonly long Started=now;
        internal bool Released,Arrow;
        internal int Confirms;
        internal Live.ChatClick ArrowClick;
        internal Task<bool> Button;
        internal bool Near(Point pt)=>DownAt is {} p&&Math.Abs(p.X-pt.X)<=tolerance&&Math.Abs(p.Y-pt.Y)<=tolerance;
        internal bool Expired(long stamp)=>stamp-Started>=950;
    }
    static bool CanFollow(Session x)=>x is {started:true,stopped:false,Finishing:false,focusGap:0,target:not null}&&
        x.CanWrite(x)&&!Profiles.NoVoiceActions(x.inputApp??"")&&!x.target.KuGouSearch;
    static bool CheckSendTarget(Session x)=>!x.restrictedInput&&x.target.ReliableIdentity&&
        !x.target.Search&&x.cfg.Profile!=AppProfile.Search;
    static bool MaySend(Session x)=>x.cfg.ContinueOnSend&&CheckSendTarget(x);
    static bool AllowedDestination(EditorTarget from,EditorTarget to,bool follow,bool send,Point? point){
        if(to==null||to.Bounds.IsEmpty||!to.ReliableIdentity)return false;
        if((to.Selected||to.Composing)&&to.Fallback)return false;
        if(send)return from.SameBinding(to);
        if(point is {} hit&&!to.Bounds.Contains(hit))return false;
        if(from.SameBinding(to))return point==null||from.Bounds.Contains(point.Value);
        return follow&&!from.Fallback&&!to.Fallback;
    }
    void BeginGesture(Session x,Point? point){
        if(!CanFollow(x)||GetForegroundWindow()!=x.window||x.inputApp==null||
           x.choosing==null&&!Same(x)||x.target.Fallback&&!x.target.ReliableIdentity||
           point==null&&(!x.cfg.FollowFields||x.target.Fallback)){
            Cut(x,reason:RunEnd.Focus);return;
        }
        var move=new FieldGesture(point,Math.Max(4,(int)Math.Ceiling(7*EditorTarget.ChatDpi(x.window)/96d)),Environment.TickCount64);
        if(point is {} p){
            if(!EditorTarget.InWindow(x.window,p)){Cut(x,reason:RunEnd.Focus);return;}
            bool local=x.target.Bounds.Contains(p);
            if(x.target.ClawChat){
                move.Arrow=OnSendArrow(chatClick,p,x.window,unchecked((uint)Environment.TickCount));
                if(move.Arrow&&!MaySend(x)){StopForSend(x);return;}
                if(move.Arrow)move.ArrowClick=chatClick;
                if(!move.Arrow&&!local){Cut(x,reason:RunEnd.Focus);return;}
            }else if(!local&&!MaySend(x)&&(!x.cfg.FollowFields||x.target.Fallback)){
                Cut(x,reason:RunEnd.Focus);return;
            }
        }
        x.HoldAudio();x.choosing=move;
        x.Protect(120);x.pending=null;x.requireSameEditor=true;x.replacement=null;
        ForgetCorrection(x);x.deleted.Clear();DropUndo();ClearFragment();Recheck(x,60);
        if(point is {} down&&CheckSendTarget(x)&&!x.target.ClawChat)move.Button=CheckButton(x.window,down);
        if(point==null){move.Released=true;CompleteGesture(x,move);}
    }
    static async Task<bool> CheckButton(nint window,Point point){
        try{return await FocusAcquisition.GatedRead(()=>EditorTarget.SendButton(window,point),260);}
        catch{return false;}
    }
    void ReleaseGesture(Session x,FieldGesture move,Point up,bool injected){
        if(injected||!move.Near(up)||!EditorTarget.InWindow(x.window,up)||move.Expired(Environment.TickCount64)||
           move.Arrow&&!OnSendArrow(move.ArrowClick,up,x.window,unchecked((uint)Environment.TickCount))){
            Cut(x,reason:RunEnd.Focus);return;
        }
        move.Released=true;CompleteGesture(x,move);
    }
    async void CompleteGesture(Session x,FieldGesture move){
        bool Current()=>x==session&&!x.stopped&&x.choosing==move;
        bool Here()=>Current()&&x.CanWrite(x)&&!x.Finishing&&!sessionLocked&&!sleeping&&!exiting&&
            GetForegroundWindow()==x.window&&!move.Expired(Environment.TickCount64);
        try{
            bool send=move.Arrow||move.Button!=null&&await move.Button;
            if(!Here())return;
            if(send&&!MaySend(x)){StopForSend(x);return;}
            if(!send&&move.DownAt is {} p&&x.target.Outside(p)&&(!x.cfg.FollowFields||x.target.Fallback))return;
            // Let the receiving app finish its normal mouse-up / Tab handling.
            await Task.Delay(45);
            EditorTarget first=null;
            nint firstHandle=0;
            int version=move.Confirms;
            while(Here()){
                if(version!=move.Confirms){first=null;version=move.Confirms;await Task.Delay(40);continue;}
                nint focus=TargetFocus();
                if(focus==0&&x.target.Fallback&&x.window==x.focus)focus=TargetFocusOrWindow(x.window);
                if(focus==0||Down(1)||Down(9)){await Task.Delay(22);continue;}
                if(EditorTarget.IsConsoleWindow(focus))return;
                bool sameHandle=focus==x.focus;
                if((send||x.target.Fallback)&&!sameHandle){await Task.Delay(28);continue;}
                var next=await FocusAcquisition.GatedRead(()=>x.target.Fallback?ReadCompatible(x):
                    EditorTarget.Read(true,focus,2),300);
                if(!Here())return;
                if(version!=move.Confirms)continue;
                if(next==null){first=null;await Task.Delay(28);continue;}
                if(!AllowedDestination(x.target,next,x.cfg.FollowFields,send,move.DownAt)||
                    !next.MatchesClick(chatClick))return;
                if(first==null){first=next;firstHandle=focus;await Task.Delay(40);continue;}
                if(firstHandle!=focus||!first.SameAs(next))return;
                if(first.Offset!=next.Offset||first.Composing!=next.Composing||first.Selected!=next.Selected){
                    first=next;await Task.Delay(40);continue;
                }
                // Two stable probes can bind an editor while its selection or
                // IME still blocks insertion. All writes still go through Editing.
                if(!Here()||Down(1)||Down(2)||
                   focus!=(next.Fallback&&x.window==focus?TargetFocusOrWindow(x.window):TargetFocus()))return;
                bool changed=!x.target.SameBinding(next)||focus!=x.focus;
                if(changed||send||move.DownAt==null||move.Confirms>0){
                    var previous=x.historyText;
                    if(changed){
                        // The worker's write policy is fixed for its lifetime.
                        // Never carry a provisional-write grant into a search box.
                        byte before=LocalRecognition.ReviewMode(x,null);
                        ApplyFieldPolicy(x,next,focus);
                        if(x.cfg.BuiltInOffline()&&before!=LocalRecognition.ReviewMode(x,null,next))return;
                    }
                    if(!x.NextMessage())return;
                    if(previous!=null&&Local.Current.KeepHistory)history.Add(previous);
                }
                x.focus=focus;x.expectedOffset=next.Offset;x.focusGap=0;x.ResetImeHint();
                x.lastTyped=next.Composing||Composing(focus)?Environment.TickCount64:0;
                if(move.Confirms>0&&next.Composing)x.HintCommit(Environment.TickCount64);
                x.movedAt=x.lastChecked=Environment.TickCount64;
                x.nextCheck=x.lastChecked+110;
                ProbeSucceeded(x,next);
                if(!x.ResumeAudio())return;
                x.choosing=null;
                bool composing=x.WaitForIme(next)||Composing(focus);
                status?.Follow(x.window,next.Bounds,Caret(x,composing),composing);
                return;
            }
        }catch{}
        finally{if(Current())Cut(x,reason:RunEnd.Focus);}
    }
    void ApplyFieldPolicy(Session x,EditorTarget editor,nint handle){
        var app=x.inputApp;
        var options=Lexicon.ForApp(x.fieldDefaults,app,editor.Search);
        bool restricted=Profiles.NoVoiceActions(app)||EditorTarget.IsConsoleWindow(x.window)||EditorTarget.IsConsoleWindow(handle);
        x.restrictedInput=restricted;
        if(restricted)options=options with{StopOnEnter=true,ContinueOnSend=false,FollowFields=false};
        if(editor.Fallback||restricted||editor.Search||options.Profile==AppProfile.Search)
            options=options with{VoiceCommands=false,QuickPhrases=false};
        x.collectHistory=options.KeepHistory&&!restricted&&!editor.Fallback&&!editor.Search&&options.Profile!=AppProfile.Search&&practice?.Handle!=x.window;
        // Keep any in-session cloud failover and the user's current capsule pin.
        x.cfg=x.cfg with{Profile=options.Profile,ScopedWords=options.ScopedWords,InnerCommas=options.InnerCommas,
            Commas=options.Commas,Periods=options.Periods,Questions=options.Questions,Exclamations=options.Exclamations,
            Stable=options.Stable,Polish=options.Polish,VoiceCommands=options.VoiceCommands,QuickPhrases=options.QuickPhrases,
            StopOnEnter=options.StopOnEnter,StopOnBackspace=options.StopOnBackspace,
            ContinueOnSend=options.ContinueOnSend,FollowFields=options.FollowFields};
    }
}
