using System.Runtime.InteropServices;

// Read the default capture endpoint only while dictating. No volume/mute setters.
internal readonly record struct CaptureDevice(string Id,bool Muted) {
 [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IDevices{
  void SkipEnum();
  void GetDefaultAudioEndpoint(int flow,int role,out IDevice endpoint);
 }
 [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IDevice{
  void Activate(ref Guid iid,int context,nint p,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
  void SkipStore();
  void GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
 }
 [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IEndpoint{
  void Slot3();void Slot4();void Slot5();void Slot6();void Slot7();void Slot8();void Slot9();
  void Slot10();void Slot11();void Slot12();void Slot13();void Slot14();
  void GetMute([MarshalAs(UnmanagedType.Bool)]out bool muted);
 }
 public static CaptureDevice Read(){
  IDevices devices=null;IDevice mic=null;object endpoint=null;
  string id=null;
  try{
   devices=(IDevices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
   devices.GetDefaultAudioEndpoint(1,0,out mic);
   mic.GetId(out id);
   var iid=typeof(IEndpoint).GUID;
   mic.Activate(ref iid,23,0,out endpoint);
   ((IEndpoint)endpoint).GetMute(out bool muted);
   return new(id,muted);
  }catch{return new(id,false);}
  finally{
   foreach(var obj in new object[]{endpoint,mic,devices})
    if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);
  }
 }
}

// Low-cut and soft adaptive suppression. Each 20 ms frame retains its duration.
// Very short high-crest transients are attenuated only outside voiced runs.
sealed class NoiseControl {
 float previous,filtered,gain=1,baseline=72;
 int hold;
 public void Process(Span<byte> bytes){
  var a=MemoryMarshal.Cast<byte,short>(bytes);
  if(a.Length==0)return;
  double power=0;int peak=0;
  for(int i=0;i<a.Length;i++){
   float v=a[i];filtered=v-previous+.964f*filtered;previous=v;
   int y=Math.Clamp((int)filtered,-32768,32767);a[i]=(short)y;
   power+=(long)y*y;peak=Math.Max(peak,Math.Abs(y));
  }
  float rms=(float)Math.Sqrt(power/a.Length);
  baseline+=(Math.Min(500,rms)-baseline)*(rms<baseline?.10f:.008f);
  bool spike=peak>Math.Max(1600,rms*8.5f)&&hold==0;
  if(rms>baseline*2.4f&&!spike)hold=8;
  else if(hold>0)hold--;
  float target=spike?.28f:hold>0?1f:Math.Clamp((rms/baseline-.68f)*.72f,.17f,1f);
  float k=target>gain?.14f:spike?.18f:.012f;
  for(int i=0;i<a.Length;i++){gain+=(target-gain)*k;a[i]=(short)(gain*a[i]);}
 }
}
