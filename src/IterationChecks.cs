using System.Text.Json.Nodes;

static class IterationChecks {
    public static void Run(Action<string,bool> check){
        foreach(string action in new[]{"type","paste","backspace","click"}){
            string field="";
            using var s=new Session(new()){target=new EditorTarget([7],new(0,0,480,30))};
            void Say(string next,bool done=false){
                s.Receive(s,next,1,done);
                long now=Environment.TickCount64+600;
                if(s.PlanOutput(s,now) is {} change){
                    field=field[..^change.erase]+change.add;
                    s.Wrote(change.text,change.erase,change.add,now);
                }
            }
            Say("请打开");
            if(action=="backspace"){s.BeforeKey(8,false);field=field[..^1];}
            if(action is "type" or "paste"){s.BeforeKey(86,action=="paste");field+="VoxH";}
            s.Protect(150);
            var prefix=field;
            Say("请打开的设制");Say("请打开的设置",true);
            check(action+" seals prefix and preserves future correction",field==prefix+"的设置");
            s.Protect();field+="！";Say("请打开的设置和测式");Say("请打开的设置和测试",true);
            check(action+" repeated boundary",field==prefix+"的设置！和测试");
            s.CloseOutput();Say("请打开的设置和测试迟到",true);
            check(action+" no late output",field==prefix+"的设置！和测试");
        }
        var editor=new EditorTarget([31],new(0,0,60,50),Composing:true);
        using(var s=new Session(new()){target=editor,lastTyped=Environment.TickCount64-45000}){
            check("active IME cannot time out",!s.RetireIme(editor,false,1000)&&s.WaitForIme(editor));
            s.HintCommit(1000);
            check("IME gesture needs quiet checks",!s.RetireIme(editor,false,1100)&&!s.RetireIme(editor,false,1400));
            check("IMM resets quiet counter",!s.RetireIme(editor,true,1480)&&!s.RetireIme(editor,false,1560));
            check("selection blocks recovery",!s.RetireIme(editor with{Selected=true},false,1640));
            check("foreign editor blocks recovery",!s.RetireIme(editor with{Id=[32]},false,1720));
            check("stale hint clears after confirmed commit",!s.RetireIme(editor,false,1800)&&s.RetireIme(editor,false,1880)&&!s.WaitForIme(editor));
        }
        using(var s=new Session(new())){
            byte[] sample=[1,2,3];
            s.BeginInput(1,[31],(writer,owner)=>{writer.TryWrite(sample);writer.TryComplete();});
            check("parallel input requires original field",s.AcceptsTarget(1,editor)&&!s.AcceptsTarget(2,editor)&&
                 !s.AcceptsTarget(1,editor with{Id=[33]})&&!s.AcceptsTarget(1,editor with{Fallback=true}));
            s.Stop(false);s.EndInput().GetAwaiter().GetResult();
            check("cancel clears pending frames without cloud",!s.attemptedCloud&&sample.All(b=>b==0));
        }
        var rev=new RevisionControl();rev.Accept("尾字","",1,false,0,true);
        check("pause releases tail at 35 ms",rev.Candidate("尾字",34,true)=="尾"&&rev.Candidate("尾字",35,true)=="尾字"&&rev.Candidate("尾字",35)=="尾");
        using(var replay=new RecoveryAudio()){
            replay.Note(new JsonObject{["sentence_end"]=false},"今天下午三点开会");
            check("handoff preserves new words after uncertain tail",replay.Merge("今天下午三点，然后发邮件",true)=="今天下午三点开会，然后发邮件");
            check("handoff exact overlap",replay.Merge("三点开会，然后发邮件",true)=="今天下午三点开会，然后发邮件");
            check("handoff no overlap",replay.Merge("请通知小李",true)=="今天下午三点开会请通知小李");
        }
        var fmt=new StreamText(Lexicon.ForApp(new Options(),"Codex",false));
        check("spoken version",fmt.Format("把版本改成四点三点零。",true)=="把版本改成4.3.0");
        check("keep clock",fmt.Format("下午三点开会。",true)=="下午三点开会");
        check("technical literals",fmt.Format("api-key api_key api.json。",true)=="api-key api_key api.json");
        check("digit model",fmt.Format("RTX 四零九零。",true)=="RTX 4090");
        check("opt-in spoken units",new StreamText(new Options(Units:true)).Format("三十毫秒，十六吉字节",true)=="30ms，16GB");
        check("units default off",fmt.Format("三十毫秒",true)=="三十毫秒");
        check("service health",Routes.Summary([[280,150,0,0]])[0] is {LastSuccess:150,Streak:2});
    }
}
