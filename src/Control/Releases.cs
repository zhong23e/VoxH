using System.Text.Json.Nodes;
sealed partial class WebSettingsForm {
    List<GitHubBuild> releases=[];
    CancellationTokenSource download;
    int revision;
    bool OnlineAllowed=>!renderMode&&initial.Mode!=RecognitionMode.Offline&&!Bridge.Check(Bridge.Active);
    internal void ShowDownloads(){
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        Activate();Post(new{type="openUpdates"});
    }
    async void FindReleases(bool preview){
        var rev=++revision;
        releases=[];
        try{
            if(!OnlineAllowed)throw new InvalidOperationException();
            var found=await GitHubReleases.List(preview,closed.Token);
            if(rev!=revision||IsDisposed)return;
            if(!OnlineAllowed)throw new InvalidOperationException();
            releases=found;
            Post(new{type="availableVersions",list=found.Select(r=>new{version=r.Version.ToString(),preview=r.Preview,
                newer=r.Version>GitHubReleases.Current,notes=r.Notes[..Math.Min(12000,r.Notes.Length)],files=r.Assets.Keys.ToArray(),skipped=GitHubReleases.Skipped(r.Version)}).ToArray()});
        }catch{if(!IsDisposed&&rev==revision)Post(new{type="availableVersions",error=true});}
    }
    async void DownloadRelease(JsonNode msg){
        if(download!=null)return;
        bool ok=false;using var cts=download=CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
        try{
            if(!OnlineAllowed)throw new InvalidOperationException();
            var version=releases.Single(r=>r.Version.ToString()==(string)msg["version"]);
            if((string)msg["type"]=="skipVersion"){
                GitHubReleases.Skip(version.Version);Post(new{type="releaseSkipped"});return;
            }
            var asset=version.Assets[(string)msg["edition"]];
            using var dialog=new SaveFileDialog{FileName=asset.File,Filter=asset.File.EndsWith(".exe")?"Windows|*.exe":"ZIP|*.zip",RestoreDirectory=true};
            if(dialog.ShowDialog(this)!=DialogResult.OK){Post(new{type="releaseSaved",cancelled=true});return;}
            if(File.Exists(dialog.FileName)||!Path.GetFileName(dialog.FileName).Equals(asset.File,StringComparison.OrdinalIgnoreCase)){
                Post(new{type="releaseSaved",conflict=true});return;
            }
            if(!OnlineAllowed)throw new InvalidOperationException();
            var progress=new Progress<int>(value=>{if(!IsDisposed&&download==cts)Post(new{type="releaseProgress",value});});
            await GitHubReleases.Save(asset,dialog.FileName,progress,cts.Token);
            ok=true;
        }catch{ok=false;}
        finally{download=null;}
        if(!IsDisposed)Post(new{type="releaseSaved",ok,cancelled=cts.IsCancellationRequested});
    }
}
