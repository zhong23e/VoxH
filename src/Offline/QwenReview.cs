using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

// Local-only second pass. The engine's kill-on-close job owns both this worker
// and its child. A failure here must never interrupt the streaming recognizer.
sealed class QwenServer : IDisposable {
 internal const string Model="Qwen3-ASR-1.7B-Q8_0.gguf";
 readonly string home=Path.Combine(AppContext.BaseDirectory,"Qwen");
 readonly Process child=new();
 readonly HttpClient http=new(new SocketsHttpHandler{UseProxy=false,UseCookies=false,AllowAutoRedirect=false}){
  MaxResponseContentBufferSize=16384, Timeout=TimeSpan.FromSeconds(3)
 };
 readonly CancellationTokenSource stop=new();
 readonly TaskCompletionSource<Uri> listening=new(TaskCreationOptions.RunContinuationsAsynchronously);
 readonly Task<bool> ready;
 readonly object gate=new();
 readonly Timer idle;
 bool disposed,started;
 long lastWords=Environment.TickCount64;
 public bool Expired {get; private set;}
 public QwenServer(){
  // Also release if the input pipe stalls (there would be no silence frames).
  idle=new Timer(_=>CheckIdle(),null,3000,Timeout.Infinite);
  ready=Task.Run(Start);
 }
 public void OnWords(){Interlocked.Exchange(ref lastWords,Environment.TickCount64);}
 void CheckIdle(){
  lock(gate){
   if(disposed)return;
   long left=3000-(Environment.TickCount64-Interlocked.Read(ref lastWords));
   if(left>0){idle.Change((int)left,Timeout.Infinite);return;}
   Expired=true;
   Dispose();
  }
 }
 internal static bool Installed(){
  string folder=Path.Combine(AppContext.BaseDirectory,"Qwen");
  return File.Exists(Path.Combine(folder,"runtime","llama-server.exe"))&&
     File.Exists(Path.Combine(folder,Model))&&File.Exists(Path.Combine(folder,"mmproj-"+Model))&&
     !File.Exists(Path.Combine(folder,"disabled"));
 }
 async Task<bool> Start(){
  try{
   var token=stop.Token;
   string key=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
   var info=new ProcessStartInfo(Path.Combine(home,"runtime","llama-server.exe")){
    WorkingDirectory=home,UseShellExecute=false,CreateNoWindow=true,
    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
   };
   foreach(string name in info.Environment.Keys.ToArray())
    if(name.StartsWith("LLAMA_",StringComparison.OrdinalIgnoreCase)||name.StartsWith("GGML_",StringComparison.OrdinalIgnoreCase))
     info.Environment.Remove(name);
   info.Environment["LLAMA_API_KEY"]=key;
   foreach(var arg in new[]{"-m",Model,"--mmproj","mmproj-"+Model,"--host","127.0.0.1","--port","0",
     "--device","CUDA0","-ngl","99","--fit","off","--load-mode","none","--no-ui","--no-slots","--offline","--no-warmup",
     "-c","1024","-np","1","-b","512","-ub","512","-t","3","--threads-http","2",
     "--temp","0","-n","160","--no-cache-prompt","--cache-ram","0"})info.ArgumentList.Add(arg);
   lock(gate){
    if(disposed)return false;
    child.StartInfo=info;
    child.ErrorDataReceived+=(_,e)=>{
     if(e.Data==null){listening.TrySetCanceled();return;}
     if(!e.Data.Contains("listening"))return;
     var match=Regex.Match(e.Data,@"(?:localhost|127\.0\.0\.1):(\d{1,5})");
     if(match.Success&&ushort.TryParse(match.Groups[1].Value,out ushort port)&&port>0)
      listening.TrySetResult(new Uri($"http://127.0.0.1:{port}/"));
    };
    if(!child.Start())return false;
    started=true;
    child.BeginErrorReadLine();
    child.BeginOutputReadLine();
   }
   http.BaseAddress=await listening.Task.WaitAsync(TimeSpan.FromSeconds(12),token);
   http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",key);
   for(int i=0;i<60;i++){
    if(child.HasExited)return false;
    using var response=await http.GetAsync("health",token);
    if(response.IsSuccessStatusCode){Trace("gpu-ready");return true;}
    if(response.StatusCode!=HttpStatusCode.ServiceUnavailable)return false;
    await Task.Delay(80,token);
   }
  }catch(Exception ex){Trace(ex.GetType().Name);}
  Trace("unavailable");
  return false;
 }
 public bool Ready=>!Expired&&ready.IsCompletedSuccessfully&&ready.Result;
 public bool Failed=>ready.IsCompletedSuccessfully&&!ready.Result;
 public async Task<string> Review(byte[] pcm){
  try{
   if(!await ready||child.HasExited)return "";
   var timer=Stopwatch.StartNew();
   using var body=new MultipartFormDataContent();
   using var mem=new MemoryStream(pcm.Length+44);
   using(var w=new BinaryWriter(mem,Encoding.UTF8,true)){
    w.Write("RIFF"u8);w.Write(36+pcm.Length);w.Write("WAVEfmt "u8);w.Write(16);
    w.Write((short)1);w.Write((short)1);w.Write(16000);w.Write(32000);w.Write((short)2);w.Write((short)16);
    w.Write("data"u8);w.Write(pcm.Length);w.Write(pcm);
   }
   var file=new ByteArrayContent(mem.GetBuffer(),0,(int)mem.Length);
   file.Headers.ContentType=new("audio/wav");
   body.Add(file,"file","speech.wav");
   body.Add(new StringContent("local"),"model");
   body.Add(new StringContent("json"),"response_format");
   body.Add(new StringContent("0"),"temperature");
   using var response=await http.PostAsync("v1/audio/transcriptions",body,stop.Token);
   response.EnsureSuccessStatusCode();
   using var doc=JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(stop.Token));
   string text=doc.RootElement.GetProperty("text").GetString()??"";
   Trace("review-ms "+timer.ElapsedMilliseconds);
   int tag=text.IndexOf("<asr_text>",StringComparison.Ordinal);
   return (tag<0?text:text[(tag+10)..]).Trim();
  }catch{Trace("review-unavailable");return "";}
  finally{Array.Clear(pcm);}
 }
 internal static void Trace(string message){
  if(Environment.GetEnvironmentVariable("VOXH_GPU_TEST")=="1")Console.Error.WriteLine(message);
 }
 public void Dispose(){
  lock(gate){
   if(disposed)return;
   disposed=true;
   idle.Dispose();
   stop.Cancel();
   try{if(started&&!child.HasExited)child.Kill();}catch{}
   child.Dispose();http.Dispose();stop.Dispose();
  }
 }
}

// Frames are 20 ms. Keep at most one utterance in RAM. Only run the
// second pass after speech, never poll the GPU for each silence frame.
sealed class QwenReview(bool appendOnly,Action<string> report=null):IDisposable {
 // The streaming decoder forces an endpoint at 24 s. Keep a second of
 // headroom for endpoint detection instead of abandoning every 16–24 s turn.
 const int Limit=25*32000;
 readonly byte[] audio=new byte[Limit];
 int length,voiced,quiet,first,last,submitted;
 double floor=55;
 bool overflow,failed,awaitWords,announced;
 int noWords;
 QwenServer server;
 Task<string> reply;
 public void Prime(){
  if(failed||server!=null||overflow||awaitWords)return;
  server=new QwenServer();
  QwenServer.Trace("started");
  report?.Invoke("start");
 }
 public void OnWords(){
  noWords=0;awaitWords=false;
  server?.OnWords();
 }
 public void Observe(ReadOnlySpan<short> frame, bool hasWords){
  if(failed)return;
  // Background noise must not keep the GPU resident or repeatedly reload it.
  // Only a changed partial counts as progress. The previous nonempty text
  // may remain visible for many seconds in noise without new recognition.
  if(server!=null&&(server.Expired||++noWords>=150)){Release();awaitWords=true;}
  if(!announced&&server?.Ready==true){announced=true;report?.Invoke("ready");}
  int bytes=frame.Length*2;
  if(!overflow&&length+bytes>Limit){
   overflow=true;
   Release();
   report?.Invoke("skipped");QwenServer.Trace("skipped-long");
  }
  if(!overflow){
   System.Runtime.InteropServices.MemoryMarshal.AsBytes(frame).CopyTo(audio.AsSpan(length));
   length+=bytes;
  }
  double sum=0;
  foreach(short value in frame)sum+=(double)value*value;
  double rms=Math.Sqrt(sum/Math.Max(1,frame.Length));
  bool speech=rms>=Math.Max(180,2.1*floor);
  floor+=(Math.Min(1200,rms)-floor)*(rms<floor?.1:.003);
  if(speech){
   if(first==0)first=length;
   last=length;
   quiet=0;
   if(++voiced>=4&&!overflow&&!awaitWords)Prime();
  }else{
   if(quiet<1000)quiet++;
   if(!hasWords&&voiced<4&&quiet>15)voiced=0;
   if(quiet>=150){
    Release();
    if(!hasWords){Reset();awaitWords=false;}
   }else if(quiet>=12&&hasWords)Submit();
  }
  if(server?.Failed==true&&!server.Expired){failed=true;report?.Invoke("skipped");Release();}
 }
 void Submit(){
  if(server?.Ready!=true||overflow||voiced<8||last==submitted||reply is {IsCompleted:false})return;
  int start=Math.Max(0,first-9600);
  submitted=last;
  reply=server.Review(audio[start..Math.Min(length,last+6400)]);
 }
 static string Fold(string x)=>string.Concat(x.Where(char.IsLetterOrDigit)).ToLowerInvariant();
 int shownAt;
 // For a clear pause, let a completed second pass fill a short missing
 // suffix without waiting for the next 480 ms streaming decoder boundary.
 // Never wait here, start a GPU job, or use the result after another word.
 public bool ShowingTail=>shownAt!=0&&shownAt==last;
 internal string CompletedTail(string partial){
  if(appendOnly||quiet<30||ShowingTail||overflow||partial.Length<2||
     submitted!=last||reply is not {IsCompletedSuccessfully:true})return null;
  var text=reply.Result;
  if(!Accept(partial,text,"",partial))return null;
  var a=Fold(partial);var b=Fold(text);
  if(!CanShowTail(a,b))return null;
  shownAt=last;
  return text;
 }
 internal static bool CanShowTail(string a,string b)=>a.Length>=2&&b.Length>a.Length&&b.Length-a.Length<=3&&
     b.StartsWith(a,StringComparison.Ordinal)&&b.Skip(a.Length).All(c=>c is >= '\u4e00' and <= '\u9fff');
 public string End(string cpu,string published,bool closing){
  try{
   if(cpu.Length<2||overflow||server==null)return cpu;
   // An explicit stop should never start another GPU request or delay a
   // short CPU-only utterance. A matching finished result can still be used.
   if(!closing)Submit();
   if(reply==null||submitted!=last||!reply.Wait(closing?0:260)){
    if(reply is {IsCompleted:false})Release();
    report?.Invoke(closing?"skipped":"timeout");
    QwenServer.Trace(closing?"skipped-stop":"deadline");
    return cpu;
   }
   string text=reply.Result;
   if(!Accept(cpu,text,appendOnly?published:"",published,!appendOnly)){
    report?.Invoke("rejected");QwenServer.Trace("cpu");return cpu;
   }
   report?.Invoke("accepted");QwenServer.Trace("accepted");
   return text;
  }catch{report?.Invoke("rejected");return cpu;}
  finally{Reset();}
 }
 // Never invent a sentence from silence or replace a divergent transcript.
 // For append-only editors, even a single changed character in the published
 // prefix disqualifies a second pass.
 internal static bool Accept(string cpu,string text,string prefix,string prior="",bool canRevise=true){
  if(text.Length is <2 or >180||cpu.Length>180||text.Any(char.IsControl)||
     text.Contains('<')||text.Contains('>')||!text.StartsWith(prefix,StringComparison.Ordinal))return false;
  string a=Fold(cpu),b=Fold(text);
  if(a.Length<2||b.Length<2)return false;
  // Don't let a clipped review audio window eat a confirmed last word.
  if(a.Length>b.Length&&a.StartsWith(b,StringComparison.Ordinal)&&Fold(prior)==a)return false;
  if(canRevise&&prefix.Length==0&&MandarinMatch.AnchoredAcronym(a,b))return true;
  // A long sentence must not give an unrelated acronym enough edit budget
  // to replace Chinese text. Keep the separate rule for anchored file types.
  if(a.All(c=>c is >= '\u4e00' and <= '\u9fff')&&b.Count(char.IsAsciiLetter) is >=2 and <=4&&
     !text.Any(char.IsAsciiLetterLower))return false;
  if(Math.Abs(a.Length-b.Length)>Math.Max(1,a.Length/5))return false;
  Span<int> dist=stackalloc int[b.Length+1];
  for(int j=0;j<=b.Length;j++)dist[j]=j;
  for(int i=1;i<=a.Length;i++){
   int prev=dist[0];dist[0]=i;
   for(int j=1;j<=b.Length;j++){
    int old=dist[j];
    dist[j]=Math.Min(Math.Min(dist[j-1],old)+1,prev+(a[i-1]==b[j-1]?0:1));
    prev=old;
   }
  }
  return dist[b.Length]<=Math.Min(10,a.Length/3)||
      canRevise&&prefix.Length==0&&dist[b.Length]<=3&&MandarinMatch.SoundAlike(a,b);
 }
 void Reset(){
  Array.Clear(audio,0,length);
  length=first=last=voiced=submitted=shownAt=0;overflow=false;
  if(reply?.IsCompleted==true)reply=null;
 }
 public void NextTurn(){
  // A pending request owns its own PCM copy. Forget its result even when
  // still running, but keep the server and its idle deadline across Enter.
  reply=null;
  Reset();
  quiet=0;floor=55;
 }
 public void Release(){
  if(server!=null){server.Dispose();server=null;report?.Invoke("released");QwenServer.Trace("released");}
  reply=null;submitted=noWords=0;announced=false;
 }
 public void Dispose(){Release();Reset();}
}
