using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using NativeUI;
using static UiaIds;

sealed partial record EditorTarget {
    public static bool SuffixFixture(nint host,string id,string expected){
        var root=Client.ElementFromHandle(host);
        var item=root.FindFirstBuildCache(TreeScope.TreeScope_Descendants,Client.CreatePropertyCondition(30011,id),Cache);
        return FromCached(item)!=null&&ReadSuffix(item,2)==expected;
    }
    public static EditorTarget Fixture(nint host,string id){
        var root=Client.ElementFromHandle(host);
        var match=Client.CreatePropertyCondition(30011,id);
        var item=root.FindFirstBuildCache(TreeScope.TreeScope_Descendants,match,Cache);
        return FromCached(item,true);
    }
    public static (bool ok,string report) Inspect(nint testForm, string id,bool expected,bool expectSelection=false) {
        // Search by the test fixture id in this isolated form only.
        var root=Client.ElementFromHandle(testForm);
        var match=Client.CreatePropertyCondition(30011,id);
        var el=root.FindFirstBuildCache(TreeScope.TreeScope_Descendants,match,Cache);
        if(el==null)return (false,$"{id} element not visible to UIA");
        var target=FromCached(el,true);
        bool right=(target!=null)==expected;
        if(expected&&target!=null) {
            var again=FromCached(el.BuildUpdatedCache(Cache));
            if(!target.SameAs(again)||target.Bounds.IsEmpty)right=false;
            if(expectSelection&&!target.Selected)right=false;
        }
        string flags=$"type={el.CachedControlType}, role={el.CachedAriaRole}, value={Available(el,UIA_IsValuePatternAvailablePropertyId)}, text={Available(el,UIA_IsTextPatternAvailablePropertyId)}, allowed={target!=null}, selection={target?.Selected}";
        return (right,$"{id,-20}  {(right?"PASS":"FAIL")}   {flags}");
    }
}

sealed class Fixtures:Form {
    protected override bool ShowWithoutActivation=>true;
    readonly WebView2 doc=new(){Dock=DockStyle.Fill};
    readonly List<string> report=new();
    int failed;
    const string Cases="""
        <!doctype html><html lang="zh"><head><meta charset="utf-8">
        <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">
        <style>body{margin:2px}input,textarea,div,button,select{display:block;min-height:21px;width:320px;padding:1px;border:1px solid #aaa;margin:0}</style></head>
        <body>
        <input id="plain" type="text" value="test">
        <input id="search" type="search">
        <input id="email" type="email">
        <input id="address" type="url">
        <textarea id="multiline">first line
        another line</textarea>
        <div id="richText" contenteditable="true">Hi</div>
        <div id="chat" contenteditable="true" role="textbox" aria-multiline="true">测试</div>
        <div id="editor" contenteditable="true" role="combobox" aria-expanded="false" aria-autocomplete="list"><p>test</p></div>
        <input id="suggest" role="combobox" aria-expanded="false" aria-autocomplete="list">
        <div id="single" contenteditable="plaintext-only">文本</div>
        <input id="telephone" type="tel">
        <div id="nested" contenteditable="true" role="textbox"><p><span>first</span><b>second</b></p></div>
        <textarea id="code" spellcheck="false" aria-label="Editor">let value = 1</textarea>
        <div id="compose" role="textbox" aria-multiline="true" contenteditable="true"><br></div>
        <input id="password" type="password">
        <input id="readonly" type="text" readonly>
        <textarea id="locked" readonly>locked</textarea>
        <input id="disabled" type="text" disabled>
        <button id="send">Send</button>
        <select id="select"><option>option</option></select>
        <div id="static" tabindex="0">ordinary</div>
        <div id="plainGroup" role="group" tabindex="0">not editable</div>
        <div id="ariaLocked" role="textbox" tabindex="0" aria-readonly="true">locked</div>
        <a id="url" href="#none">link</a>
        </body></html>
        """;
    // Probe a known, private DOM node only. The WebView is never brought to
    // the foreground. Insert each field after the first unsuccessful probe.
    async Task TestDelayed(nint form,string id,int delay,bool expected){
        var timer=Stopwatch.StartNew();
        var missed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var key=FocusAcquisition.Find(()=>true,()=>form,(handle,attempt)=>{
            var target=EditorTarget.Fixture(handle,"late"+id);
            if(attempt==1&&target==null)missed.TrySetResult();
            return target;
        },CancellationToken.None,expected?FocusAcquisition.Budget:500);
        await missed.Task.WaitAsync(TimeSpan.FromMilliseconds(1200));
        await Task.Delay(delay);
        string created=await doc.ExecuteScriptAsync($"(()=>{{let el=document.getElementById('{id}').cloneNode(true); el.id='late{id}';document.body.prepend(el);el.focus();return el.id;}})()");
        long createdAt=timer.ElapsedMilliseconds;
        var result=await key;
        long foundAt=timer.ElapsedMilliseconds;
        var visible=await Task.Run(()=>EditorTarget.Inspect(form,"late"+id,expected));
        bool correct=created.Contains("late"+id)&&visible.ok&&result.Attempts>1&&!result.Aborted&&
                     (result.Editor!=null)==expected&&(!expected||result.Handle==form);
        if(!correct)failed++;
        report.Add($"deferred {id,-12} {(correct?"PASS":"FAIL")}   createdAfter={delay}ms attempts={result.Attempts} elapsed={foundAt}ms waitAfterDOM={Math.Max(0,foundAt-createdAt)}ms accepted={result.Editor!=null}");
        await doc.ExecuteScriptAsync($"document.getElementById('late{id}').remove()");
    }
    async Task<int> NativeChecks(){
        int errors=0;
        using var normal=new TextBox();
        using var rich=new RichTextBox();
        using var locked=new TextBox{ReadOnly=true};
        using var masked=new TextBox{PasswordChar='*'};
        using var disabled=new TextBox{Enabled=false};
        using var select=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
        var inputs=new Control[]{normal,rich,locked,masked,disabled,select};
        foreach(var input in inputs)Controls.Add(input);
        var handles=inputs.Select(c=>c.Handle).ToArray();
        // Actual native HWNDs and GetWindowLong/EM_GETSEL. Only the source of
        // the changing HWND is simulated. No keyboard or mouse input is sent.
        foreach(int i in Enumerable.Range(0,inputs.Length)){
            int sequence=0;
            var m=await FocusAcquisition.Find(()=>true,()=>++sequence<3?0:handles[i],
              (h,n)=>EditorTarget.Read(false,h,n),CancellationToken.None,500);
            bool ok=!m.Aborted&&(m.Editor!=null)==(i<2);
            if(!ok)errors++;
            report.Add($"native {i,-15} {(ok?"PASS":"FAIL")}   type={inputs[i].GetType().Name} allowed={m.Editor!=null}");
        }
        nint priorHandle=normal.Handle;
        normal.PasswordChar='*';
        bool blocked=priorHandle==normal.Handle&&await Task.Run(()=>EditorTarget.Read(false,priorHandle,1)==null);
        normal.PasswordChar='\0';
        bool restored=priorHandle==normal.Handle&&await Task.Run(()=>EditorTarget.Read(false,priorHandle,1)!=null);
        if(!blocked||!restored)errors++;
        report.Add($"native same handle mask {(blocked&&restored?"PASS":"FAIL")} blocked={blocked} restored={restored}");
        int miss=0;
        var latency=Stopwatch.StartNew();
        for(int i=0;i<24;i++){
            int reads=0;
            var m=await FocusAcquisition.Find(()=>true,()=>++reads==1?handles[0]:handles[1],
                (h,n)=>EditorTarget.Read(false,h,n),CancellationToken.None);
            if(m.Editor==null||m.Handle!=handles[1]||m.Attempts!=2)miss++;
        }
        if(miss>0)errors++;
        report.Add($"native rapid switch    {(miss==0?"PASS":"FAIL")}   correct={24-miss}/24 elapsed={latency.ElapsedMilliseconds}ms");
        return errors;
    }
    public Fixtures(){
        ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;Opacity=0;
        Size=new(680,860);Controls.Add(doc);
        Shown+=async(_,_)=>{
            try{
                var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Environment.CurrentDirectory,"test-profile"));
                await doc.EnsureCoreWebView2Async(env);
                var loaded=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                doc.NavigationCompleted+=(_,e)=>loaded.TrySetResult();
                doc.NavigateToString(Cases);await loaded.Task.WaitAsync(TimeSpan.FromSeconds(8));
                nint form=Handle;
                await Task.Run(()=>EditorTarget.Inspect(form,"plain",true));
                await Task.Delay(600);
                foreach(var id in new[]{"plain","search","email","address","multiline","richText","chat","editor","suggest","single","telephone","nested","code","compose",
                         "password","readonly","locked","disabled","send","select","static","plainGroup","ariaLocked","url","selection"}) {
                    bool allow=id is not ("password" or "readonly" or "locked" or "disabled" or "send" or "select" or "static" or "plainGroup" or "ariaLocked" or "url");
                    string target=id=="selection"?"plain":id;
                    await doc.ExecuteScriptAsync($"document.getElementById('{target}').focus();");
                    if(id=="selection")await doc.ExecuteScriptAsync("document.getElementById('plain').setSelectionRange(0,2);");
                    await Task.Delay(75);
                    var pair=await Task.Run(()=>EditorTarget.Inspect(form,target,allow,id=="selection"));
                    if(!pair.ok)failed++;
                    report.Add(pair.report);
                }
                // Change the same node under the same host without sending a key.
                foreach(string kind in new[]{"password","text"}){
                    await doc.ExecuteScriptAsync($"document.getElementById('plain').type='{kind}';document.getElementById('plain').focus();");
                    await Task.Delay(100);
                    var pair=await Task.Run(()=>EditorTarget.Inspect(form,"plain",kind=="text"));
                    if(!pair.ok)failed++;
                    report.Add("same element "+kind+" "+pair.report);
                }
                foreach(var example in new[]{("plain","st"),("chat","测试")}){
                    var id=example.Item1;
                    await doc.ExecuteScriptAsync($"(()=>{{const e=document.getElementById('{id}');e.focus();if(e.setSelectionRange)e.setSelectionRange(4,4);else{{const r=document.createRange();r.selectNodeContents(e);r.collapse(false);getSelection().removeAllRanges();getSelection().addRange(r);}}}})()");
                    await Task.Delay(100);
                    bool ok=await Task.Run(()=>EditorTarget.SuffixFixture(form,id,example.Item2));
                    if(!ok)failed++;
                    report.Add($"suffix {id} {(ok?"PASS":"FAIL")}");
                }
                foreach(var item in new[]{("plain",12),("multiline",35),("chat",110),("richText",235),
                         ("suggest",390),("editor",610),("single",880),("search",1060)})
                    await TestDelayed(form,item.Item1,item.Item2,true);
                foreach(string id in new[]{"password","readonly","disabled","send","ariaLocked"})
                    await TestDelayed(form,id,60,false);
                failed+=await FocusChecks.Run(report);
                failed+=await NativeChecks();
            }catch(Exception e){report.Add(e.ToString());failed=90;}
            finally {File.WriteAllLines("browser-fixtures.txt",report);Close();}
        };
    }
    [STAThread]static int Main(){
        ApplicationConfiguration.Initialize();
        using var app=new Fixtures();
        Application.Run(app);return app.failed;
    }
}
