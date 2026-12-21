using System.Net.Http;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;

static class LocalEndpoint {
    internal static byte[] Wave(ReadOnlySpan<byte> pcm){
        using var data=new MemoryStream(pcm.Length+44);
        using var w=new BinaryWriter(data);
        w.Write("RIFF"u8);w.Write(pcm.Length+36);w.Write("WAVEfmt "u8);w.Write(16);
        w.Write((short)1);w.Write((short)1);w.Write(16000);w.Write(32000);w.Write((short)2);w.Write((short)16);
        w.Write("data"u8);w.Write(pcm.Length);w.Write(pcm);return data.ToArray();
    }
    internal static async Task<string> Request(HttpClient client,Options o,string key,byte[] wav,CancellationToken ct){
        using var req=new HttpRequestMessage(HttpMethod.Post,Validate(o));
        if(!string.IsNullOrEmpty(key))req.Headers.Authorization=new("Bearer",key);
        var data=new MultipartFormDataContent();req.Content=data;
        var file=new ByteArrayContent(wav);file.Headers.ContentType=new("audio/wav");
        data.Add(file,"file","speech.wav");
        data.Add(new StringContent(o.ServerModel),"model");
        data.Add(new StringContent("json"),"response_format");
        if(o.English())data.Add(new StringContent("en"),"language");
        using var response=await client.SendAsync(req,ct);
        response.EnsureSuccessStatusCode();
        var payload=JsonNode.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        if(payload is not JsonObject obj||obj["text"] is not JsonValue value||
           !value.TryGetValue<string>(out var text)||text.Length>3000)throw new InvalidDataException();
        return text.Trim();
    }
    internal static string Failure(Exception error)=>error switch {
        System.Security.Cryptography.CryptographicException=>"本地服务已变更，请重新填写或移除密钥。",
        HttpRequestException{StatusCode:System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden}=>"本机服务拒绝访问，请检查密钥和权限。",
        HttpRequestException{StatusCode:System.Net.HttpStatusCode.NotFound}=>"未找到本机接口或模型，请检查完整路径和模型名称。",
        HttpRequestException{StatusCode:null}=>"无法连接本机服务，请检查进程、端口和证书。",
        HttpRequestException=>"本机服务拒绝了转写请求，请检查接口和模型配置。",
        OperationCanceledException=>"本机转写超时，请检查模型加载情况。",
        InvalidDataException or System.Text.Json.JsonException or InvalidOperationException=>"本机服务需要返回含有 text 字符串的 JSON。",
        ArgumentException=>"请填写本机转写地址和模型名称。",
        _=>"本地服务识别失败，请检查地址、模型和密钥。"
    };
    const string FileName="local-asr.bin";
    static string PathName=>Path.Combine(Local.Home,FileName);
    public static bool HasKey=>File.Exists(PathName);
    public static Uri Validate(Options o){
        if(o.ServerUrl is not {Length:>0 and <=512}||o.ServerUrl.IndexOfAny(['?','#','@','\\'])>=0||
           o.ServerUrl.Any(c=>char.IsControl(c)||char.IsWhiteSpace(c))||
           !Uri.TryCreate(o.ServerUrl,UriKind.Absolute,out var url)||url.Scheme is not ("http" or "https")||
           url.Host is not ("127.0.0.1" or "localhost" or "[::1]")||url.Port<=0||url.AbsolutePath=="/"||
           string.IsNullOrWhiteSpace(o.ServerModel)||o.ServerModel.Length>160||o.ServerModel.Any(char.IsControl))
            throw new ArgumentException("请填写本机转写地址和模型名称。");
        // Never resolve a hostname through DNS, including a modified hosts file.
        return url.Host=="localhost"?new UriBuilder(url){Host="127.0.0.1"}.Uri:url;
    }
    static byte[] Context(Options o)=>Encoding.UTF8.GetBytes("VoxH/LocalASR/"+Validate(o).AbsoluteUri+"\n"+o.ServerModel);
    public static void Prepare(Options old,Options next,string key,bool remove,Dictionary<string,byte[]> extra){
        if(next.LocalServer||key.Length>0)Validate(next);
        if(key.Length>0){
            if(key.Length>512||key.Any(c=>c<=32||c>=127))throw new ArgumentException("请检查本地密钥。");
            var bytes=Encoding.UTF8.GetBytes(key);
            try{extra[FileName]=ProtectedData.Protect(bytes,Context(next),DataProtectionScope.CurrentUser);}
            finally{CryptographicOperations.ZeroMemory(bytes);}
        }else if(remove)extra[FileName]=null;
        else if(HasKey&&(next.ServerUrl!=old.ServerUrl||next.ServerModel!=old.ServerModel))
            throw new ArgumentException("本地服务已变更，请重新填写或移除密钥。");
    }
    public static string Read(Options o){
        if(!HasKey)return null;
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(PathName),Context(o),DataProtectionScope.CurrentUser);
        try{return Encoding.UTF8.GetString(bytes);}finally{CryptographicOperations.ZeroMemory(bytes);}
    }
}
