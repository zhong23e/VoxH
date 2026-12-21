using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Win32.SafeHandles;

sealed class LocalFailure(string text):Exception(text);

// x64 JOBOBJECT_EXTENDED_LIMIT_INFORMATION. The process is armed only after
// successful assignment. Closing the job (including a parent crash) ends inference.
sealed class ModelJob:IDisposable {
 [StructLayout(LayoutKind.Explicit,Size=144)]
 struct Limits{[FieldOffset(16)]public uint flags;}
 [DllImport("kernel32")]static extern SafeFileHandle CreateJobObjectW(nint attributes,nint name);
 [DllImport("kernel32")]static extern bool SetInformationJobObject(SafeFileHandle job,int kind,ref Limits info,int bytes);
 [DllImport("kernel32")]static extern bool AssignProcessToJobObject(SafeFileHandle job,nint child);
 readonly SafeFileHandle handle=CreateJobObjectW(0,0);
 public void Attach(Process p){
  var limits=new Limits{flags=0x2000};
  if(handle.IsInvalid||!SetInformationJobObject(handle,9,ref limits,144)||!AssignProcessToJobObject(handle,p.Handle))
   throw new LocalFailure("无法为离线模型建立独立进程，已停止听写。");
 }
 public void Dispose()=>handle.Dispose();
}

// The cloud reader alone owns this 10 s ring. Retain consumed bytes even if send
// failed halfway. The channel still holds the frames not yet consumed by the sender.
sealed class RecoveryAudio:IDisposable {
 internal const int Limit=320000;
 readonly byte[] ring=new byte[Limit];
 long end;
 public long DurationMs=>Volatile.Read(ref end)/32;
 public long ConfirmedMs {get;private set;}
 public string Confirmed {get;private set;}="";
 public string Latest {get;private set;}="";
 string prefix="";
 public void NextPart(string text){
  Array.Clear(ring);end=ConfirmedMs=0;Latest=Confirmed=prefix=text;
 }
 public void Push(ReadOnlySpan<byte> b){
  if(b.Length>Limit)throw new ArgumentException();
  int pos=(int)(end%Limit),first=Math.Min(b.Length,Limit-pos);
  b[..first].CopyTo(ring.AsSpan(pos));b[first..].CopyTo(ring);
  Volatile.Write(ref end,end+b.Length);
 }
 public void Note(JsonNode sentence,string text){
  if(text==null||sentence==null)return;
  Latest=text=Session.AppendPart(prefix,text);
  if(sentence["sentence_end"]?.GetValue<bool>()==true&&sentence["end_time"] is JsonValue t&&
     long.TryParse(t.ToString(),out long ms)&&ms>ConfirmedMs&&ms<=DurationMs){
   ConfirmedMs=ms;Confirmed=text;
  }
 }
 public byte[] Remaining(){
  long start=Math.Max(ConfirmedMs*32,end-Limit);
  var result=new byte[(int)(end-start)];
  int pos=(int)(start%Limit),first=Math.Min(result.Length,Limit-pos);
  ring.AsSpan(pos,first).CopyTo(result);ring.AsSpan(0,result.Length-first).CopyTo(result.AsSpan(first));
  return result;
 }
 static string Fold(string s)=>new(s.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
 static string Join(string a,string b)=>a.Length>0&&b.Length>0&&char.IsAsciiLetterOrDigit(a[^1])&&char.IsAsciiLetterOrDigit(b[0])?a+" "+b:a+b;
 // Replayed text is append-only across the handover. Wait for a recognizable
 // overlap before exposing it, so an early partial never erases the existing tail.
 public string Merge(string text,bool caughtUp){
  if(Latest.Length==0||Latest==Confirmed)return Join(Latest,text);
  string active=Latest.StartsWith(Confirmed,StringComparison.Ordinal)?Latest[Confirmed.Length..]:Latest;
  string a=Fold(active.Length>240?active[^240..]:active),b=Fold(text.Length>320?text[..320]:text);
  if(!caughtUp&&b.Length<a.Length)return null;
  int skip=0;
  for(int n=Math.Min(a.Length,b.Length);n>=1;n--)
   if(a.AsSpan(a.Length-n).SequenceEqual(b.AsSpan(0,n))&&(n>=2||a.Length==1)){skip=n;break;}
  if(skip==0){
   if(!caughtUp)return null;
   // Exact suffix may differ by a homophone or tokenization. Anchor to a short
   // common interior run, leaving the preceding cloud text unchanged.
   for(int n=Math.Min(10,a.Length);n>=2&&skip==0;n--){
    for(int tail=0;tail<=Math.Min(6,a.Length-n);tail++){
     int match=b.IndexOf(a.Substring(a.Length-tail-n,n),StringComparison.Ordinal);
     if(match>=0&&match<120){skip=match+n;break;}
    }
   }
   // The replay already begins at ConfirmedMs (or the ring boundary).
   // No shared anchor: preserve the text instead of guessing by character count.
  }
  int i=0;
  while(i<text.Length&&skip>0)if(char.IsLetterOrDigit(text[i++]))skip--;
  if(i>0)while(i<text.Length&&(char.IsWhiteSpace(text[i])||Latest.EndsWith(text[i])&&char.IsPunctuation(text[i])))i++;
  return Join(Latest,text[i..]);
 }
 public void Dispose()=>Array.Clear(ring);
}

static class LocalRecognition {
 public static async Task Run(Session session,ChannelReader<byte[]> input,RecoveryAudio replay,Action<string,int,bool> emit){
  var ct=session.cancel.Token;
  ct.ThrowIfCancellationRequested();
  if(!Local.Available())throw new LocalFailure("离线模型缺失，请检查程序目录下的 Offline 文件夹。");
  using var job=new ModelJob();
  using var proc=new Process{StartInfo=new(Local.Worker,$"Balanced {session.cfg.Silence}"){
   UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
   StandardOutputEncoding=Encoding.UTF8,WorkingDirectory=Local.OfflineDir
  }};
  session.offline=true;
  var memory=replay?.Remaining()??Array.Empty<byte>();
  var textState=new StreamText(session.cfg){Command=session.Command};
  using var halt=CancellationTokenSource.CreateLinkedTokenSource(ct);
  var token=halt.Token;
  bool started=false;
  Task tx=null;
  try{
   if(!proc.Start())throw new IOException();
   started=true;
   session.workerId=proc.Id;
   job.Attach(proc);
   using var kill=token.Register(job.Dispose);
   // Closing capture ends inference immediately, including during model load.
   using var end=session.mic.Token.Register(halt.Cancel);
   halt.CancelAfter(6000);
   var stdin=proc.StandardInput.BaseStream;
   token.ThrowIfCancellationRequested();
   stdin.WriteByte(0x33);stdin.Flush();
   async Task Pump(){
    try{
     if(memory.Length>0)await stdin.WriteAsync(memory,token);
     await foreach(var chunk in input.ReadAllAsync(token)){
      token.ThrowIfCancellationRequested();
      await stdin.WriteAsync(chunk,token);
     }
    }finally{stdin.Close();}
   }
   tx=Task.Run(Pump);
   var stdout=proc.StandardOutput;
   bool done=false;
   while(await stdout.ReadLineAsync(token) is {} line){
    if(line=="ready"){
     halt.CancelAfter(Timeout.Infinite);
     Volatile.Write(ref session.localReady,Math.Max(1,session.clock.ElapsedMilliseconds));
     continue;
    }
    if(line=="done"){done=true;break;}
    var sentence=JsonNode.Parse(line);
    var raw=(string)sentence["text"]??"";
    sentence["text"]=System.Text.RegularExpressions.Regex.Replace(raw,@"(?<=[，。？！、：；]) +(?=[\u4e00-\u9fff])","");
    var local=textState.Update(sentence);
    if(local==null)continue;
    bool final=(bool?)sentence["sentence_end"]==true;
    string result=replay==null?local:replay.Merge(local,final||local.Length>=replay.Latest.Length-replay.Confirmed.Length+2);
    if(!string.IsNullOrEmpty(result)&&!token.IsCancellationRequested&&!session.mic.IsCancellationRequested){
     if(session.heard==0)session.heard=Math.Max(1,session.clock.ElapsedMilliseconds);
     emit(result,1_000_000+((int?)sentence["sentence_id"]??0),final);
    }
   }
   if(!done)throw new IOException();
   await tx;
  }catch(Exception)when(ct.IsCancellationRequested||halt.IsCancellationRequested&&session.mic.IsCancellationRequested){
   ct.ThrowIfCancellationRequested();
  }catch(LocalFailure){throw;}
   catch{throw new LocalFailure("离线模型未能完成识别，已保留写入的文字。");}
  finally{
   halt.Cancel();job.Dispose();
   if(started) {
    try{if(!proc.HasExited)proc.Kill();proc.WaitForExit(750);}catch{}
   }
   if(tx!=null)try{await tx;}catch{}
   Array.Clear(memory);
  }
 }
}
