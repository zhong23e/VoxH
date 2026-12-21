using System.Net.WebSockets;
using System.Net.Http;
static class ServiceSpec {
    internal static Uri Endpoint(Options o)=>o.Provider switch{
        CloudVendor.Qwen=>new("wss://cn-beijing.maas.qianwenaiapi.com/api-ws/v1/inference"),
        CloudVendor.Custom when o.ValidEndpoint()=>new(o.CustomUrl+(o.CustomProtocol==2?"":
            "?model="+Uri.EscapeDataString(o.CustomModel)+"&language="+(o.English()?"en":"multi")+"&encoding=linear16&sample_rate=16000&channels=1&interim_results=true&punctuate=true&endpointing="+o.Silence)),
        CloudVendor.Custom=>throw new InvalidDataException("请检查自定义服务的 WSS 地址、协议和模型。"),
        CloudVendor.Doubao=>new("wss://openspeech.bytedance.com/api/v3/sauc/bigmodel_async"),
        CloudVendor.Deepgram=>new("wss://api.deepgram.com/v1/listen?model=nova-3&language="+(o.English()?"en":"multi&language_hint=zh-CN&language_hint=en")+"&encoding=linear16&sample_rate=16000&channels=1&interim_results=true&punctuate=true&endpointing="+o.Silence),
        _=>throw new ArgumentOutOfRangeException()
    };
    internal static Dictionary<string,string> Headers(CloudVendor vendor,string key,Options config=null)=>vendor switch{
        CloudVendor.Custom when config?.ValidEndpoint()==true=>config.CustomProtocol==2?
            new(){["X-Api-Key"]=key,["X-Api-Resource-Id"]=config.CustomModel,["X-Api-Request-Id"]=Guid.NewGuid().ToString(),["X-Api-Sequence"]="-1"}:
            new(){["Authorization"]=(config.CustomProtocol==1?"Bearer ":"Token ")+key},
        CloudVendor.Qwen=>new(){["Authorization"]="Bearer "+key},
        CloudVendor.Doubao=>new(){["X-Api-Key"]=key,["X-Api-Resource-Id"]="volc.seedasr.sauc.duration",
            ["X-Api-Request-Id"]=Guid.NewGuid().ToString(),["X-Api-Sequence"]="-1"},
        CloudVendor.Deepgram=>new(){["Authorization"]="Token "+key},
        _=>throw new ArgumentOutOfRangeException()
    };

    public static async Task<string> Probe(Options o,string key,CancellationToken stop) {
        if(!Local.ValidKey(key))return "请先填写有效密钥。";
        using var socket=new ClientWebSocket();
        using var pool=new HttpMessageInvoker(new SocketsHttpHandler{UseCookies=false,AllowAutoRedirect=false});
        socket.Options.CollectHttpResponseDetails=true;
        foreach(var pair in Headers(o.Provider,key,o))socket.Options.SetRequestHeader(pair.Key,pair.Value);
        var watch=System.Diagnostics.Stopwatch.StartNew();
        using var cts=CancellationTokenSource.CreateLinkedTokenSource(stop);
        cts.CancelAfter(8000);
        try{
            await socket.ConnectAsync(Endpoint(o),pool,cts.Token);
            return $"握手成功 · {watch.ElapsedMilliseconds} ms。未发送音频，模型权限和余额需实际听写验证。";
        } catch(OperationCanceledException){return "连接超时或已取消。";}
        catch{return (int?)socket.HttpStatusCode switch{401 or 403=>"平台拒绝鉴权，请核对密钥和权限。",429=>"请求过于频繁，请稍后再试。",_=>"握手失败，请检查网络、证书与服务地址。"};}
        finally{socket.Abort();}
    }
}
