static class DailyChecks {
 internal static void Run(Action<bool,string> check){
  foreach(var mode in new[]{RecognitionMode.Cloud,RecognitionMode.Api,RecognitionMode.Auto}){
   var saved=new Options(Mode:mode,Fast:true,CloudFallback:true,ApiUrl:"https://example.org",ApiModel:"voice",WarmIdle:true);
   var temp=Live.EffectiveRoute(saved,true);
   check(temp.Mode==RecognitionMode.Offline&&!temp.CloudFallback&&!temp.WarmIdle&&!temp.Fast&&
     Profiles.RouteFor(temp,"Codex").Mode==RecognitionMode.Offline&&
     ReferenceEquals(saved,Live.EffectiveRoute(saved,false))&&saved.Mode==mode,"temporary mode restores "+mode);
  }
  var local=new Options(Mode:RecognitionMode.Offline);
  foreach(var cfg in new Options[]{local,new(Mode:RecognitionMode.Auto),new(Mode:RecognitionMode.Api,ApiFinish:true)}){
   using var s=new Session(cfg){started=true,offline=cfg.Mode!=RecognitionMode.Api};
   check(s.FinishOnToggle()&&s.finishBudget==(cfg.PublicApi()?3000:800)&&!s.FinishOnToggle()&&s.CanWrite(s),
     "toggle only stops the microphone "+cfg.Mode);
   s.Stop(false);
   check(!s.Receive(s,"late",0,true),"new input preempts "+cfg.Mode);
  }
  using var before=new Session(local);
  check(!before.FinishOnToggle(),"cancel before capture");
  var defaults=System.Text.Json.JsonSerializer.Deserialize<Options>("{\"Mode\":1}");
  check(defaults.LocalFinish&&!defaults.ApiFinish,"legacy options enable local finish only");
  foreach(var reason in new[]{RunEnd.Focus,RunEnd.Cancelled,RunEnd.Editing,RunEnd.TimedOut,RunEnd.Protected,RunEnd.NoField}){
    using var x=new Session(local){started=true,offline=true};
    x.EndReason(reason);x.EndReason(RunEnd.Pending);
    check(RunEntry.From(x).Cause==reason,"preserve primary stop reason "+reason);
  }
  var runs=new RunLog();
  for(int i=0;i<22;i++){
    using var x=new Session(local){started=true,offline=true};
    x.meter.Speech=55;
    runs.Add(x);
  }
  check(runs.Recent.Count()==20&&runs.Last?.Cause==RunEnd.NoWords,"bounded in-memory attempts");
  before.EndReason(RunEnd.Protected,13);runs.Add(before);
  check(runs.Last?.Cause==RunEnd.NoWords,"late cleanup cannot replace latest attempt");
  runs.Clear();
  check(runs.Last==null,"clear diagnostic history");
  using var api=new Session(new(Mode:RecognitionMode.Api)){started=true,attemptedCloud=true,apiIssue=15};
  var sample=api.Report();
  check(api.FailureCode(new LocalFailure(""))==15&&new Totals().Add(sample).OtherCloud==1,"public API isolated from Qwen and local diagnostics");
  check(Routes.Names.Length==Routes.Count&&Enumerable.Range(14,8).All(i=>Bridge.Diagnosis(i,true).title.StartsWith("E"+i)),"API errors and route count");
  check(Routes.Summary([[],[],[],[],[],[500],[700]])[6].Count==0,"legacy mixed API data not attributed to loopback");
 }
}
