using System.Net.Http;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;

sealed class ApiBacklog : IOException {}

static class LocalEndpoint {
    // Notify the recorder only after the entire multipart body has been handed
    // to the transport. A response can arrive much later than the upload.
    sealed class Upload(Action uploaded):MultipartFormDataContent {
        protected override async Task SerializeToStreamAsync(Stream stream,System.Net.TransportContext context,CancellationToken ct){
            await base.SerializeToStreamAsync(stream,context,ct);
            uploaded();
        }
    }
    internal static byte[] Wave(ReadOnlySpan<byte> pcm){
        using var data=new MemoryStream(pcm.Length+44);
        using var w=new BinaryWriter(data);
        w.Write("RIFF"u8);w.Write(pcm.Length+36);w.Write("WAVEfmt "u8);w.Write(16);
        w.Write((short)1);w.Write((short)1);w.Write(16000);w.Write(32000);w.Write((short)2);w.Write((short)16);
        w.Write("data"u8);w.Write(pcm.Length);w.Write(pcm);return data.ToArray();
    }
    internal static async Task<string> Request(HttpClient client,Options o,string key,byte[] wav,CancellationToken ct,Action uploaded=null){
        ct.ThrowIfCancellationRequested();
        using var req=new HttpRequestMessage(HttpMethod.Post,Validate(o));
        if(!string.IsNullOrEmpty(key)){
            CheckKey(o,key);
            req.Headers.Authorization=new("Bearer",key);
        }
        var data=uploaded==null?new MultipartFormDataContent():new Upload(uploaded);req.Content=data;
        var file=new ByteArrayContent(wav);file.Headers.ContentType=new("audio/wav");
        data.Add(file,"file","speech.wav");
        data.Add(new StringContent(Model(o)),"model");
        data.Add(new StringContent("json"),"response_format");
        if(o.English())data.Add(new StringContent("en"),"language");
        using var response=await client.SendAsync(req,ct);
        response.EnsureSuccessStatusCode();
        var payload=JsonNode.Parse(await response.Content.ReadAsByteArrayAsync(ct));
        if(payload is not JsonObject obj||obj["text"] is not JsonValue value||
           !value.TryGetValue<string>(out var text)||text.Length>3000)throw new InvalidDataException();
        return text.Trim();
    }
    internal static string Failure(Exception error,bool api=false)=>api?error switch {
        ApiBacklog=>"公网 API 处理积压，已停止听写并保留已写入的文字。",
        CryptographicException=>"公网地址或模型已变更，请重新填写或移除 API Key。",
        HttpRequestException{StatusCode:System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden}=>"公网 API 拒绝访问，请检查 API Key 和权限。",
        HttpRequestException{StatusCode:System.Net.HttpStatusCode.TooManyRequests}=>"公网 API 限流或额度不足。",
        HttpRequestException{StatusCode:null}=>"无法连接公网 API，请检查网络、地址和证书。",
        OperationCanceledException or TimeoutException or HttpRequestException{StatusCode:System.Net.HttpStatusCode.RequestTimeout or System.Net.HttpStatusCode.GatewayTimeout}=>"公网 API 请求超时。",
        ArgumentException e=>e.Message,
        HttpRequestException=>"公网 API 拒绝转写，请检查端点、模型和额度。",
        _=>"请使用兼容音频转写的 API，返回 JSON 的 text 字段。"
    }:error switch {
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
    static string FileName(Options o)=>o.PublicApi()?"api-asr.bin":"local-asr.bin";
    static string PathName(Options o)=>Path.Combine(Local.Home,FileName(o));
    public static bool HasKeyFor(Options o)=>File.Exists(PathName(o));
    static string Model(Options o)=>o.PublicApi()?o.ApiModel:o.ServerModel;
    public static Uri Validate(Options o){
        bool api=o.PublicApi();
        var address=api?o.ApiUrl:o.ServerUrl;
        if(address is not {Length:>0 and <=512}||address.IndexOfAny(['?','#','@','\\','|'])>=0||
           address.Any(c=>char.IsControl(c)||char.IsWhiteSpace(c))||
           !Uri.TryCreate(address,UriKind.Absolute,out var url)||url.Scheme is not ("http" or "https")||
           url.Host.Length==0||url.UserInfo.Length!=0||url.Port<=0||
           (api ? url.Scheme!="https"||!url.IsWellFormedOriginalString() :
            url.Host is not ("127.0.0.1" or "localhost" or "[::1]")||url.AbsolutePath=="/")||
           string.IsNullOrWhiteSpace(Model(o))||Model(o).Length>160||Model(o).Any(char.IsControl))
            throw new ArgumentException(api?"请填写 HTTPS 地址和模型名称，地址不能含密钥、参数或片段。":"请填写本机转写地址和模型名称。");
        if(api){
            var path=url.AbsolutePath.TrimEnd('/');
            if(path==""||path.EndsWith("/v1",StringComparison.OrdinalIgnoreCase))
                return new Uri(url.GetLeftPart(UriPartial.Authority)+(path==""?"/v1":path)+"/audio/transcriptions");
            return url;
        }
        return url.Host=="localhost"?new UriBuilder(url){Host="127.0.0.1"}.Uri:url;
    }
    static byte[] Context(Options o)=>Encoding.UTF8.GetBytes((o.PublicApi()?"VoxH/PublicASR/":"VoxH/LocalASR/")+Validate(o).AbsoluteUri+"\n"+Model(o));
    static void CheckKey(Options o,string key){
        if(key.Length>512||key.Any(c=>c<=32||c>=127))throw new ArgumentException(o.PublicApi()?"请检查 API Key 格式。":"请检查本地密钥。");
    }
    public static void Prepare(Options old,Options next,string key,bool remove,Dictionary<string,byte[]> extra){
        bool api=next.PublicApi();
        if(api||next.LocalServer||key.Length>0)Validate(next);
        if(key.Length>0){
            CheckKey(next,key);
            var bytes=Encoding.UTF8.GetBytes(key);
            try{extra[FileName(next)]=ProtectedData.Protect(bytes,Context(next),DataProtectionScope.CurrentUser);}
            finally{CryptographicOperations.ZeroMemory(bytes);}
        }else if(remove)extra[FileName(next)]=null;
        else if(HasKeyFor(next)&&(api?next.ApiUrl!=old.ApiUrl||next.ApiModel!=old.ApiModel:
                 next.ServerUrl!=old.ServerUrl||next.ServerModel!=old.ServerModel))
            throw new ArgumentException(api?"公网地址或模型已变更，请重新填写或移除 API Key。":"本地服务已变更，请重新填写或移除密钥。");
    }
    public static string Read(Options o){
        if(!HasKeyFor(o))return null;
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(PathName(o)),Context(o),DataProtectionScope.CurrentUser);
        try{return Encoding.UTF8.GetString(bytes);}finally{CryptographicOperations.ZeroMemory(bytes);}
    }
}
