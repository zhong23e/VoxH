using SherpaOnnx;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

// Anonymous inherited pipes only. This process never opens a microphone, file with
// user data or network socket. Wait for an armed parent before loading native code.
internal static class Worker {
 static int Main(string[] args) {
  if(!Console.IsInputRedirected||!Console.IsOutputRedirected||args.Length!=2||
     args[0]!="Balanced"||
     !int.TryParse(args[1],out int silence)||silence is <300 or >850)return 2;
  try{
   using var input=Console.OpenStandardInput();
   if(input.ReadByte()!=0x33)return 3;
   Directory.SetCurrentDirectory(AppContext.BaseDirectory);
   Console.OutputEncoding=new UTF8Encoding(false);
   return Recognize(input,args[0],silence);
  }catch{return 4;}
 }
 static int Recognize(Stream input,string model,int silence) {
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
  using var rec=new OnlineRecognizer(cfg);
  using var stream=rec.CreateStream();
  Console.WriteLine("ready");
  int id=0;
  string previous="";
  void Output(bool end) {
   string text=rec.GetResult(stream).Text.Trim();
   if(text.Length==0)text=previous;
   if(text.Length!=0&&(text!=previous||end))
    Console.WriteLine(JsonSerializer.Serialize(new{sentence_id=id,text,sentence_end=end}));
   previous=text;
   if(end){id++;previous="";}
  }
  var pcm=new byte[640];var samples=new float[320];
  while(true) {
   int count=input.ReadAtLeast(pcm,pcm.Length,false);
   bool last=count<pcm.Length;
   if(count>0){
    var buffer=count==pcm.Length?samples:new float[count/2];
    var src=MemoryMarshal.Cast<byte,short>(pcm.AsSpan(0,count));
    for(int i=0;i<src.Length;i++)buffer[i]=src[i]/32768f;
    stream.AcceptWaveform(16000,buffer);
   }
   if(last){
    stream.AcceptWaveform(16000,new float[15360]);
    stream.InputFinished();
   }
   while(rec.IsReady(stream)) {
    rec.Decode(stream);
    if(last)continue;
    bool endpoint=rec.IsEndpoint(stream);
    Output(endpoint);
    if(endpoint)rec.Reset(stream);
   }
   if(last){Output(true);Console.WriteLine("done");return 0;}
  }
 }
}
