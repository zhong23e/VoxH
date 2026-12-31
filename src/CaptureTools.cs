using System.Runtime.InteropServices;

// Settings read endpoint metadata only. A pinned microphone never follows
// changes of default device and must be an active capture endpoint.
internal sealed record MicChoice(string Id,string Name);
internal sealed class MissingMicrophone():IOException("所选麦克风不可用。请重新连接，或在设备与用量中更换麦克风。");
internal readonly record struct CaptureDevice(string Id,bool Muted) {
 [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IDevices{
  void EnumAudioEndpoints(int flow,uint mask,out IDevicesList items);
  void GetDefaultAudioEndpoint(int flow,int role,out IDevice endpoint);
 }
 [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IDevice{
  void Activate(ref Guid iid,int context,nint p,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
  void OpenPropertyStore(uint access,out IProperties props);
  void GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
 }
 [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IEndpoint{
  void Slot3();void Slot4();void Slot5();void Slot6();void Slot7();void Slot8();void Slot9();
  void Slot10();void Slot11();void Slot12();void Slot13();void Slot14();
  void GetMute([MarshalAs(UnmanagedType.Bool)]out bool muted);
 }
 [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IDevicesList{
  void GetCount(out uint count);
  void Item(uint index,out IDevice endpoint);
 }
 [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IProperties{
  void SkipCount();void SkipAt();
  void GetValue(ref Key key,out Variant value);
 }
 [StructLayout(LayoutKind.Sequential)] struct Key {public Guid fmtid;public uint pid;}
 [StructLayout(LayoutKind.Explicit,Size=24)] struct Variant {
  [FieldOffset(0)]public ushort type;
  [FieldOffset(8)]public nint text;
 }
 [DllImport("ole32.dll")]static extern int PropVariantClear(ref Variant value);
 static IDevices Enumerator()=>(IDevices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
 static string FriendlyName(IDevice device){
  device.OpenPropertyStore(0,out var props);
  try{
   var key=new Key{fmtid=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),pid=14};
   props.GetValue(ref key,out var value);
   try{return value.type==31?Marshal.PtrToStringUni(value.text):null;}
   finally{PropVariantClear(ref value);}
  }finally{Marshal.ReleaseComObject(props);}
 }
 // Keep only the selected RCW. Never activate a render endpoint from a saved ID.
 static IDevice Find(IDevices devices,string match,List<MicChoice> choices=null){
  devices.EnumAudioEndpoints(1,1,out var inputs);
  try{
   inputs.GetCount(out uint count);
   for(uint i=0;i<count;i++){
    IDevice mic=null;
    try{
     inputs.Item(i,out mic);mic.GetId(out string id);
     if(choices==null){
      if(id==match){var result=mic;mic=null;return result;}
     }else{
      string name=null;
      try{name=FriendlyName(mic);}catch(COMException){}
      choices.Add(new(id,string.IsNullOrWhiteSpace(name)?Language.T("麦克风")+" "+(i+1):name));
     }
    }catch(COMException){}finally{if(mic!=null)Marshal.ReleaseComObject(mic);}
   }
  }finally{Marshal.ReleaseComObject(inputs);}
  if(choices==null)throw new MissingMicrophone();
  return null;
 }
 internal static MicChoice[] ListInputs(){
  IDevices devices=null;
  List<MicChoice> inputs=new();
  try{devices=Enumerator();Find(devices,null,inputs);}
  catch(COMException){}
  finally{if(devices!=null)Marshal.ReleaseComObject(devices);}
  return inputs.ToArray();
 }
 // Opening a capture endpoint below already verifies the actual device.
 // Do not also activate its volume interface just to resolve a preset.
 internal static string DefaultId(){
  IDevices devices=null;IDevice mic=null;
  try{
   devices=Enumerator();devices.GetDefaultAudioEndpoint(1,0,out mic);
   mic.GetId(out var id);return id;
  }catch{return null;}
  finally{
   if(mic!=null)Marshal.ReleaseComObject(mic);
   if(devices!=null)Marshal.ReleaseComObject(devices);
  }
 }
 internal static object ActivateCapture(Guid iid,out string id,string preferred){
  IDevices devices=null;IDevice mic=null;
  try{
   devices=Enumerator();
   if(string.IsNullOrEmpty(preferred))devices.GetDefaultAudioEndpoint(1,0,out mic);
   else mic=Find(devices,preferred);
   mic.GetId(out id);
   mic.Activate(ref iid,23,0,out object client);
   return client;
  }finally{
   if(mic!=null)Marshal.ReleaseComObject(mic);
   if(devices!=null)Marshal.ReleaseComObject(devices);
  }
 }
 public static CaptureDevice Read(string preferred=""){
  object endpoint=null;
  string id=null;
  try{
   endpoint=ActivateCapture(typeof(IEndpoint).GUID,out id,preferred);
   ((IEndpoint)endpoint).GetMute(out bool muted);
   return new(id,muted);
  }catch{return new(id,false);}
  finally{
   if(endpoint!=null)Marshal.ReleaseComObject(endpoint);
  }
 }
}

// Stored by endpoint ID. Missing or new hardware inherits the global options.
sealed record MicPreset(string Id,int Distance,bool Speech,int Suppression,int Gain,int Quiet){
 public static void Validate(MicPreset[] devices){
  var ids=new HashSet<string>();
  foreach(var d in devices??[])if(d==null||string.IsNullOrWhiteSpace(d.Id)||d.Id.Length>512||!ids.Add(d.Id)||
    d.Distance is <0 or >1||d.Suppression is <0 or >2||d.Gain is <50 or >200||d.Quiet is not (0 or 20 or 45 or 90))
     throw new FormatException(Language.English?"Invalid microphone profile.":"麦克风配置无效。");
 }
 public static MicPreset Find(Options o,string id)=>o.Devices?.FirstOrDefault(d=>d.Id==id);
 public Options Apply(Options o)=>o with{MicMode=(CaptureMode)Distance,SpeechCapture=Speech,Denoise=Suppression>0,QuietSeconds=Quiet};
}
sealed class FrameFilter {
 readonly NoiseControl noise;
 readonly int gain;
 public FrameFilter(bool denoise,MicPreset profile){
  int level=profile?.Suppression??(denoise?2:0);
  noise=level==0?null:new NoiseControl(level==1);
  gain=profile?.Gain??100;
 }
 public void Process(Span<byte> bytes){
  noise?.Process(bytes);
  if(gain==100)return;
  foreach(ref short value in MemoryMarshal.Cast<byte,short>(bytes))
   value=(short)Math.Clamp(value*gain/100,short.MinValue,short.MaxValue);
 }
}

// Low-cut and soft adaptive suppression. Each 20 ms frame retains its duration.
// Very short high-crest transients are attenuated only outside voiced runs.
sealed class NoiseControl(bool light=false) {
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
  if(light)target=.55f+.45f*target;
  float k=target>gain?.14f:spike?.18f:.012f;
  for(int i=0;i<a.Length;i++){gain+=(target-gain)*k;a[i]=(short)(gain*a[i]);}
 }
}
