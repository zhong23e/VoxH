using Velopack;
using System.Reflection;

static class Updates {
    // The feed is a release-build property, never read from dictation settings.
    static string Feed=>Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a=>a.Key=="UpdateFeed")?.Value??"";
    public static string LocalFeed=>Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","Updates"));
    public static bool Managed=>File.Exists(Path.Combine(AppContext.BaseDirectory,"sq.version"))&&
        File.Exists(Path.Combine(AppContext.BaseDirectory,"..","Update.exe"));
    internal static bool Trusted(string value)=>Uri.TryCreate(value,UriKind.Absolute,out var address)
        &&address.Scheme=="https"&&address.Host.Length>0&&address.UserInfo==""&&address.Fragment==""&&address.Query=="";
    static int checking;
    public static async Task<string> Check(bool manual,CancellationToken token){
        if(Interlocked.Exchange(ref checking,1)!=0)return "正在检查更新。";
        try{
            if(!Managed)return manual?"当前为开发目录版，使用安装版可自动更新。":null;
            var feed=Feed;
            if(feed==""){
                feed=LocalFeed;
                if(!File.Exists(Path.Combine(feed,"releases.win.json")))return manual?"安装目录的 Updates 文件夹中暂无发布包。":null;
            }else{
                if(!Trusted(feed))return "更新源配置无效，已跳过。";
                if(Local.Current.Mode==RecognitionMode.Offline)return manual?"仅本地模式已暂停联网更新。":null;
            }
            var manager=new UpdateManager(feed);
            if(!manager.IsInstalled)return manual?"当前版本未接入更新通道。":null;
            if(manager.UpdatePendingRestart!=null)return "更新已就绪，下次启动生效。";
            var release=await manager.CheckForUpdatesAsync().WaitAsync(TimeSpan.FromSeconds(15),token);
            if(release==null)return manual?"已是当前通道的最新版本。":null;
            if(Bridge.Check(Bridge.Active)||(!manual&&!Local.Current.AutoUpdate))return null;
            if(Trusted(feed)&&Local.Current.Mode==RecognitionMode.Offline)return null;
            await manager.DownloadUpdatesAsync(release,null,token);
            return "VoxH "+release.TargetFullRelease.Version+" 已就绪，下次启动生效。";
        }finally{Volatile.Write(ref checking,0);}
    }
}

partial class Live {
    CancellationTokenSource updating;
    async void CheckRelease(bool manual){
        if(exiting||session!=null||updating!=null||temporaryLocal)return;
        bool github=!manual&&Local.Current.GitHubUpdates&&Local.Current.Mode!=RecognitionMode.Offline;
        if(!manual&&!github&&(!Updates.Managed||!Local.Current.AutoUpdate))return;
        using var cts=updating=new CancellationTokenSource(TimeSpan.FromMinutes(12));
        try {
            if(!manual)await Task.Delay(8000,cts.Token);
            if(exiting||session!=null)return;
            if(github&&Local.Current.GitHubUpdates&&Local.Current.Mode!=RecognitionMode.Offline){
                try{
                    var found=await GitHubReleases.List(Local.Current.PreviewUpdates,cts.Token);
                    if(!exiting&&session==null&&!cts.IsCancellationRequested&&found.FirstOrDefault() is {} first&&
                        first.Version>GitHubReleases.Current&&!GitHubReleases.Skipped(first.Version)){
                        Tip("VoxH "+first.Version+(Language.English?" is available. Open GitHub releases from the tray.":" 已发布，可从托盘查看 GitHub 版本。"));
                    }
                }catch{}
            }
            if(!manual&&(!Updates.Managed||!Local.Current.AutoUpdate)||exiting||session!=null||cts.IsCancellationRequested)return;
            var message=await Task.Run(()=>Updates.Check(manual,cts.Token),cts.Token);
            if(message!=null&&!exiting&&session==null&&!cts.IsCancellationRequested)Tip(message);
        } catch(OperationCanceledException){}catch{if(manual&&!exiting)Tip("更新检查失败，请检查发布目录或网络。");}
        finally{updating=null;}
    }
}
