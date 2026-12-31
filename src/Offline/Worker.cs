using SherpaOnnx;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

// Wait for the parent job before loading native code. Audio arrives only through
// the inherited pipe. Optional second pass uses authenticated loopback only.
internal static class Worker {
 static int Main(string[] args) {
  if(args is ["/review-test"])return ReviewChecks.Run();
  if(!Console.IsInputRedirected||!Console.IsOutputRedirected||args.Length!=2||
     args[0]!="Balanced"||
     !int.TryParse(args[1],out int silence)||silence is <300 or >850)return 2;
  try{
   using var input=Console.OpenStandardInput();
   int grant=input.ReadByte();
   if(grant is not (0x33 or 0x34 or 0x35))return 3;
   Directory.SetCurrentDirectory(AppContext.BaseDirectory);
   Console.OutputEncoding=new UTF8Encoding(false);
   return Recognize(input,args[0],silence,grant);
  }catch{return 4;}
 }
 static int Recognize(Stream input,string model,int silence,int grant) {
  bool prepared=grant!=0x33,framed=grant==0x35;
  var cfg=new OnlineRecognizerConfig();
  cfg.ModelConfig.Transducer.Encoder=model+"/encoder.onnx";
  cfg.ModelConfig.Transducer.Decoder=model+"/decoder.onnx";
  cfg.ModelConfig.Transducer.Joiner=model+"/joiner.onnx";
  cfg.ModelConfig.Tokens=model+"/tokens.txt";
  cfg.ModelConfig.ModelType="zipformer2";
  cfg.ModelConfig.Provider="cpu:cpu.conf";
  cfg.ModelConfig.NumThreads=1;
  cfg.DecodingMethod="modified_beam_search";
  cfg.MaxActivePaths=4;cfg.EnableEndpoint=1;
  cfg.Rule1MinTrailingSilence=4f;
  cfg.Rule2MinTrailingSilence=Math.Max(.48f,silence/1000f);
  cfg.Rule3MinUtteranceLength=24;
  // The parent may authorize CPU loading before it knows the editor. A second
  // byte grants review only after the final field and app policy were checked.
  var loading=prepared?Task.Run(()=>new OnlineRecognizer(cfg)):null;
  int pass=prepared?input.ReadByte():Environment.GetEnvironmentVariable("VOXH_QWEN_REVIEW") switch{
   "append"=>2,"tail"=>1,_=>0
  };
  if(pass is <0 or >2)return 3;
  using var review=pass!=0&&QwenServer.Installed()?
   new QwenReview(pass==2,prepared?status=>Console.WriteLine("gpu:"+status):null):null;
  // Legacy grants carry an unframed PCM stream. In framed mode, only a
  // clean EOF ends dictation. A zero length separates two messages.
  int ReadFrame(Span<byte> pcm){
   if(!framed)return input.ReadAtLeast(pcm,pcm.Length,false);
   Span<byte> header=stackalloc byte[2];
   int n=input.ReadAtLeast(header,2,false);
   if(n==0)return 0;
   if(n!=2)throw new EndOfStreamException();
   int size=header[0]|(header[1]<<8);
   if(size==0)return -1;
   if(size>pcm.Length||(size&1)!=0)throw new InvalidDataException();
   input.ReadExactly(pcm[..size]);
   return size;
  }
  // While X-ASR loads, use the initial frames to signal GPU startup.
  // Play them back exactly once through both recognizers, in order.
  byte[] initial=review==null?[]:new byte[640*45];
  int buffered=0,read=0,sound=0;
  bool initialTurn=false;
  if(review!=null)loading??=Task.Run(()=>new OnlineRecognizer(cfg));
  while(loading!=null&&!loading.IsCompleted&&buffered<initial.Length){
   int n=ReadFrame(initial.AsSpan(buffered,640));
   if(n<0){
    Array.Clear(initial,0,buffered);
    buffered=0;initialTurn=true;
    break;
   }
   buffered+=n;
   if(n<640)break;
   long energy=0;
   foreach(short sample in MemoryMarshal.Cast<byte,short>(initial.AsSpan(buffered-640,640)))
    energy+=(long)sample*sample;
   if(energy>=320L*235*235&&++sound==4)review.Prime();
  }
  using var rec=loading==null?new OnlineRecognizer(cfg):loading.GetAwaiter().GetResult();
  Console.WriteLine("ready");
  // Dispose the old stream (including its pending features) without flushing.
  // The recognizer and its loaded model live across all messages.
  while(initialTurn||ReadTurn()){
   initialTurn=false;
   review?.NextTurn();
   Console.WriteLine("turn");
  }
  return 0;

  bool ReadTurn(){
   using var stream=rec.CreateStream();
   using var lead=framed&&pass==1?new FirstWords():null;
   // Give the streaming model a short left context before the first syllable.
   // This is local to the decoder. No captured frame is dropped or delayed.
   if(framed)stream.AcceptWaveform(16000,new float[2560]);
   int id=0;
   string previous="",tentative="";
   void Output(bool end,bool closing=false) {
    string text=rec.GetResult(stream).Text.Trim();
    if(text.Length==0)text=previous;
    if(end&&review!=null)text=review.End(text,previous,closing);
    // The short pass is never proof of speech. Retire it through the normal
    // guarded edit path if the primary decoder sees an empty sentence.
    if(end&&text.Length==0&&tentative.Length!=0)
     Console.WriteLine(JsonSerializer.Serialize(new{sentence_id=id,text="",sentence_end=true,withdrawn=true}));
    if(text.Length!=0&&(end||text!=previous&&review?.ShowingTail!=true)){
     if(!end)review?.OnWords();
     Console.WriteLine(JsonSerializer.Serialize(new{sentence_id=id,text,sentence_end=end}));
    }
    if(end||text.Length!=0)tentative="";
    previous=text;
    if(end){id++;previous="";}
   }
   var pcm=new byte[640];var samples=new float[320];
   while(true) {
    int count;
    if(read<buffered){
     count=Math.Min(pcm.Length,buffered-read);
     initial.AsSpan(read,count).CopyTo(pcm);
     Array.Clear(initial,read,count);
     read+=count;
    }else count=ReadFrame(pcm);
    if(count<0)return true;
    bool last=framed?count==0:count<pcm.Length;
    if(count>0){
     var buffer=count==pcm.Length?samples:new float[count/2];
     var src=MemoryMarshal.Cast<byte,short>(pcm.AsSpan(0,count));
     review?.Observe(src,previous.Length!=0);
     if(review?.CompletedTail(previous) is {} tail)
      Console.WriteLine(JsonSerializer.Serialize(new{sentence_id=id,text=tail,sentence_end=false}));
     for(int i=0;i<src.Length;i++)buffer[i]=src[i]/32768f;
     stream.AcceptWaveform(16000,buffer);
     if(lead!=null&&id==0&&previous.Length==0&&lead.Observe(rec,buffer) is {Length:>0} early){
      tentative=early;
      Console.WriteLine(JsonSerializer.Serialize(new{sentence_id=id,text=early,sentence_end=false}));
     }
    }
    if(last){
     // Simulate a natural pause in memory. Stop decoding at the same
     // endpoint as live audio, before extra silence can change punctuation.
     // No more microphone data, interim writes or GPU submissions.
     Array.Clear(samples);
     bool endpoint=false;
     for(int frame=0;frame<75&&!endpoint;frame++){
      stream.AcceptWaveform(16000,samples);
      while(rec.IsReady(stream)){
       rec.Decode(stream);
       if(rec.IsEndpoint(stream)){endpoint=true;break;}
      }
     }
     if(!endpoint){
      stream.InputFinished();
      while(rec.IsReady(stream))rec.Decode(stream);
     }
     Output(true,true);review?.Release();Console.WriteLine("done");return false;
    }
    while(rec.IsReady(stream)) {
     rec.Decode(stream);
     bool endpoint=rec.IsEndpoint(stream);
     Output(endpoint);
     if(endpoint)rec.Reset(stream);
    }
   }
  }
 }
}
