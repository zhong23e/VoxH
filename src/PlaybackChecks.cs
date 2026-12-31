using System.Text.Json;
using System.Text.Json.Nodes;
using System.Globalization;

static class PlaybackChecks {
    public static void Run(Action<string,bool> check){
        IterationChecks.Run(check);
        var options=new Options();
        var inner=options with {InnerCommas=true,Commas=true,Periods=false,Questions=false,Exclamations=false,Spacing=false,Polish=false};
        var words=new StreamText(inner);
        string Read(int id,string text,bool done=false)=>words.Update(new JsonObject{["sentence_id"]=id,["text"]=text,["sentence_end"]=done});
        check("no leading or trailing commas in live preview",Read(1,"，因为下雨了，")=="因为下雨了");
        check("preserve clause comma when text arrives",Read(1,"因为下雨了，，所以，")=="因为下雨了，所以");
        check("filter redundant punctuation on final",Read(1,"因为下雨了，所以！？……，",true)=="因为下雨了，所以");
        check("ignore empty punctuation segment",Read(2,"？！",true)=="因为下雨了，所以");
        check("defer comma across recognizer packets",Read(3,"我先回家。",true)=="因为下雨了，所以，我先回家");
        check("no guessed homophone replacements",words.Format("所以，这是以前的版本。",true)=="所以，这是以前的版本");
        check("do not invent commas from pauses",words.Format("所以。我们！就？继续吧；好的",true)=="所以我们就继续吧好的");
        check("preserve times decimals and paths",words.Format(@"12：30，3.14，D:\test\api.py。",true)==@"12：30，3.14，D:\test\api.py");
        check("leave technical punctuation intact",words.Format("看 https://x.example?q=1&x=2，`a!=b;`。",true)=="看 https://x.example?q=1&x=2，`a!=b;`");
        check("English numbers and times",new StreamText(inner with{SpeechLanguage=1}).Format("costs 1,234.50, by 11:30!",true)=="Costs 1,234.50, by 11:30");
        check("preserve explicit spoken symbols",new StreamText(inner with{Symbols=true}).Format("输入空格",true)==" "&&new StreamText(inner with{Symbols=true}).Format("输入逗号",true)=="，");
        check("other profiles retain normal punctuation",new StreamText(options).Format("为什么？好！",true)=="为什么？好！");
        var tailHold=new RevisionControl();
        tailHold.Accept("好，走","好",1,false,500,true);
        check("held character never leaves a comma",tailHold.Candidate("好，走",520)=="好"&&tailHold.Candidate("好，走",620)=="好，走");
        using(var changing=new Session(inner)){
            changing.Receive(changing,"所已",1);
            changing.Wrote("所已",0,"所已",Environment.TickCount64);
            changing.Receive(changing,"所以",1,true);
            check("service final can still revise an interim homophone",changing.PlanOutput(changing,Environment.TickCount64) is {erase:1,add:"以"});
        }
        // Reproduce short-lived corrections, mixed edits and literal technical input.
        EditorTarget imeField=new([77],new(0,0,440,40),Composing:true);
        using(var imeSession=new Session(options){target=imeField,lastTyped=Environment.TickCount64-5000}){
            check("long IME selection holds even after 5s",imeSession.WaitForIme(imeField));
            check("composition does not carry over to another editor",!imeSession.WaitForIme(imeField with{Id=[78]}));
            check("IME clears after commit",!imeSession.WaitForIme(imeField with{Composing=false}));
        }
        using(var pasted=new Session(options){target=imeField with{Composing=false}}){
            pasted.Receive(pasted,"打开项目",1);
            pasted.Wrote("打开项目",0,"打开项目",Environment.TickCount64);
            pasted.BeforeKey(86,true);pasted.Protect(170);
            pasted.Receive(pasted,"请打开项目继续",1,true);
            var result=pasted.PlanOutput(pasted,Environment.TickCount64+350);
            check("paste remains outside correction range",result is {erase:0,add:"继续"});
            pasted.CloseOutput();
            check("no late write while paste settles",pasted.PlanOutput(pasted,Environment.TickCount64+500)==null);
        }
        using(var deleting=new Session(options){target=imeField with{Composing=false}}){
            deleting.Receive(deleting,"做一下测试",1);
            deleting.Wrote("做一下测试",0,"做一下测试",Environment.TickCount64);
            deleting.BeforeKey(8,false);deleting.Protect();
            deleting.BeforeKey(8,false);deleting.Protect();
            deleting.Receive(deleting,"做一下测试测试然后",1,true);
            check("two manual backspaces ignore late same-sentence echo",deleting.PlanOutput(deleting,Environment.TickCount64+1800) is {erase:0,add:"然后"});
        }
        Session ReplaceWord(){
            var host=new Session(options with{StopOnBackspace=false}){target=imeField with{Composing=false}};
            host.Receive(host,"做测试",1);
            host.Wrote("做测试",0,"做测试",Environment.TickCount64);
            foreach(int key in new[]{8,8,65,66}){host.BeforeKey(key,false);host.Protect();}
            return host;
        }
        using(var typed=ReplaceWord()){
            typed.Receive(typed,"做测试测试继序",1,true);
            var plan=typed.PlanOutput(typed,Environment.TickCount64+350);
            check("typed replacement keeps backspace echo protection",plan is {erase:0,add:"继序"});
            if(plan is {} append)typed.Wrote(append.text,append.erase,append.add,Environment.TickCount64);
            typed.Receive(typed,"做测试测试继续",1,true);
            check("only new dictation after the typed replacement can be corrected",
                typed.edit.Editable==2&&typed.PlanOutput(typed,Environment.TickCount64+700) is {erase:1,add:"续"});
        }
        using(var shrink=ReplaceWord()){
            bool quiet=true;
            foreach(string packet in new[]{"做测","做","做测"}){
                shrink.Receive(shrink,packet,1,true);
                quiet&=shrink.PlanOutput(shrink,Environment.TickCount64+350)==null;
            }
            shrink.Receive(shrink,"做测试然后",1,true);
            check("retracted deleted word stays suppressed across partial restoration",
                quiet&&shrink.PlanOutput(shrink,Environment.TickCount64+700) is {erase:0,add:"然后"});
        }
        using(var spoken=ReplaceWord()){
            spoken.meter.LastVoice=200;
            spoken.Receive(spoken,"做测试测试",1,true);
            check("fresh speech may repeat the corrected word in the same sentence",
                spoken.PlanOutput(spoken,Environment.TickCount64+350) is {erase:0,add:"测试"});
        }
        using(var expired=ReplaceWord()){
            expired.Receive(expired,"做测试测试",1,true);
            check("deletion protection expires without another key",
                expired.PlanOutput(expired,Environment.TickCount64+4000) is {erase:0,add:"测试"});
        }
        using(var repeat=new Session(options){target=imeField with{Composing=false}}){
            repeat.Receive(repeat,"非常好",1,true);
            repeat.Wrote("非常好",0,"非常好",Environment.TickCount64);
            repeat.BeforeKey(8,false);repeat.Protect();
            repeat.Receive(repeat,"非常好好",2,true);
            check("next sentence may repeat deleted suffix",repeat.PlanOutput(repeat,Environment.TickCount64+50) is {erase:0,add:"好"});
        }
        using(var interim=new Session(options)){
            interim.Receive(interim,"今天下午",1);
            interim.Wrote("今天下午",0,"今天下午",Environment.TickCount64);
            interim.Receive(interim,"今天",1);
            check("short shrinking partial does not erase immediately",interim.PlanOutput(interim,Environment.TickCount64)==null);
            interim.Receive(interim,"今天下午去",1);
            check("recovered partial appends only",interim.PlanOutput(interim,Environment.TickCount64) is {erase:0,add:"去"});
            interim.Receive(interim,"今天",1,true);
            check("confirmed shrink can apply immediately",interim.PlanOutput(interim,Environment.TickCount64) is {erase:2,add:""});
        }
        var technical=new StreamText(Lexicon.ForApp(options,"Codex",false));
        check("dev spoken product names",technical.Format("打开反重力编辑器和沃克斯 H。",true)=="打开 Antigravity 编辑器和 VoxH");
        check("dev compound terms",technical.Format("type script 和 web socket，git hub actions",true)=="TypeScript 和 WebSocket，GitHub Actions");
        check("non-development antigravity remains literal",new StreamText().Format("研究反重力现象。",true)=="研究反重力现象");
        check("preserve Chinese Windows path",technical.Format(@"打开 D:\科德克斯\布兰德\api-key.txt。",true)==@"打开 D:\科德克斯\布兰德\api-key.txt");
        check("preserve URL query",technical.Format("https://example.com/?api=codex&lang=python。",true)=="https://example.com/?api=codex&lang=python");
        check("preserve tagged email",technical.Format("codex+api@example.org。",true)=="codex+api@example.org");
        check("preserve inline code and format adjacent text",technical.Format("修复 `api=codex` 和科德克斯。",true)=="修复 `api=codex` 和 Codex");
        check("protect command-line flags",technical.Format("传入 --api-key 和 --use-gpu。",true)=="传入 --api-key 和 --use-gpu");
        check("term overrides still win",new StreamText(Lexicon.ForApp(new Options(Words:"web socket=个人协议"),"Code",false)).Format("web socket",true)=="个人协议");
        foreach(int key in new[]{86,88,89,90,45}){
            using var host=new Session(options);
            host.BeforeKey(key,true);
            long gate=host.edit.RequireFreshAfter;
            host.Receive(host,"继续",1,true);
            check($"external edit {key} holds for fresh target",gate>0&&host.PlanOutput(host,gate-1)==null&&host.PlanOutput(host,gate) is {erase:0,add:"继续"});
        }
        check("quoted path and adjacent prose",technical.Format(@"查看 ""D:\project files\科德克斯\api.cs"" 和科德克斯。",true)==@"查看 ""D:\project files\科德克斯\api.cs"" 和 Codex");
        check("literal punctuation even in search",new StreamText(Lexicon.ForApp(options,"msedge",true)).Format("https://www.example.com/?api=codex&x=2？",true)=="https://www.example.com/?api=codex&x=2");
        var burst=new RevisionControl();
        burst.Accept("今天","今天下午",1,false,100,false);
        check("stable shorter partial can settle",burst.HoldRewrite("今天下午","今天",219)&&!burst.HoldRewrite("今天下午","今天",220));
        burst.Accept("今添","今天",2,false,300,false);
        check("transient homophone held",burst.HoldRewrite("今天","今添",340));
        burst.Accept("今天去","今天",2,false,345,false);
        check("restore and append without delay",!burst.HoldRewrite("今天","今天去",345));
        burst.Accept("今添去","今天去",2,false,400,false);
        burst.Accept("今添去哪","今天去",2,false,460,false);
        burst.Accept("今添去哪里","今天去",2,false,520,false);
        check("bounded rewrite delay",burst.HoldRewrite("今天去","今添去哪里",535)&&!burst.HoldRewrite("今天去","今添去哪里",550));
        burst.Accept("明天去","今天去",2,true,552,false);
        check("confirmed corrections bypass wait",!burst.HoldRewrite("今天去","明天去",552));

        using var s=new Session(options);
        string editor="";
        int backspaces=0;
        void Say(string text,int id=1,bool done=false){
            if(!s.Receive(s,text,id,done))throw new Exception("active input rejected");
            if(s.PlanOutput(s,Environment.TickCount64) is not {} p)return;
            var indexes=StringInfo.ParseCombiningCharacters(editor);
            if(p.erase>0)editor=editor[..indexes[^p.erase]];
            editor+=p.add;backspaces+=p.erase;
            s.Wrote(p.text,p.erase,p.add,Environment.TickCount64);
        }
        Say("帮我打开");s.Protect();editor+="Codex";
        Say("帮我打开的设");Say("帮我打开的设置");
        Say("请帮我打开的设置",1,true);
        check("manual Codex survives prefix rewrite",editor=="帮我打开Codex的设置"&&backspaces==0);
        Say("请帮我打开的设置今添",2);Say("请帮我打开的设置今天",2,true);
        check("new sentence can correct again",editor=="帮我打开Codex的设置今天"&&backspaces==1);
        s.Protect();editor=editor[..^2];
        Say("请帮我打开的设置",2);Say("请帮我打开的设置今天",2);
        check("shrinking echo cannot restore two deleted characters",editor=="帮我打开Codex的设置");
        Say("请帮我打开的设置今天今天",3);
        check("actual repetition in next sentence",editor=="帮我打开Codex的设置今天");
        var r=new RevisionControl();
        r.Accept("语音","",1,false,0,true);
        check("first character immediate",r.Candidate("语音",0)=="语");
        check("no indefinite final character hold",r.Candidate("语音",99)=="语"&&r.Candidate("语音",100)=="语音");
        r.Accept("语音识别","语音",1,true,20,true);
        check("final flush during active session",r.Candidate("语音识别",20)=="语音识别");
        r.Accept("结果","",2,false,30,false);
        check("large unstable edit coalesced",r.Wait(9,31)&&!r.Wait(9,190)&&!r.Wait(1,31));
        r.Applied(1,35);
        check("ordinary append bypasses gap",!r.Wait(0,40)&&r.Wait(1,40)&&r.Wait(1,384)&&!r.Wait(1,385));
        foreach(int gap in new[]{0,160,350}){
            var trace=new RevisionControl(gap);int wait=0,erased=0;
            string seen="今添";
            for(int t=0;t<=800;t+=10){
                string text=t<40?"今天":t<80?"今添":t<120?"今天":t<160?"今添":t<200?"今天":t<240?"今添":"今天";
                if(t<=240&&t%40==0)trace.Accept(text,seen,1,false,t,false);
                var d=StreamText.Diff(seen,text);
                if(d.erase>0&&!trace.Wait(d.erase,t)){
                    erased+=d.erase;trace.Applied(d.erase,t);seen=text;wait=t;
                }
            }
            check($"gap {gap} ms, erased {erased}, last change at {wait} ms",seen=="今天"&&erased==(gap==0?7:gap==160?3:1));
        }
        foreach(int delay in new[]{100,160}){
            var trace=new RevisionControl(160,delay);
            trace.Accept("尾字","尾",1,false,0,true);
            check($"tail deadline {delay} ms",trace.Candidate("尾字",delay-1)=="尾"&&trace.Candidate("尾字",delay)=="尾字");
        }
        var area=new Rectangle(-1920,0,1920,1080);
        var caret=new Rectangle(-1100,550,2,22);
        var size=new Size(94,80);var pin=new Point(-1100,580);
        var moved=Indicator.AvoidCandidate(area,pin,size,1,caret);
        check("temporary IME clearance on second display",moved!=pin&&moved.Y+size.Height<caret.Y&&area.Contains(new Rectangle(moved,size)));
        check("restore saved position after IME",Indicator.AvoidCandidate(area,pin,size,1,Rectangle.Empty)==pin);
        var history=new History();
        int writes=0,cross=0,stale=0;
        for(int i=0;i<1000;i++){
            using var a=new Session(options with{Stable=true}){started=true,shown="旧"};
            using var b=new Session(options){started=true};
            a.Receive(a,"旧消息",1,false);
            if(i%5==0)a.mic.Cancel();
            else if(i%5==1)a.CloseOutput();
            else if(i%5==2)a.Stop(false);
            else if(i%5==3){a.ready=40;a.Stop(true);}
            else{a.offline=true;a.Stop(true);}
            if(a.PlanOutput(a,Environment.TickCount64+1000)!=null||a.Receive(a,"迟到的修正",1,true))writes++;
            if(a.Receive(b,"旧")||a.PlanOutput(b,Environment.TickCount64+100)!=null||!b.Receive(b,"新")||b.pending!="新")cross++;
            b.meter.Speech=10;b.written=100+i;b.reused=i%2==0;
            history.Add(b.Report());a.usage=new Usage(8,2);history.Add(a.Report());
            if(history.Latest.Sequence!=b.sequence)stale++;
        }
        check($"1000 stops, late writes {writes}, cross-session {cross}, stale stats {stale}",writes+cross+stale==0);
        var h=history.Snapshot();
        check("last 30 speech durations and p90",h.Count==30&&h.Median==1074&&h.P90==1086&&h.Worst==1089&&h.Second==1088&&h.Third==1087&&h.Silent==1000);
        var lex=new Lexicon(options);
        foreach(bool streaming in new[]{true,false}){
            var payload=JsonNode.Parse(JsonSerializer.Serialize(Session.Payload(options with{Streaming=streaming},lex)));
            var p=payload["parameters"];
            check("model payload "+streaming,((string)payload["model"]).EndsWith(streaming?"streaming":"message")&&
                (p["intermediate_result_enabled"]==null)==streaming&&(p["disfluency_removal_enabled"]==null)==streaming&&
                (int)p["sample_rate"]==16000&&(bool)p["heartbeat"]&&p["vocabulary"]==null);
        }
        var st=new StreamText(options);
        check("version and currency",st.Format("版本3点1点2，4090元，1点75元。",true)=="版本3.1.2，4090元，1.75元");
        check("shortcut and paths",st.Format(@"Win加H，D:\test\abc.py，3.14。",true)==@"Win + H，D:\test\abc.py，3.14");
        check("protected paths",st.Format(@"D:\win+h\bin，user@codex.org。",true)==@"D:\win+h\bin，user@codex.org");
        int epoch=Connection.Generation;
        Connection.ReuseFailed(epoch);check("expired socket shorter TTL",Connection.ReuseWindow==27500);
        Connection.Accepted(epoch,true);check("healthy reuse recovers gradually",Connection.ReuseWindow==32500);
        Connection.NetworkFailure(epoch);Connection.NetworkFailure(epoch);
        check("consecutive failures back off",Connection.OfflineLikely);
        Connection.Invalidate();
        check("network change clears backoff",!Connection.OfflineLikely&&Connection.ReuseWindow==55000);
    }
}
