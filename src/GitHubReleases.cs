using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Reflection;

// GitHub metadata is untrusted. Derive the download path from a validated version
// and a fixed edition. Never execute a downloaded file or evaluate release notes.
sealed record GitHubBuild(Version Version,bool Preview,string Notes,Dictionary<string,GitHubAsset> Assets);
sealed record GitHubAsset(string File,long Size,string Digest,Uri Url);
static class GitHubReleases {
    const string Repo="zhong23e/VoxH";
    const long MaxSize=600L*1024*1024;
    static readonly Uri Listing=new($"https://api.github.com/repos/{Repo}/releases?per_page=50");
    static readonly HttpClient http=new(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
        Timeout=Timeout.InfiniteTimeSpan,MaxResponseContentBufferSize=4*1024*1024};
    static readonly string SkipFile=Path.Combine(Local.Home,"skip-release.txt");
    public static Version Current=>Version.Parse(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
    public static void Skip(Version version)=>Local.Put(SkipFile,System.Text.Encoding.ASCII.GetBytes(version.ToString()));
    public static bool Skipped(Version version){
        try{return File.Exists(SkipFile)&&File.ReadAllText(SkipFile)==version.ToString();}catch{return false;}
    }
    internal static List<GitHubBuild> Parse(JsonArray entries,bool preview){
        List<GitHubBuild> builds=new();
        foreach(var r in entries){
            if((bool?)r?["draft"]!=false||r["prerelease"] is not JsonValue flag||!flag.TryGetValue<bool>(out var pre)||pre&&!preview)continue;
            string tag=(string)r["tag_name"]??"";
            if(tag.Length<6||tag[0]!='v'||!Version.TryParse(tag[1..],out var v)||v.Build<0||v.Revision>=0||tag!="v"+v||r["assets"] is not JsonArray assets)continue;
            var files=new Dictionary<string,GitHubAsset>();
            foreach(string edition in new[]{"Setup.exe","win-x64.zip","Lite-win-x64.zip"}){
                var file="VoxH-"+v+"-"+edition;
                var url=new Uri($"https://github.com/{Repo}/releases/download/{tag}/{file}");
                var a=assets.FirstOrDefault(n=>(string)n?["name"]==file);
                if(a==null||(string)a["state"]!="uploaded"||(string)a["browser_download_url"]!=url.AbsoluteUri||
                   (long?)a["size"] is not (>0 and <=MaxSize))continue;
                string digest=(string)a["digest"]??"";
                if(digest.Length!=71||!digest.StartsWith("sha256:",StringComparison.Ordinal)||!digest[7..].All(char.IsAsciiHexDigit))continue;
                files.Add(edition,new(file,(long)a["size"],digest[7..],url));
            }
            if(files.Count>0)builds.Add(new(v,pre,(string)r["body"]??"",files));
        }
        return builds.OrderByDescending(b=>b.Version).ToList();
    }
    static HttpRequestMessage Request(Uri url){
        var request=new HttpRequestMessage(HttpMethod.Get,url);
        request.Headers.UserAgent.ParseAdd("VoxH/"+Current);
        return request;
    }
    public static async Task<List<GitHubBuild>> List(bool preview,CancellationToken token){
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(20000);
        using var request=Request(Listing);
        using var response=await http.SendAsync(request,deadline.Token);
        response.EnsureSuccessStatusCode();
        return Parse(JsonNode.Parse(await response.Content.ReadAsStringAsync(deadline.Token)).AsArray(),preview);
    }
    internal static bool Allowed(Uri url)=>url.IsAbsoluteUri&&url.Scheme=="https"&&url.IsDefaultPort&&url.UserInfo==""&&
        url.Host is "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com";
    public static async Task Save(GitHubAsset asset,string output,IProgress<int> progress,CancellationToken token){
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromMinutes(12));
        var ct=limit.Token;
        var url=asset.Url;
        for(int hop=0;hop<4;hop++){
            if(!Allowed(url))throw new InvalidDataException();
            using var request=Request(url);
            using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308){
                if(response.Headers.Location==null)throw new InvalidDataException();
                url=new Uri(url,response.Headers.Location);continue;
            }
            response.EnsureSuccessStatusCode();
            await using var stream=await response.Content.ReadAsStreamAsync(ct);
            await VerifyToFile(stream,asset,output,progress,ct);
            return;
        }
        throw new InvalidDataException();
    }
    internal static async Task VerifyToFile(Stream input,GitHubAsset asset,string output,IProgress<int> progress,CancellationToken ct){
        string temp=output+"."+Guid.NewGuid().ToString("N")+".partial";
        bool created=false;
        try{
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true)){
                created=true;
                byte[] buf=new byte[81920];long total=0;int last=-1;
                while(true){
                    int n=await input.ReadAsync(buf,ct);
                    if(n==0)break;
                    total+=n;
                    if(total>asset.Size||total>MaxSize)throw new InvalidDataException();
                    await fs.WriteAsync(buf.AsMemory(0,n),ct);
                    hash.AppendData(buf,0,n);
                    int p=(int)(total*100/asset.Size);
                    if(p!=last){last=p;progress?.Report(p);}
                }
                if(total!=asset.Size||!Convert.ToHexString(hash.GetHashAndReset()).Equals(asset.Digest,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temp,output,false);
        }finally{if(created&&File.Exists(temp))File.Delete(temp);}
    }
}
