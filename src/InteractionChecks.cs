using System.Text.Json;
using System.Threading.Channels;
using System.Runtime.InteropServices;

partial class Live {
 internal static async Task<int> InteractionChecks(){
    List<string> tests=new();
    int fails=0;
    void Check(string title,bool ok){
        tests.Add($"{(ok?"PASS":"FAIL")}  {title}");
        if(!ok)fails++;
    }
    try{
        foreach(bool edited in new[]{false,true}){
            var leadText=new StreamText();
            using var turn=new Session(new(Mode:RecognitionMode.Offline)){started=true,collectHistory=true};
            string first=leadText.Update(new System.Text.Json.Nodes.JsonObject{
                ["sentence_id"]=0,["text"]="我",["sentence_end"]=false});
            turn.Receive(turn,first,1);turn.Wrote(first,0,first,Environment.TickCount64);
            if(edited)turn.Protect();
            var empty=new System.Text.Json.Nodes.JsonObject{
                ["sentence_id"]=0,["text"]="",["sentence_end"]=true,["withdrawn"]=true};
            var cleared=leadText.Update(empty);
            Check("explicit withdrawal reaches the owning message only",
                cleared==""&&LocalRecognition.Deliverable(cleared,empty,false)&&!LocalRecognition.Deliverable(cleared,empty,true)&&
                !LocalRecognition.Deliverable("",new System.Text.Json.Nodes.JsonObject{["sentence_end"]=true},false));
            turn.Receive(turn,cleared,1,true);
            var removal=turn.PlanOutput(turn,Environment.TickCount64+500);
            Check("withdrawal cannot erase manual text or enter history",turn.historyText==null&&
                  (edited?removal==null:removal is {erase:1,add:""}));
            if(removal is {} change)turn.Wrote(change.text,change.erase,change.add,Environment.TickCount64+500);
            var nextText=leadText.Update(new System.Text.Json.Nodes.JsonObject{
                ["sentence_id"]=1,["text"]="明天",["sentence_end"]=true});
            Check("no stale first character in the following sentence",nextText=="明天"&&turn.Receive(turn,nextText,2,true)&&
                  turn.PlanOutput(turn,Environment.TickCount64+1000) is {erase:0,add:"明天"});
        }
        // Check the routed dictionary that the engine builds after acquiring focus.
        foreach(string app in new[]{"Antigravity","Codex","Code","Cursor","Blender","WeChat","WINWORD","notepad","msedge"}){
            var settings=Lexicon.ForApp(new Options(),app,app=="msedge");
            try{
                var lex=new Lexicon(settings,validateBuiltIns:true);
                bool dev=app is "Antigravity" or "Codex" or "Code" or "Cursor";
                Check($"dictionary {app} {settings.Profile}",!dev||
                    settings.Profile==AppProfile.Development&&
                    lex.Apply("typescript javascript powershell nuget webview")=="TypeScript JavaScript PowerShell NuGet WebView");
            }catch(FormatException ex){Check($"dictionary {app} {settings.Profile} {ex.Message}",false);}
        }
        foreach(var profile in Enum.GetValues<AppProfile>()){
            var cfg=new Options(Words:"typescript=个人写法",SendWords:true){Profile=profile};
            var lex=new Lexicon(cfg,validateBuiltIns:true);
            Check($"profile override {profile}",lex.PersonalCount==1&&lex.Apply("TypeScript")=="个人写法");
        }
        try{_=new Lexicon(new Options(Words:"test=甲\nTEST=乙"));Check("personal duplicate rejected",false);}
        catch(FormatException error){Check("personal duplicate identified",error.Message.Contains("个人词典第 2 行"));}
        PlaybackChecks.Run(Check);
        await EnglishChecks.Run(Check);
        var old=JsonSerializer.Deserialize<Options>("""{"Fast":true,"WarmIdle":true}""");
        var micConfig=old with{CaptureId="fixture-id",SpeechCapture=false};
        var restoredMic=JsonSerializer.Deserialize<Options>(JsonSerializer.Serialize(micConfig)).Normalize();
        Check("mic choice persists, old profiles follow default",old.Normalize().CaptureId==""&&restoredMic.CaptureId=="fixture-id"&&!restoredMic.SpeechCapture);
        Check("missing microphone never falls back",!SpeechCapture.CanFallBack(new MissingMicrophone()));
        var adviceSample=new Sample(1,100,50,90,0,0,0,2100,0,null,false);
        Check("diagnosis separates low signal from no response",adviceSample.Advice.Contains("麦克风")&&(adviceSample with{Speech=300}).Advice.Contains("识别服务"));
        Check("diagnosis separates blocked writing from success",(adviceSample with{Heard=400}).Advice.Contains("未写入")&&(adviceSample with{Heard=400,Written=403}).Advice.Contains("已写入"));
        Check("speech capture upgrade and opt out",old.SpeechCapture&&
            !JsonSerializer.Deserialize<Options>("""{"SpeechCapture":false}""").Normalize().SpeechCapture);
        Check("speech device fallback only",SpeechCapture.CanFallBack(new COMException())&&
            SpeechCapture.CanFallBack(new TimeoutException())&&!SpeechCapture.CanFallBack(new MicFailure("stop",false))&&
            !SpeechCapture.CanFallBack(new OperationCanceledException()));
        Check("speech PCM layout",Marshal.SizeOf<SpeechCapture.Format>()==18&&SpeechCapture.Pcm.bps==32000&&Audio.FrameBytes==640);
        var pcmInput=Enumerable.Range(0,Audio.FrameBytes*3).Select(i=>(byte)(i%239+1)).ToArray();
        nint packet=Marshal.AllocHGlobal(pcmInput.Length);
        try{
            Marshal.Copy(pcmInput,0,packet,pcmInput.Length);
            var join=new SpeechCapture.Frames();
            List<byte[]> emitted=new();
            join.Push(packet,278,false,false,emitted.Add,default);
            join.Push(packet+278,1002,false,false,emitted.Add,default);
            Check("speech nonuniform device packets",emitted.Count==2&&emitted.SelectMany(a=>a).SequenceEqual(pcmInput.Take(1280)));
            join.Push(packet,320,false,false,emitted.Add,default);
            join.Push(0,640,true,true,emitted.Add,default);
            Check("speech gaps drop partial samples and silence ignores pointer",emitted.Count==3&&emitted[2].All(b=>b==0));
            var tailFrame=new SpeechCapture.Frames();
            var last=new List<byte[]>();
            tailFrame.Push(packet,302,false,false,last.Add,default);
            tailFrame.Finish(last.Add);tailFrame.Finish(last.Add);
            Check("one padded tail using only already captured samples",last.Count==1&&last[0].Length==640&&
                last[0].Take(302).SequenceEqual(pcmInput.Take(302))&&last[0].Skip(302).All(b=>b==0));
            Check("waveIn last partial buffer uses recorded bytes only",
                Audio.LegacyTail(packet,302).SequenceEqual(last[0])&&Audio.LegacyTail(packet,640).SequenceEqual(pcmInput.Take(640))&&
                Audio.LegacyTail(packet,0)==null&&Audio.LegacyTail(packet,1)==null&&Audio.LegacyTail(packet,642)==null);
            using var cut=new CancellationTokenSource();
            join.Push(packet,1920,false,false,b=>{emitted.Add(b);cut.Cancel();},cut.Token);
            Check("speech stops inside a packet",emitted.Count==4&&emitted[3].SequenceEqual(pcmInput.Take(640)));
        }finally{Marshal.FreeHGlobal(packet);}
        Check("upgrade defaults",old.Rescue&&old.Spacing&&old.Learn&&old.UniversalInput&&!old.Periods&&!old.SendWords&&old.Fast&&old.WarmIdle);
        var opt=JsonSerializer.Deserialize<Options>("""{"Rescue":false,"Learn":false,"Spacing":false,"UniversalInput":false}""");
        Check("off switches preserved",!opt.Rescue&&!opt.Learn&&!opt.Spacing&&!opt.UniversalInput);
        var fb=new EditorTarget([-23,100,200],new(0,0,800,600),Fallback:true);
        EditorTarget Search(int owner=7,bool focused=true,bool enabled=true,bool password=false,bool writable=true,int left=100)=>
            EditorTarget.SearchIdentity(10,owner,7,new(left,40,450,48),focused,enabled,password,writable);
        var kg=Search();
        Check("KuGou search is append-only and stable",kg is {Search:true,KuGouSearch:true}&&kg.SameAs(Search())&&!kg.SameAs(Search(left:120)));
        Check("KuGou rejects protected or stale focus",Search(password:true)==null&&Search(enabled:false)==null&&
            Search(focused:false)==null&&Search(writable:false)==null&&Search(owner:9)==null);
        var click=new ChatClick(39,new(1123,1383),100);
        EditorTarget Chat(int x=621,int y=1173,bool starting=true,ChatClick at=null,uint now=150)=>
            EditorTarget.ChatIdentity(12,7,new(334,228,1578,1200),144,new(x,y),at??click,starting,now);
        var msgBox=Chat();
        Check("shared HWND requires exactly one focused child from its own process",
            EditorTarget.UniqueFocusedChild(1,7,7,true)&&!EditorTarget.UniqueFocusedChild(2,7,7,true)&&
            !EditorTarget.UniqueFocusedChild(0,7,7,true)&&!EditorTarget.UniqueFocusedChild(1,7,8,true)&&
            !EditorTarget.UniqueFocusedChild(1,0,0,true)&&!EditorTarget.UniqueFocusedChild(1,7,7,false));
        foreach(uint dpi in new uint[]{96,120,144}){
            int Scale(int n)=>(int)Math.Round(n*dpi/96d);
            var view=new Rectangle(-1700,28,Scale(1052),Scale(800));
            var tap=new ChatClick(39,new(view.X+Scale(530),view.Bottom-Scale(30)),100,true);
            var region=EditorTarget.ChatIdentity(12,7,view,dpi,Point.Empty,tap,true,150);
            var field=new EditorTarget([42,7,5],new(view.X+Scale(410),view.Bottom-Scale(54),Scale(450),Scale(46)));
            EditorTarget Bind(EditorTarget el)=>EditorTarget.BindChatEditor(region,view,tap,el);
            var bound=Bind(field);
            var noBeam=tap with{TextCursor=false};
            Check($"ClawChat {dpi} dpi accepts missing system caret only with a fresh click and verified control",
                bound!=null&&bound.SameAs(EditorTarget.ChatIdentity(12,7,view,dpi,Point.Empty,noBeam,true,150,field))&&
                EditorTarget.ChatIdentity(12,7,view,dpi,Point.Empty,noBeam,true,150)==null&&
                EditorTarget.ChatIdentity(12,7,view,dpi,Point.Empty,noBeam,true,30101,field)==null&&
                EditorTarget.ChatIdentity(12,7,view,dpi,new(40,40),noBeam,true,150,field)==null);
            var multiline=field with{Bounds=Rectangle.FromLTRB(field.Bounds.Left,field.Bounds.Top-Scale(70),
                field.Bounds.Right,field.Bounds.Bottom)};
            Check($"ClawChat {dpi} dpi binds the same focused editor across multiline expansion",
                bound is {ClawChat:true,Fallback:true}&&bound.SameAs(Bind(multiline))&&
                !bound.SameAs(Bind(field with{Id=[42,7,6]}))&&bound.MatchesClick(tap));
            Check($"ClawChat {dpi} dpi rejects panel, search, stale click, selection and active composition",
                Bind(null)==null&&Bind(field with{Bounds=view})==null&&Bind(field with{Search=true})==null&&
                Bind(field with{Selected=true})==null&&Bind(field with{Composing=true})==null&&
                Bind(field with{Id=[]})==null&&Bind(field with{Bounds=new(view.X,view.Y,90,25)})==null&&
                EditorTarget.BindChatEditor(region,view,tap with{Time=200},field)==null);
        }
        Check("rescue only when zero events accepted for a pure append",
            CanRescueWrite(0,0,"第二段")&&!CanRescueWrite(1,0,"第二段")&&!CanRescueWrite(0,1,"第二段")&&!CanRescueWrite(0,0,""));
        Check("rescue rechecks ClawChat click and KuGou field identity",
            SafeDestination(msgBox,Chat())&&!SafeDestination(msgBox,Chat(at:click with{Time=125}))&&
            SafeDestination(kg,Search())&&!SafeDestination(kg,Search(left:120)));
        int startReads=0;
        var resumed=await FocusAcquisition.Reconfirm(11,21,msgBox,0,()=>true,()=>11,
            ()=>++startReads<=2?0:21,()=>Chat());
        Check("reconfirm briefly missing handle before starting",msgBox.SameAs(resumed)&&startReads==4);
        int startWindow=11;
        Check("reconfirm rejects window change during read",await FocusAcquisition.Reconfirm(11,21,msgBox,0,
            ()=>true,()=>startWindow,()=>21,()=>{startWindow=12;return Chat();})==null);
        Check("reconfirm rejects changed editor with same handle",await FocusAcquisition.Reconfirm(11,21,msgBox,0,
            ()=>true,()=>11,()=>21,()=>kg)==null);
        Check("reconfirm rejects newly masked field with same handle",await FocusAcquisition.Reconfirm(11,21,msgBox,0,
            ()=>true,()=>11,()=>21,()=>null)==null);
        bool stillStarting=true;
        Check("reconfirm rejects cancelled session",await FocusAcquisition.Reconfirm(11,21,msgBox,0,
            ()=>stillStarting,()=>11,()=>21,()=>{stillStarting=false;return Chat();})==null);
        int staleProbes=0;
        Check("reconfirm stops before probing another window",await FocusAcquisition.Reconfirm(11,21,msgBox,0,
            ()=>true,()=>12,()=>21,()=>{staleProbes++;return Chat();})==null&&staleProbes==0);
        // Exercise the actual message pump without registering a second
        // system-wide shortcut or sending keys to the user's desktop.
        using(var pump=new ShortcutPump(null)){
            int caller=Environment.CurrentManagedThreadId;
            var ran=new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            bool posted=await pump.Post(()=>ran.TrySetResult(Environment.CurrentManagedThreadId));
            Check("dedicated shortcut loop responds independently of caller",posted&&await ran.Task.WaitAsync(TimeSpan.FromSeconds(2))!=caller);
        }
        var edges=new ShortcutEdges();
        Check("shortcut bounce across timestamp wrap and exact cutoff",edges.Accept(11,72,uint.MaxValue-20)&&
            !edges.Accept(11,72,10)&&edges.Accept(11,72,44));
        Check("shortcut bounce does not hide independent shortcuts or windows",edges.Accept(11,328,45)&&edges.Accept(12,328,46));
        Check("1000 shortcut presses with bounce yield exactly 1000 toggles",
            Enumerable.Range(1,1000).All(i=>edges.Accept(11,72,(uint)i*100)&&!edges.Accept(11,72,(uint)(i*100+i%65))));
        var chord=new WinChord();
        int toggles=0,releases=0;
        bool Key(int code,bool up=false,bool left=false,bool right=false,bool other=false){
            var consumed=chord.Consume(code,up,left,right,other,out bool toggle,out bool release);
            if(toggle)toggles++;
            if(release)releases++;
            return consumed;
        }
        Check("shortcut ignores plain H, conflicting modifiers and both Win keys",
            !Key(72)&&!Key(72,left:true,other:true)&&!Key(72,left:true,right:true)&&toggles==0);
        bool repeats=true;
        for(int i=0;i<1000;i++){
            bool left=i%2==0;
            int mod=left?91:92;
            Key(mod);
            repeats&=Key(72,false,left,!left)&&Key(72,false,left,!left);
            if(i%3!=0)Key(72,true);
            Key(mod,true);
        }
        Check("1000 Win+H cycles swallow repeats, recover missing H-up and release the correct Win key",
            repeats&&toggles==1000&&releases==1000);
        chord.Reset();Key(91);Key(72,left:true);Key(72,true);Key(72,left:true);Key(72,true);Key(91,true);
        Check("rapid stop with Win still held",toggles==1002&&releases==1001);
        Check("unknown password state and generic panes cannot authorize input",
            !EditorTarget.IdentifiedField(UiaIds.UIA_EditControlTypeId,"",null,false)&&
            !EditorTarget.IdentifiedField(UiaIds.UIA_CustomControlTypeId,"textbox",new object(),false)&&
            !EditorTarget.IdentifiedField(UiaIds.UIA_PaneControlTypeId,"",false,false)&&
            !EditorTarget.IdentifiedField(UiaIds.UIA_PaneControlTypeId,"textbox",true,true)&&
            !EditorTarget.IdentifiedField(UiaIds.UIA_CustomControlTypeId,"",false,false)&&
            EditorTarget.IdentifiedField(UiaIds.UIA_EditControlTypeId,"",false,false)&&
            EditorTarget.IdentifiedField(UiaIds.UIA_CustomControlTypeId,"textbox",false,false)&&
            EditorTarget.IdentifiedField(UiaIds.UIA_PaneControlTypeId,"",false,true));
        Check("focused text child still needs text or explicit legacy evidence",
            EditorTarget.CanProbeTextChild(true,true,false,false)&&EditorTarget.CanProbeTextChild(true,false,false,true)&&
            !EditorTarget.CanProbeTextChild(false,true,true,true)&&!EditorTarget.CanProbeTextChild(true,false,false,false));
        foreach(var candidate in new[]{msgBox,kg,fb}){
            using var probe=new Session(new()){target=candidate,started=true,ready=1,window=12,focus=39};
            Check("temporary provider gap blocks writing and bounds retries "+candidate.Id[0],
                RetryMissingEditor(probe,null,click,1000)&&probe.verify&&probe.checkVersion==1&&
                RetryMissingEditor(probe,null,click,1060)&&probe.verify&&probe.checkVersion==2&&
                RetryMissingEditor(probe,null,click,1440)&&probe.requireSameEditor&&
                RecordingFocus(probe,12,39,1599)==FocusDecision.Ready&&probe.verify&&
                RecordingFocus(probe,12,39,1600)==FocusDecision.Stop&&!RetryMissingEditor(probe,null,click,1600));
            ProbeSucceeded(probe,candidate);
            Check("different editor never enters retry "+candidate.Id[0],
                !RetryMissingEditor(probe,new EditorTarget([77],new(0,0,100,100)),click,1700));
        }
        using(var probe=new Session(new()){target=msgBox,started=true}){
            Check("new ClawChat click never revives the old session",
                !RetryMissingEditor(probe,null,null,100)&&!RetryMissingEditor(probe,null,click with{Time=710},100));
        }
        Check("ClawChat explicit host and append-only at 150% DPI",ClawHost("clawchat")&&!ClawHost("Flutter")&&
            msgBox is {ClawChat:true,Fallback:true,Search:false}&&msgBox.Tail(39,5)==null);
        Check("ClawChat at 100% DPI on left monitor",EditorTarget.ChatIdentity(12,7,new(-1100,0,1052,800),96,
            new(414,782),new(39,new(-580,770),100),true,150)!=null);
        Check("ClawChat rejects search, sidebar and button clicks",Chat(186,119)==null&&Chat(150)==null&&
            Chat(at:click with{Point=new(622,333)})==null&&Chat(at:click with{Point=new(1840,1383)})==null);
        Check("ClawChat invalidates stale clicks and changed focus",click.Recent(30100)&&!click.Recent(30101)&&
            msgBox.MatchesClick(click)&&!msgBox.MatchesClick(null)&&!msgBox.MatchesClick(click with{Time=101})&&
            !msgBox.SameAs(Chat(at:click with{View=40}))&&Chat(186,119,false)==null);
        Check("ClawChat caret may move during dictation",msgBox.SameAs(Chat(822,1060,false))&&Chat(822,1060)==null);
        var press=new ChatPress();
        press.Begin(39,new(1115,1389),false);
        var jitter=press.End(39,click.Point,false,100,144);
        Check("ClawChat click before text pointer appears, small motion at 150%",jitter==click&&Chat(at:jitter)!=null);
        press.Begin(39,click.Point,true);
        var firstClick=press.End(39,click.Point,false,100,144);
        Check("ClawChat initial empty IME caret requires text pointer",firstClick!=null&&Chat(0,0,at:firstClick)!=null&&
            Chat(0,0)==null&&Chat(186,119,at:firstClick)==null&&Chat(0,0,at:firstClick with{Point=new(622,333)})==null);
        press.Begin(39,new(1080,1383),true);
        Check("ClawChat drag and unpaired release rejected",press.End(39,click.Point,true,100,144)==null&&
            press.End(39,click.Point,true,100,144)==null);
        press.Begin(39,click.Point,true);press.Clear();
        Check("ClawChat switch during click rejected",press.End(39,click.Point,true,100,144)==null);
        var writtenClick=msgBox.AfterChatWrite(click,3100);
        var afterEnter=AfterChatKey(writtenClick,13,false,false,false,false,12,3400);
        var nextMessage=Chat(0,0,at:afterEnter,now:3550);
        Check("ClawChat Enter stop keeps a verified location for Win+H without a click",
            IsStopKey(13,false,true)&&afterEnter is {Submitted:true}&&nextMessage is {ClawChat:true}&&
            !msgBox.MatchesClick(afterEnter)&&nextMessage.MatchesClick(afterEnter));
        using(var active=new Session(new(StopOnEnter:false)){started=true,target=msgBox,window=12,focus=39}){
            active.BeginInput(source:(_,_)=>{}); // No device, only the controller's actual bounded channel.
            active.Receive(active,"已发",1,true);
            active.Wrote("已发",0,"已发",Environment.TickCount64);
            active.Receive(active,"已发旧尾字",2);
            var priorMessage=active.outputMessage;
            var version=active.checkVersion;
            Check("Enter accepts real keys only, preserves the original ClawChat binding and waits for a fresh field probe",
                EnterFor(active,false,false)==EnterAction.NextMessage&&EnterFor(active,true,false)==EnterAction.Stop&&
                EnterFor(active,false,true)==EnterAction.Stop&&
                ConfirmMessage(active)&&active.CanWrite(active)&&active.checkVersion!=version&&active.requireSameEditor&&active.verify&&
                MatchingProbe(active,msgBox,writtenClick)&&!MatchingProbe(active,nextMessage,afterEnter)&&
                !active.IsCurrentMessage(priorMessage)&&active.pending==null&&active.shown==""&&active.edit.Editable==0);
            Check("key auto-repeat leaves the microphone and message number intact",
                ConfirmMessage(active)&&active.inputMessage==1&&!active.mic.IsCancellationRequested);
            active.enterHeld=false;
            ProbeSucceeded(active,msgBox);
            active.outputMessage++;
            Check("Enter allows a repeated phrase without editing the previous message",
                active.IsCurrentMessage(active.outputMessage)&&active.Receive(active,"已发",1,true)&&
                active.PlanOutput(active,Environment.TickCount64+300) is {erase:0,add:"已发"});
            active.cfg=active.cfg with{StopOnEnter=true};
            Check("Enter stop preference wins",EnterFor(active,false,false)==EnterAction.Stop);
            active.cfg=active.cfg with{StopOnEnter=false,FinishKey=true};
            active.focusGap=1;
            Check("Enter never continues across a focus gap",EnterFor(active,false,false)==EnterAction.Stop);
            active.focusGap=0;
            Check("Enter still cancels finishing",active.Finish()&&EnterFor(active,false,false,shift:true)==EnterAction.Stop&&!ConfirmMessage(active));
            active.Stop(false);await active.EndInput();
        }
        Check("ClawChat Enter cannot create evidence, use another window or override search",
            AfterChatKey(firstClick,13,false,false,false,false,12,3400)==null&&
            AfterChatKey(writtenClick,13,false,false,false,false,13,3400)==null&&
            AfterChatKey(writtenClick,13,false,false,false,true,12,3400)==null&&
            AfterChatKey(writtenClick,13,false,false,false,false,12,63101)==null&&
            Chat(186,119,at:afterEnter,now:3600)==null&&Chat(0,0,at:afterEnter,now:63101)==null&&
            EditorTarget.ChatIdentity(12,8,new(334,228,1578,1200),144,new(621,1173),afterEnter,true,3600)==null);
        var secondWrite=nextMessage.AfterChatWrite(afterEnter,4400);
        var third=AfterChatKey(secondWrite,13,true,false,false,false,12,4550);
        Check("ClawChat repeated send cycles rebind and do not refresh on key repeat",
            third!=null&&Chat(0,0,at:third,now:4700)!=null&&
            AfterChatKey(third,13,false,false,false,false,12,4800)==third&&
            AfterChatKey(third,9,false,false,false,false,12,5000)==null);
        Check("Send arrow is small, recent and tied to the original app",
            OnSendArrow(writtenClick,new(1855,1383),12,3600)&&!OnSendArrow(writtenClick,new(1807,1383),12,3600)&&
            !OnSendArrow(writtenClick,new(1855,1383),12,64000)&&!OnSendArrow(writtenClick,new(1855,1383),88,3600));
        Check("send requires a specific label or exact automation ID",
            EditorTarget.SendLabel("发送","")&&EditorTarget.SendLabel("Send message","")&&EditorTarget.SendLabel("","send-button")&&
            !EditorTarget.SendLabel("Send feedback","")&&!EditorTarget.SendLabel("Stop","send-button")&&!EditorTarget.SendLabel("发送文件",""));
        var originalBox=new EditorTarget([8,5,1],new(10,40,210,34),Offset:3);
        using(var edit=new Session(new()){started=true,target=originalBox}){
            Check("plain and Ctrl+Enter stop by default, Shift+Enter edits the same message",
                EnterFor(edit,false,false)==EnterAction.Stop&&EnterFor(edit,false,false,ctrl:true)==EnterAction.Stop&&
                EnterFor(edit,false,false,shift:true)==EnterAction.Edit&&EnterFor(edit,false,false,ctrl:true,shift:true)==EnterAction.Stop);
            Check("a confirmed send button stops by default even when following fields",
                CheckSendTarget(edit)&&!MaySend(edit)&&edit.cfg.FollowFields);
            edit.cfg=edit.cfg with{ContinueOnSend=true};
            Check("send clicks can opt in independently of Enter",MaySend(edit)&&EnterFor(edit,false,false)==EnterAction.Stop);
            edit.Wrote("原文",0,"原文",Environment.TickCount64);
            edit.lastTyped=Environment.TickCount64;edit.target=originalBox with{Composing=true};
            Check("IME confirmation remains an edit",EnterFor(edit,false,false)==EnterAction.Edit);
            ConfirmEdit(edit);
            Check("IME commit protects typed text and another Enter sends despite stale UIA composition",
                edit.CanWrite(edit)&&edit.verify&&edit.requireSameEditor&&edit.edit.Editable==0&&edit.shown=="原文"&&
                edit.inputMessage==0&&EnterFor(edit,false,false)==EnterAction.Stop);
            edit.target=originalBox;
            Check("active IMM composition can confirm without UIA",EnterFor(edit,false,false,composing:true)==EnterAction.Edit);
            edit.restrictedInput=true;
            Check("sensitive hosts cannot bypass stop through Shift, composition or send",
                !MaySend(edit)&&EnterFor(edit,false,false,shift:true)==EnterAction.Stop&&
                EnterFor(edit,false,false,composing:true)==EnterAction.Stop);
        }
        var secondBoxTarget=new EditorTarget([8,5,2],new(10,90,210,34),Offset:0);
        var clickTarget=new Point(36,99);
        Check("new field requires deliberate point or Tab, same field after Send",
            AllowedDestination(originalBox,secondBoxTarget,true,false,clickTarget)&&
            AllowedDestination(originalBox,secondBoxTarget,true,false,null)&&
            !AllowedDestination(originalBox,secondBoxTarget,false,false,clickTarget)&&
            !AllowedDestination(originalBox,secondBoxTarget,true,false,new Point(0,0))&&
            !AllowedDestination(originalBox,secondBoxTarget,true,true,clickTarget)&&
            AllowedDestination(originalBox,originalBox with{Offset=0},false,true,clickTarget));
        Check("selections and IME can bind a verified field without authorizing input in an unverified one",
            !AllowedDestination(originalBox,null,true,false,null)&&
            AllowedDestination(originalBox,secondBoxTarget with{Selected=true},true,false,null)&&
            AllowedDestination(originalBox,secondBoxTarget with{Composing=true},true,false,null)&&
            !AllowedDestination(originalBox,secondBoxTarget with{Fallback=true},true,false,clickTarget)&&
            !AllowedDestination(msgBox,nextMessage,true,true,clickTarget));
        var sameChat=msgBox with{Id=[..msgBox.Id,7,14]};
        Check("Flutter refresh must retain the real editor ID even after a new click timestamp",
            sameChat.SameBinding(nextMessage with{Id=[..nextMessage.Id,7,14]})&&
            !sameChat.SameBinding(nextMessage with{Id=[..nextMessage.Id,7,15]}));
        var gesture=new FieldGesture(clickTarget,7,1000);
        Check("drags and slow releases rejected",gesture.Near(new(42,101))&&!gesture.Near(new(44,99))&&
            !gesture.Expired(1550)&&gesture.Expired(1950));
        var habits=new Options(StopOnBackspace:true,StopOnEnter:true,FollowFields:false,ContinueOnSend:false,
           AppRules:[new("Codex",Input:"continuous"),new("Notepad",Input:"single"),new("cmd",Input:"continuous")]);
        Check("per-app input preferences remain independent of service and permission",
            Profiles.InputHabits(habits,"CodeX") is {StopOnBackspace:false,StopOnEnter:false,FollowFields:true,ContinueOnSend:true}&&
            Profiles.InputHabits(habits with{StopOnBackspace=false},"notepad") is {StopOnBackspace:false,StopOnEnter:true,FollowFields:false,ContinueOnSend:false}&&
            Profiles.InputHabits(habits,"cmd") is {StopOnEnter:true,FollowFields:false,ContinueOnSend:false}&&
            Profiles.InputHabits(habits,"other")==habits&&
            Profiles.DropInvalidRules(new(AppRules:[new("Secret",Mode:"block",Input:"bad")])).AppRules[0] is {Mode:"block",Input:"inherit"});
        using(var paused=new Session(new()){started=true,target=originalBox}){
            var audio=Channel.CreateUnbounded<byte[]>();
            var withheld=Enumerable.Repeat((byte)5,640).ToArray();
            paused.HoldAudio();
            Check("no audio forwarded during a pending destination check",
                paused.QueueAudio(audio.Writer,withheld)&&!audio.Reader.TryPeek(out _));
            paused.HoldAudio();
            Check("superseded click erases unverified audio",withheld.All(b=>b==0));
            var untrusted=Enumerable.Repeat((byte)7,640).ToArray();
            paused.QueueAudio(audio.Writer,untrusted);
            paused.CloseOutput();
            Check("cancelled switch clears audio and cannot write later",untrusted.All(b=>b==0)&&!paused.ResumeAudio()&&
                !audio.Reader.TryPeek(out _)&&!paused.CanWrite(paused));
        }
        var marker=writtenClick;
        int sentCount=0;
        for(uint i=0;i<1000;i++){
            uint time=4000+i*1200;
            var submitted=AfterChatKey(marker,13,false,false,false,false,12,time);
            if(submitted==null||Chat(0,0,at:submitted,now:time+100) is not {} box)break;
            using var voice=new Session(new()){started=true,target=box,ready=1};
            long stamp=Environment.TickCount64;
            if(!voice.Receive(voice,"下一段",1,true)||
                voice.PlanOutput(voice,stamp) is not {erase:0,add:"下一段"} append)break;
            voice.Wrote(append.text,append.erase,append.add,stamp);
            marker=box.AfterChatWrite(submitted,time+900);
            voice.CloseOutput(false,true);
            if(voice.Receive(voice,"迟到的上一段",2,true))break;
            sentCount++;
        }
        Check("ClawChat 1000 Enter and restart cycles reject late results",sentCount==1000);
        press.Begin(39,new(1855,1383),false,writtenClick);
        var sentByMouse=press.End(39,new(1854,1384),false,3600,144);
        press.Begin(39,new(1807,1383),false,writtenClick);
        var menuClick=press.End(39,new(1807,1383),false,3700,144);
        Check("ClawChat send arrow preserves verified editor, adjacent menu does not",
            sentByMouse is {Submitted:true}&&Chat(0,0,at:sentByMouse,now:3900)!=null&&
            Chat(0,0,at:menuClick,now:3900)==null);
        using(var recording=new Session(new()){window=12,focus=39,started=true,target=msgBox}){
            Check("queued background activation does not discard the active Flutter click",
                !ForgetChatWindow(12,88,12,null)&&!ForgetChatWindow(12,88,88,recording)&&
                ForgetChatWindow(12,88,88,null));
            int oldVersion=recording.checkVersion;
            Check("popup suspends writing, retains pending speech and invalidates in-flight check",
                RecordingFocus(recording,88,0,1000)==FocusDecision.Wait&&recording.verify&&
                recording.checkVersion!=oldVersion&&recording.Receive(recording,"继续听写",1,true)&&
                RecordingFocus(recording,0,0,1200)==FocusDecision.Wait&&recording.verify&&
                RecordingFocus(recording,12,39,1440)==FocusDecision.Recheck&&recording.verify&&
                recording.requireSameEditor&&!MatchingProbe(recording,kg,click)&&
                !MatchingProbe(recording,msgBox,afterEnter)&&MatchingProbe(recording,Chat(),click));
            ProbeSucceeded(recording,Chat());
            Check("popup recovery resumes on original field with undelivered text",
                RecordingFocus(recording,12,39,1450)==FocusDecision.Ready&&!recording.verify&&
                !recording.requireSameEditor&&recording.PlanOutput(recording,Environment.TickCount64) is {erase:0,add:"继续听写"});
            Check("deliberate switches, changed child and sustained focus loss still stop",
                SwitchesWindow(9,true,false)&&SwitchesWindow(68,false,true)&&
                RecordingFocus(recording,12,40,1500)==FocusDecision.Stop&&
                RecordingFocus(recording,88,0,1600)==FocusDecision.Wait&&
                RecordingFocus(recording,88,0,2200)==FocusDecision.Stop);
        }
        press.Begin(39,new(1102,1387),false,writtenClick);
        var again=press.End(39,new(1102,1387),false,9000,144);
        var secondBox=Chat(0,0,at:again,now:9500);
        Check("ClawChat second dictation after a new click with hidden IME marker",
            secondBox is {ClawChat:true,Fallback:true}&&!msgBox.SameAs(secondBox)&&
            secondBox.SameAs(Chat(621,1173,false,again,9900))&&secondBox.SameAs(Chat(762,1173,false,again,10100)));
        Check("ClawChat second dictation without clicking, marker absent after five seconds",
            Chat(0,0,at:writtenClick,now:12000)!=null&&Chat(0,0,at:firstClick,now:12000)!=null&&
            Chat(0,0,at:writtenClick,now:63101)==null&&Chat(0,0,at:firstClick,now:30101)==null);
        Check("ClawChat stale earlier focus never overrides search, buttons or another view",
            Chat(186,119,at:again,now:9500)==null&&Chat(0,0,at:again with{Point=new(1840,1387)},now:9500)==null&&
            !again.Continuing(12,8,new(334,228,1578,1200),144,9500)&&
            !again.Continuing(12,7,new(335,228,1578,1200),144,9500)&&
            !again.Continuing(12,7,new(334,228,1578,1200),96,9500));
        press.Begin(40,click.Point,false,writtenClick);
        Check("ClawChat click on a new window discards prior write",
            press.End(40,click.Point,false,9000,144)?.LastWrite==null&&msgBox.AfterChatWrite(again,10000)==again);
        Check("ClawChat growing multiline draft after first write",
            Chat(762,1060,at:again,now:9600)!=null&&Chat(762,640,at:again,now:9600)==null);
        string draft="";
        foreach(var (box,part) in new[]{(msgBox,"第一段"),(secondBox,"第二段")}){
            using var round=new Session(new()){started=true,target=box,ready=1};
            round.Receive(round,part,1,true);
            var clock=Environment.TickCount64;
            if(round.PlanOutput(round,clock) is {erase:0} append){
                draft+=append.add;
                round.Wrote(append.text,append.erase,append.add,clock);
            }
            round.CloseOutput(false);
        }
        Check("ClawChat separate start-stop sessions append both parts without deleting the draft",
            draft=="第一段第二段");
        Check("ClawChat ordinary typing keeps focus, traversal and shortcuts clear it",
            !LeavesChat(65,false,false)&&!LeavesChat(229,false,false)&&LeavesChat(9,false,false)&&
            LeavesChat(27,false,false)&&LeavesChat(65,true,false)&&LeavesChat(37,false,true));
        using(var acquiring=new Session(new())){
            Check("Win+H during queued start or focus check gives cancellation feedback",
                ShortcutFor(true,null)==ShortcutAction.CancelPending&&ShortcutFor(false,acquiring)==ShortcutAction.CancelPending);
            acquiring.started=true;
            Check("Win+H stops a started session and can start again after cleanup",
                ShortcutFor(false,acquiring)==ShortcutAction.Stop&&ShortcutFor(false,null)==ShortcutAction.Start);
        }
        Check("Codex desktop host aliases",FieldBudget("ChatGPT")==FieldBudget("Codex")&&FieldBudget("ChatGPT")>FieldBudget("notepad"));
        var startup=System.Diagnostics.Stopwatch.StartNew();
        var switched=await FocusAcquisition.Find(()=>true,()=>21,(_,_)=>startup.ElapsedMilliseconds<1550?null:fb,
            CancellationToken.None,FieldBudget("ChatGPT"));
        Check("Codex delayed editor after switch",switched.Editor==fb&&switched.Attempts>1);
        nint currentHandle=10;int denials=0;
        var moved=await FocusAcquisition.Find(()=>true,()=>currentHandle,(handle,n,reject)=>{
            if(n==1){currentHandle=11;reject();return null;}
            return fb;
        },CancellationToken.None,1000,()=>denials++);
        Check("a stale protected control must not cancel the replacement field",
            moved is {Handle:11,Aborted:false}&&moved.Editor==fb&&denials==0);
        var unsafeTarget=await FocusAcquisition.Find(()=>true,()=>11,(_,_,reject)=>{
            reject();return fb;
        },CancellationToken.None,1000,()=>denials++);
        Check("a current protection verdict always wins over an editor result",
            unsafeTarget.Aborted&&unsafeTarget.Editor==null&&denials==1);
        Check("fallback never reads UIA tail",fb.Fallback&&fb.Tail(200,4)==null&&SafeDestination(fb,fb));
        using(var fbs=new Session(new()){started=true,target=fb,ready=1}){
            fbs.Receive(fbs,"今天测式",1,false);
            long startTick=Environment.TickCount64;
            var p1=fbs.PlanOutput(fbs,startTick);
            if(p1 is {} c1)fbs.Wrote(c1.text,c1.erase,c1.add,startTick);
            fbs.Receive(fbs,"今天测试",1,false);
            var p2=fbs.PlanOutput(fbs,startTick+450);
            bool smartRevise=p2 is {erase:1,add:"试"};
            fbs.Protect();
            fbs.Receive(fbs,"昨天测试一下",1,false);
            var p3=fbs.PlanOutput(fbs,startTick+900);
            Check("fallback smart revise then lock on edit",smartRevise&&p3 is {erase:0});
        }
        var original=new EditorTarget([1],new(0,0,80,24),Offset:7){Anchor=555};
        var replacement=original with {Id=[2]};
        Check("redraw requires same field",original.SameSlot(replacement)&&!original.SameAs(replacement)&&
            !original.SameSlot(replacement with{Anchor=0})&&!original.SameSlot(replacement with{Selected=true})&&
            !original.SameSlot(replacement with{Bounds=new(10,5,80,24)})&&!original.SameSlot(replacement with{Anchor=55}));
        Check("restore checks original focus twice",SafeDestination(original,original)&&!SafeDestination(original,replacement)&&
            !SafeDestination(original,original with{Offset=1})&&!SafeDestination(original,original with{Composing=true})&&
            !SafeDestination(original,original with{Selected=true})&&!SafeDestination(original,null));
        var frag=new PendingFragment();
        Check("rescue only undelivered suffix",frag.Store("从前","从前有座山",123)&&frag.Peek(124)=="有座山");
        Check("rescue expires at 60 seconds",frag.Peek(60122)!=null&&frag.Peek(60123)==null);
        Check("no correction or already delivered text",!frag.Store("甲","乙",555)&&!frag.Store("测试","测试",560));
        Check("no control keys in rescue",!frag.Store("","测试\n发送",890));
        frag.Store("","测试",256);frag.Clear();Check("discard on explicit stop",frag.Peek(257)==null);
        using var s=new Session(new()){started=true,target=original};
        int alerts=0;s.CaptureReady=()=>alerts++;
        Check("silent until device started",!s.CanCue);
        s.OnCaptureStarted(200);s.OnCaptureStarted(400);
        Check("device ready exactly once",s.CanCue&&s.meter.Opened==200&&alerts==1);
        s.mic.Cancel();Check("late cue blocked",!s.CanCue);
        using var stopped=new Session(new()){started=true,target=original,stopped=true};
        stopped.Stop(false);stopped.CaptureReady=()=>alerts++;stopped.OnCaptureStarted(1);
        Check("cancel before open",!stopped.CanCue&&alerts==1);
        using var next=new Session(new());
        Check("old callbacks cannot cross the boundary",!s.Receive(next,"A")&&!stopped.Receive(stopped,"B")&&next.Receive(next,"C")&&next.pending=="C");
        using(var cut=new Session(new()){started=true,target=original,shown="今天",ready=1}){
            cut.edit.Applied(0,cut.shown);
            Check("pending when editing",cut.Receive(cut,"今天下午")&&cut.CanWrite(cut));
            cut.CloseOutput(true);
            Check("Win H cuts before deferred cleanup",!cut.mic.IsCancellationRequested&&!cut.CanWrite(cut)&&cut.pending==null&&cut.keepUndo);
            Check("late suffix and correction rejected",!cut.Receive(cut,"今天下午，")&&!cut.Receive(cut,"明天")&&cut.shown=="今天"&&cut.pending==null);
            cut.Stop(true);
            Check("receipt still allowed with no editor access",!cut.cancel.IsCancellationRequested&&!cut.Receive(cut,"迟到")&&cut.keepUndo&&cut.OwnSuffix(80)=="今天");
            Check("restart never takes previous text",!cut.Receive(next,"旧消息")&&next.Receive(next,"新消息")&&next.pending=="新消息");
        }
        using(var auto=new Session(new()){started=true,shown="原文",pending="原文待定"}){
            auto.mic.Cancel();
            Check("timeout blocks pending IME and late callbacks before UI tick",!auto.CanWrite(auto)&&!auto.Receive(auto,"原文迟到"));
        }
        foreach(bool settle in new[]{true,false}){
            using var halted=new Session(new()){started=true,ready=1,shown="手打",pending="手打语音"};
            halted.Stop(settle);
            Check(settle?"Enter or click rejects late result":"Esc rejects late result",
                !halted.CanWrite(halted)&&!halted.keepUndo&&halted.pending==null&&!halted.Receive(halted,"手打语音")&&halted.shown=="手打");
        }
        using(var early=new Session(new())){
            early.CloseOutput(true);
            Check("stop before editor ready",!early.keepUndo&&!early.CanWrite(early)&&!early.Receive(early,"未开口"));
        }
        Check("backspace and field changes continue, sending stops",!old.StopOnBackspace&&!old.ContinueOnSend&&old.FollowFields&&
            !IsStopKey(8,old.StopOnBackspace,old.StopOnEnter));
        var continuing=JsonSerializer.Deserialize<Options>("""{"StopOnEnter":false,"ContinueOnSend":true}""");
        Check("Enter stops by default and preserves explicit continuous preferences",old.StopOnEnter&&IsStopKey(13,true,old.StopOnEnter)&&
            continuing.ContinueOnSend&&!IsStopKey(13,false,continuing.StopOnEnter)&&IsStopKey(27,false,false));
        using(var slow=new Session(new()){started=true,offline=true,pending="迟到的尾字"})
        using(var release=new ManualResetEventSlim()){
            var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration=slow.mic.Token.Register(()=>{entered.TrySetResult();release.Wait(2500);});
            slow.Stop(true,fromUi:true);
            var cleanup=slow.EndInput();
            try{
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
                Check("a blocked worker shutdown cannot hold the UI or allow stale words",
                    !cleanup.IsCompleted&&slow.stopped&&slow.mic.IsCancellationRequested&&slow.cancel.IsCancellationRequested&&
                    slow.pending==null&&!slow.Receive(slow,"迟到的尾字"));
            }finally{release.Set();await cleanup.WaitAsync(TimeSpan.FromSeconds(2));}
        }
        using(var cut=new Session(old with{StopOnBackspace=true})){
            cut.Receive(cut,"已上屏",1);
            cut.Wrote("已上屏",0,"已上屏",Environment.TickCount64);
            cut.Receive(cut,"已上屏未完成",1);
            if(IsStopKey(8,cut.cfg.StopOnBackspace,cut.cfg.StopOnEnter))cut.CloseOutput();
            Check("backspace drops pending text immediately",cut.stopped&&cut.pending==null&&!cut.keepUndo);
            Check("backspace blocks late final and next sentence",!cut.Receive(cut,"意外回改",1,true)&&
                !cut.Receive(cut,"下一句",2)&&cut.PlanOutput(cut,Environment.TickCount64+5000)==null);
        }
        var fence=new DeletionFence();
        fence.Mark("今天",280,300);
        Check("delete then echo",fence.Advance("今天","今天天晴",280,320)=="今天天");
        fence.Mark("英语单词",99,100);fence.Mark("",99,137);
        Check("two manual backspaces",fence.Advance("英语单词","英语单词单词",99,212)=="英语单词单词");
        fence.Mark("好",0,110);
        Check("intentional repeat after speech",fence.Advance("好","好好",151,451)=="好");
        fence.Mark("好",0,110);
        Check("do not suppress new words",fence.Advance("好","好天气",0,151)=="好");
        var st=new StreamText(old);
        Check("technical terms",st.Format("打开科德克斯和吉特哈布以及维艾斯扣德。",true)=="打开 Codex 和 GitHub 以及 VS Code");
        Check("mixed script and punctuation",st.Format("我在用Blender，打开Claude。",true)=="我在用 Blender，打开 Claude");
        Check("keep decimals, paths and email",st.Format(@"文件C:\test\abc.py和user@test.com，3.14。",true)==@"文件C:\test\abc.py和user@test.com，3.14");
        Check("numeric context",st.Format("四千零九十显卡，四千零九十元",true)=="4090显卡，四千零九十元");
        Check("spacing switch",new StreamText(opt).Format("测试Codex软件",true)=="测试Codex软件");
        Check("dictionary override",new StreamText(old with{Words="科德克斯=自定义"}).Format("科德克斯",true)=="自定义");
        var book=new CandidateBook();var pair=("识别","识别器");
        Check("review after second correction",!book.Offer(pair)&&book.Offer(pair)&&book.Pending==pair);
        var another=("读音","豆包");
        Check("queue corrections",!book.Offer(another)&&book.Offer(another)&&book.Size==2);
        book.Offer(another);
        Check("rank suggestions by frequency",book.Pending==another&&book.Seen(another)==3);
        book.Dismiss();
        Check("dismiss suppresses repeat",!book.Offer(another)&&book.Pending==pair);
        book.Clear();
        Check("lock clears learning",book.Pending==null&&book.Seen(pair)==0);
        var merge=Lexicon.Merge("AI=原规则","ai=忽略\n科德克斯=Codex\n科德克斯=重复");
        Check("merge without overriding",merge.added==1&&merge.skipped==2&&merge.text=="AI=原规则\n科德克斯=Codex");
        try{Lexicon.Merge("旧词","=空原词");return 102;}catch(FormatException){Check("reject malformed import",true);}
        var sample34=new Sample(1,5,10,30,80,110,10,200,4,null,false);
        var total34=new Totals().Add(sample34).Add(sample34 with{Written=310}).Add(sample34 with{Offline=true})
            .Add(sample34 with{Provider=CloudVendor.Deepgram,Failed=true})
            .Add(sample34 with{Provider=CloudVendor.Custom,Blocked=true})
            .Add(sample34 with{Streaming=true}).Add(sample34 with{Cloud=false,Offline=true});
        var rows34=Routes.Summary(total34.Outcomes);
        Check("model and failure isolation",rows34[0]==new RouteRow(3,200,300,1,100,300,1)&&rows34[1].Count==1&&rows34[3].Failed==1&&rows34[4].Count==0&&rows34[5].Median==100);
        for(int i=0;i<45;i++)total34=total34.Add(sample34);
        Check("rolling window evicts failures",Routes.Summary(total34.Outcomes)[0]==new RouteRow(30,100,100,0,0,100,0));
        Check("IME and selection",original with{Composing=true} is {} ime&&ime.WaitForIme(Environment.TickCount64)&&!ime.WaitForIme(0));
        Check("adaptive warm",Connection.AdaptiveDelay(0,500,0)==50000&&Connection.AdaptiveDelay(0,500,300000)==110000&&
            Connection.AdaptiveDelay(0,500,1800000)==240000&&Connection.AdaptiveDelay(3,500,1800000)==300000);
        Check("no warm in offline mode",!Connection.CanWarm(old with{Mode=RecognitionMode.Offline},true,true));
        var m=new Meter();
        byte[] signal=new byte[640];
        for(int i=0;i<320;i++)BitConverter.TryWriteBytes(signal.AsSpan(i*2),(short)(6500*Math.Sin(i*.05)));
        m.Observe(signal,1);
        Check("low band responds",m.Band(0)>m.Band(3)&&Indicator.Wave(1,m.Level,.1,m)>4);
        for(int i=0;i<320;i++)BitConverter.TryWriteBytes(signal.AsSpan(i*2),(short)(6500*Math.Sin(i*2.4)));
        m.Observe(signal,21);
        Check("high band responds",m.Band(3)>m.Band(0));
        m.Observe(new byte[640],41);
        Check("silence reduces to four dots",Enumerable.Range(0,4).All(i=>Indicator.Wave(i,m.Level,2,m)==4));
        Check("movement without overshoot",Indicator.SizeAt(0,0)<1&&Indicator.SizeAt(1,0)==1&&Indicator.SizeAt(1,1)<1);
        var ch=Channel.CreateUnbounded<byte[]>();
        var ws=new ScriptSocket();using var stream=new Session(new(Fast:false));
        var start=new TaskCompletionSource<System.Net.WebSockets.WebSocket>(TaskCreationOptions.RunContinuationsAsynchronously);
        var seen=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var output=new List<string>();
        var work=stream.Transport(ch.Reader,t=>{output.Add(t);seen.TrySetResult();},_=>start.Task);
        for(int i=0;i<16;i++)ch.Writer.TryWrite(Enumerable.Repeat((byte)i,640).ToArray());
        Check("no frames sent before handshake",ws.Frames==0);
        start.SetResult(ws);
        await seen.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Check("partial result before stop",output.Count>0&&output[0]=="测试意下"&&!work.IsCompleted);
        ch.Writer.Complete();await work.WaitAsync(TimeSpan.FromSeconds(3));
        Check("all queued frames sent exactly once",ws.Frames==4&&ws.Received.SequenceEqual(Enumerable.Range(0,16).SelectMany(i=>Enumerable.Repeat((byte)i,640)))&&ws.Starts==1&&ws.Finishes==1&&output[^1]=="测试一下");
        using(var split=new Session(new(Fast:false,Mode:RecognitionMode.Cloud)){started=true,inputMessage=3}){
            var audio=Channel.CreateUnbounded<byte[]>();
            byte[] a=new byte[640],b=Enumerable.Repeat((byte)3,640).ToArray();
            audio.Writer.TryWrite(a);audio.Writer.TryWrite(Session.MessageBreak);
            audio.Writer.TryWrite(Session.MessageBreak);audio.Writer.TryWrite(new byte[640]);
            audio.Writer.TryWrite(Session.MessageBreak);audio.Writer.TryWrite(b);audio.Writer.Complete();
            var sockets=new List<ScriptSocket>();
            var results=new List<string>();
            await split.Continuous(audio.Reader,(text,_,final)=>{
                if(final&&split.IsCurrentMessage(split.outputMessage))results.Add(text);
            },_=>{
                var conn=new ScriptSocket();sockets.Add(conn);
                return Task.FromResult<System.Net.WebSockets.WebSocket>(conn);
            },null).WaitAsync(TimeSpan.FromSeconds(3));
            Check("Enter separates cloud audio bursts and drops the old final and text prefix",
                sockets.Count==2&&sockets[0].Received.SequenceEqual(a)&&sockets[1].Received.SequenceEqual(b)&&
                results.SequenceEqual(["测试一下"])&&split.outputMessage==3);
        }
        // A provider returns a correction with finish-task even when the editor
        // is still waiting for the key-up. Seal the UI before cleanup runs.
        using var delayed=new Session(new(Fast:false)){started=true};
        var lateSocket=new ScriptSocket();
        var frames=Channel.CreateUnbounded<byte[]>();
        var partial=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        int emissions=0;
        var network=delayed.Transport(frames.Reader,t=>{Interlocked.Increment(ref emissions);partial.TrySetResult(t);},
            _=>Task.FromResult<System.Net.WebSockets.WebSocket>(lateSocket));
        frames.Writer.TryWrite(new byte[640]);
        string queued=await partial.Task.WaitAsync(TimeSpan.FromSeconds(3));
        delayed.CloseOutput(true);
        frames.Writer.TryWrite(new byte[640]);frames.Writer.Complete();
        await network.WaitAsync(TimeSpan.FromSeconds(3));
        Check("queued result discarded before posted cleanup",!delayed.Receive(delayed,queued)&&delayed.pending==null);
        Check("no late cloud correction or extra audio",lateSocket.Frames==1&&lateSocket.Finishes==1&&emissions==1&&delayed.usage!=null);
    }catch(Exception e){Check("unexpected "+e.GetType().Name,false);}
    File.WriteAllLines("interaction-results.txt",tests);
    return fails;
 }
}
