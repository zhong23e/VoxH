using SherpaOnnx;

// Run once per message and only for a field that can verify corrections.
// The small, independent stream sees the first half-second of voiced input
// and a quiet lookahead. Silence is never inserted into the live utterance.
sealed class FirstWords:IDisposable {
 const int Frame=320,Before=7,Listen=26;
 readonly float[] audio=new float[Frame*60];
 int count,voiced;
 bool started,done;
 double floor=55;
 internal string Observe(OnlineRecognizer rec,float[] samples){
  if(done||samples.Length!=Frame)return "";
  double sum=0,peak=0;
  foreach(float value in samples){sum+=value*value;peak=Math.Max(peak,Math.Abs(value));}
  double rms=Math.Sqrt(sum/Frame)*32768;
  bool speech=rms>=Math.Max(235,2.4*floor)&&peak*32768>=620;
  if(!started){
   if(!speech){
    floor+=(Math.Min(1200,rms)-floor)*(rms<floor?.1:.015);
    Array.Copy(audio,Frame,audio,0,(Before-1)*Frame);
    samples.CopyTo(audio,(Before-1)*Frame);
    return "";
   }
   started=true;
  }
  if(speech)voiced++;
  samples.CopyTo(audio,(Before+count)*Frame);
  if(++count<Listen)return "";
  if(voiced<9){
   // A click or key sound must not consume the only early pass.
   Array.Copy(audio,Listen*Frame,audio,0,Before*Frame);
   Array.Clear(audio,Before*Frame,Listen*Frame);
   count=voiced=0;started=false;return "";
  }
  done=true;
  try{
   using var probe=rec.CreateStream();
   probe.AcceptWaveform(16000,audio);
   while(rec.IsReady(probe))rec.Decode(probe);
   string text=rec.GetResult(probe).Text.Trim();
   // Never emit digits, punctuation, a partial English token or a long
   // hypothesis from the short pass. The main stream owns the final text.
   if(text.Length is <1 or >3||text.Any(c=>c is <'\u4e00' or >'\u9fff'))return "";
   return text[..1];
  }catch{return "";}
  finally{Array.Clear(audio);}
 }
 public void Dispose(){done=true;Array.Clear(audio);}
}
