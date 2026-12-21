using System.Diagnostics;
using System.Text.Json.Nodes;

sealed partial class WebSettingsForm {
    CancellationTokenSource comparison;
    async void CompareModels(JsonNode message){
        if(comparison!=null)return;
        using var run=comparison=CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
        var results=new List<object>();
        try{
            var ids=message["ids"]?.AsArray().Select(n=>(string)n).ToArray()??[];
            if(ids.Length!=2||ids[0]==ids[1]||initial.Mode==RecognitionMode.Offline)throw new InvalidOperationException();
            var targets=ids.Select(id=>Profiles.Resolve(initial,id)).ToArray();
            if(!OnlineAllowed||targets.Any(o=>!Profiles.Has(o)))throw new InvalidOperationException();
            foreach(var target in targets){
                if(run.IsCancellationRequested)break;
                if(!OnlineAllowed)throw new InvalidOperationException();
                var id=Profiles.Id(target);
                string name=Profiles.Name(target);
                using var process=new Process{StartInfo=new(Bridge.EnginePath,"/compare-sample"){
                    CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true}};
                using var ct=CancellationTokenSource.CreateLinkedTokenSource(run.Token);
                ct.CancelAfter(19000);
                try{
                    if(!process.Start())throw new InvalidOperationException();
                    // Form disposal can close the message loop before an async
                    // continuation runs. Cancel the exact helper synchronously.
                    using var registration=ct.Token.Register(()=>{
                        try{if(!process.HasExited)process.Kill();}catch{}
                    });
                    await process.StandardInput.WriteLineAsync(id);
                    process.StandardInput.Close();
                    await process.WaitForExitAsync(ct.Token);
                    if(process.ExitCode!=0)throw new IOException();
                    var response=JsonNode.Parse(await process.StandardOutput.ReadToEndAsync(ct.Token));
                    results.Add(new{name,ms=(long)response["ms"],text=(string)response["text"]});
                }catch{
                    try{if(!process.HasExited)process.Kill();}catch{}
                    results.Add(new{name,ms=0});
                }
            }
        }catch{results.Add(new{name="VoxH",ms=0});}
        finally{comparison=null;if(!IsDisposed)Post(new{type="modelResults",results,cancelled=run.IsCancellationRequested});}
    }
}
