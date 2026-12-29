using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Reflection;


enum CloudVendor { Qwen, Doubao, Deepgram, Custom }
static class Vendor {
 public static string Label(this CloudVendor id)=>id switch{
  CloudVendor.Qwen=>"千问",CloudVendor.Doubao=>"豆包",CloudVendor.Deepgram=>"Deepgram",CloudVendor.Custom=>"自定义",_=>throw new ArgumentOutOfRangeException(nameof(id))};
 public static string FileId(this CloudVendor id)=>id switch{
  CloudVendor.Qwen=>"qwen.bin",CloudVendor.Doubao=>"doubao.bin",CloudVendor.Deepgram=>"deepgram.bin",CloudVendor.Custom=>"custom.bin",_=>throw new ArgumentOutOfRangeException(nameof(id))};
}
enum RecognitionMode { Auto, Offline, Cloud, Api }
enum AppProfile { General, Development, Graphics, Chat, Search, Document }
// Numeric values are persisted in options.json.
enum GlassTheme { Liquid=0, Frost=1, Night=2, Hidden=3, Record=4, Level=5, Track=6, Slim=7 }
enum Placement { Bottom, Above, Caret, Custom }
enum CaptureMode { Near, Far }
// The saved spelling is also the settings label. Parse only on settings changes,
// never do string processing or allocation in the low-level keyboard hook.
readonly record struct DictationKey(int Key,bool Alt){
 public static bool Valid(string text)=>text==""||Parse(text).Key!=0;
 public static DictationKey Parse(string text){
  if(string.IsNullOrEmpty(text))return default;
  var parts=text.Split('+');
  if(parts is not ["Ctrl","Shift" or "Alt",var name])return default;
  bool alt=parts[1]=="Alt";
  int key=name switch{
   [>= 'A' and <= 'Z']=>name[0],
   ['F',>= '1' and <= '9']=>111+name[1]-'0',
   "F10"=>121,"F11"=>122,_=>0
  };
  return alt&&key is 119 or 120?default:new(key,alt);
 }
 public bool Match(int k,bool ctrl,bool shift,bool alt,bool win,bool altGr,bool injected)=>
  Key!=0&&k==Key&&!injected&&!win&&!altGr&&ctrl&&alt==Alt&&shift!=Alt;
}
sealed record Options(
 bool Chime=true, bool Periods=false, bool Polish=true,
 GlassTheme Theme=GlassTheme.Liquid, Placement Place=Placement.Bottom,
 int OffsetX=50, int OffsetY=80, int Volume=100, bool SoftCue=false,
 bool Motion=true, bool Compact=false, bool Commas=true,
 bool Questions=true, bool Exclamations=true, bool Units=false, bool Symbols=false,
 bool BuiltIn=true, string Words="", bool SendWords=false, bool SaveStats=false,
 CaptureMode MicMode=CaptureMode.Near, int Silence=500, bool Stable=false,
 bool Dialect=false,bool Fast=true,bool WarmIdle=false,
 RecognitionMode Mode=RecognitionMode.Auto,
 int FailoverMs=2800,int QuietSeconds=45, bool Denoise=false, bool SmartApps=true,
 bool Learn=true,bool GameMode=false,bool RetryMic=true,bool Undo=true,bool Recovery=true,bool Rescue=true,bool Spacing=true,bool Streaming=false,bool UniversalInput=true,CloudVendor Provider=CloudVendor.Qwen,
 string CustomUrl="",string CustomModel="",int CustomProtocol=0,bool AutoUpdate=true,
 VoiceAccount[] Accounts=null,string AccountId="",bool CloudFallback=false,string[] Backups=null,
 AppRule[] AppRules=null,bool VoiceCommands=false,string CommandMap="",bool Guided=false,bool QuickPhrases=false,string PhraseMap="", int SpeechLanguage=0,bool LocalServer=false,
 string ServerUrl="http://127.0.0.1:8000/v1/audio/transcriptions",string ServerModel="whisper-1",bool SpeechCapture=true,string CaptureId="",bool StopOnBackspace=false,bool InnerCommas=false,
 MicPreset[] Devices=null,bool PreviewUpdates=false,bool GitHubUpdates=false,bool CorrectionKey=true,
 string Shortcut="",bool FinishKey=false,bool KeepHistory=false,string ApiUrl="",string ApiModel="whisper-1",
 bool LocalFinish=true,bool ApiFinish=false,bool Refraction=true,bool StopOnEnter=false,bool ContinueOnSend=true,bool FollowFields=true){
 [System.Text.Json.Serialization.JsonIgnore]public string RouteApp{get;init;}="";
 [System.Text.Json.Serialization.JsonIgnore]public string AccountWords{get;init;}="";
 public bool English()=>SpeechLanguage==1;
 public bool BuiltInOffline()=>Mode==RecognitionMode.Offline&&!LocalServer;
 public bool PublicApi()=>Mode==RecognitionMode.Api;
 public bool UseServer()=>PublicApi()||Mode==RecognitionMode.Offline&&LocalServer;
 public bool UsesCloudAccounts()=>Mode is RecognitionMode.Auto or RecognitionMode.Cloud;
 [System.Text.Json.Serialization.JsonIgnore]public string ScopedWords{get;init;}="" ;
 public string Binding()=>CustomProtocol+"|"+CustomUrl+"|"+CustomModel;
 public bool ValidEndpoint(){
  if(CustomProtocol is <0 or >2||string.IsNullOrEmpty(CustomUrl)||CustomUrl.Length>512||
    CustomUrl.Any(c=>char.IsWhiteSpace(c)||char.IsControl(c)||"?#@\\|".Contains(c))||
    !CustomUrl.StartsWith("wss://",StringComparison.OrdinalIgnoreCase)||
    !Uri.TryCreate(CustomUrl,UriKind.Absolute,out var u)||u.Scheme!="wss"||u.Port==0||u.UserInfo.Length>0||
    u.Host.Length==0||u.Fragment.Length!=0||u.Query.Length!=0)return false;
  return CustomModel is {Length:>=1 and <=100}&&CustomModel.All(c=>char.IsAsciiLetterOrDigit(c)||"._-".Contains(c));
 }
 [System.Text.Json.Serialization.JsonIgnore]public AppProfile Profile {get;init;}
 [System.Text.Json.Serialization.JsonIgnore]public CapsulePosition Pin {get;init;}
 public Options Normalize()=>this with {
  Mode=Enum.IsDefined(Mode)&&Enum.IsDefined(Provider)?Mode:RecognitionMode.Offline,
  Provider=Enum.IsDefined(Provider)?Provider:CloudVendor.Qwen,
  QuietSeconds=QuietSeconds is 0 or 20 or 45 or 90?QuietSeconds:45,
  FailoverMs=FailoverMs is 1600 or 2800 or 4500?FailoverMs:2800,
  Theme=Enum.IsDefined(Theme)?Theme:GlassTheme.Liquid,
  Place=Enum.IsDefined(Place)?Place:Placement.Bottom,
  CaptureId=CaptureId??"",
  MicMode=Enum.IsDefined(MicMode)?MicMode:CaptureMode.Near,
  Silence=Silence is 320 or 500 or 800?Silence:500,
  Volume=Math.Clamp(Volume,0,100), OffsetX=Math.Clamp(OffsetX,0,100),OffsetY=Math.Clamp(OffsetY,0,100),
  Shortcut=DictationKey.Valid(Shortcut)?Shortcut:"",
  SpeechLanguage=SpeechLanguage==1?1:0,Words=Words??""
 };
}
static class Local {
 internal static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZhongVoice");
 static string Secret(CloudVendor vendor)=>Path.Combine(Home,vendor.FileId());
 static string FileName=>Path.Combine(Home,"options.json");
 public static Options Current {get;private set;}=Load();
 public static void Reload()=>Current=Load();
 static Options Load(){
  var cfg=LoadPreferences();
  return CapsulePosition.Read(CapsulePosition.FileName)?.Apply(cfg)??cfg;
 }
 public static void PinCapsule(CapsulePosition pin){
  Current=pin.Apply(Current);
  pin.Write(CapsulePosition.FileName);
 }
 // Set when options.json could not be used as written. The original file is kept as options.json.bad-<UTC time>.
 public static string LoadError {get;private set;}
 internal static Options RecoverRules(string json){
  // If an unrelated option has a bad JSON type, recover restrictions without
  // importing a damaged account, custom endpoint or compatibility permission.
  var closed=new Options(Mode:RecognitionMode.Offline,UniversalInput:false);
  try{
   using var source=JsonDocument.Parse(json);
   if(!source.RootElement.TryGetProperty("AppRules",out var rules)||rules.ValueKind!=JsonValueKind.Array)return closed;
   var safe=new List<AppRule>();
   foreach(var item in rules.EnumerateArray()){
    if(item.ValueKind!=JsonValueKind.Object||!item.TryGetProperty("Process",out var name)||name.ValueKind!=JsonValueKind.String||
        item.TryGetProperty("Enabled",out var enabled)&&enabled.ValueKind==JsonValueKind.False)continue;
    string mode=item.TryGetProperty("Mode",out var permission)&&permission.ValueKind==JsonValueKind.String?permission.GetString():null;
    if(mode is "auto" or "compat")continue;
    safe.Add(new(name.GetString(),mode=="strict"?"strict":"block"));
   }
   return Profiles.DropInvalidRules(closed with{AppRules=safe.ToArray()});
  }catch(JsonException){return closed;}catch(InvalidOperationException){return closed;}
 }
 static Options LoadPreferences(){
  LoadError=null;
  string json="";
  try {
   if(!File.Exists(FileName))return new();
   json=File.ReadAllText(FileName);
   var o=(JsonSerializer.Deserialize<Options>(json)??throw new InvalidDataException()).Normalize();
   if(!Profiles.Valid(o))throw new InvalidDataException();
   try{Profiles.CheckRules(o);}
   catch(FormatException){
    o=Profiles.DropInvalidRules(o);
    Profiles.CheckRules(o);
    LoadError=BackupPreferences()?"已修复受损的应用规则，保留更严格的输入权限。请核对设置。原文件已备份。":"已修复受损的应用规则，请核对输入权限。原文件备份失败。";
   }
   // Invalid external phrase edits should not disable the user's other settings.
   try{if(o.QuickPhrases)_=new PhraseBook(o);}catch(FormatException){o=o with{QuickPhrases=false};}
   return o;
  }catch{
   LoadError=BackupPreferences()?"设置文件无法读取，已暂时使用默认设置。原设置文件已备份。":"设置文件无法读取，已暂时使用默认设置。原设置文件备份失败。";
   return RecoverRules(json);
  }
 }
 // Copy the unreadable file aside before any later Save replaces it. Never overwrite a
 // backup, and skip the copy when an identical backup already exists.
 static bool BackupPreferences(){
  try{
   if(!File.Exists(FileName))return false;
   var data=File.ReadAllBytes(FileName);
   foreach(var old in Directory.EnumerateFiles(Home,"options.json.bad-*"))
    if(new FileInfo(old).Length==data.Length&&File.ReadAllBytes(old).AsSpan().SequenceEqual(data))return true;
   File.Copy(FileName,FileName+$".bad-{DateTime.UtcNow:yyyyMMddHHmmssfffffff}",false);
   return true;
  }catch{return false;}
 }
 public static string OfflineDir=>Path.Combine(AppContext.BaseDirectory,"Offline");
 public static string Worker=>Path.Combine(OfflineDir,"VoxH.Offline.exe");
 public static bool Available(){
  string dir=Path.Combine(OfflineDir,"Balanced");
  return File.Exists(Worker)&&File.Exists(Path.Combine(OfflineDir,"onnxruntime.dll"))&&
    File.Exists(Path.Combine(OfflineDir,"sherpa-onnx-c-api.dll"))&&File.Exists(Path.Combine(OfflineDir,"cpu.conf"))&&
    new[]{"tokens.txt","encoder.onnx","decoder.onnx","joiner.onnx"}.All(f=>File.Exists(Path.Combine(dir,f)));
 }
 internal static void Put(string name,byte[] data){
  var directory=Directory.CreateDirectory(Path.GetDirectoryName(name));
  var tmp=Path.Combine(directory.FullName,Guid.NewGuid().ToString("N")+".new");
  try{File.WriteAllBytes(tmp,data);File.Move(tmp,name,true);}finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 public static void Save(Options next){next=next.Normalize();Put(FileName,JsonSerializer.SerializeToUtf8Bytes(next));Current=next;}
 public static bool FirstUse=>!File.Exists(FileName)&&!Enum.GetValues<CloudVendor>().Any(HasKey);
 public static bool Configured=>Profiles.Has(Profiles.Primary(Current));
 public static bool HasKey(CloudVendor vendor)=>File.Exists(Secret(vendor));
 public static DateTime KeyStamp {get{try{return File.GetLastWriteTimeUtc(string.IsNullOrEmpty(Current.AccountId)?Secret(Current.Provider):Path.Combine(Home,Profiles.List(Current).Single(a=>a.Id==Current.AccountId).PathName()));}catch{return default;}}}
 public static bool ValidKey(string key)=>key.Length is >=8 and <=512&&key.All(c=>c>32&&c<127);
 // Keep qwen.bin compatible. New secrets are bound to their provider as well as the Windows account.
 static byte[] Context(CloudVendor v,string binding)=>v==CloudVendor.Qwen?null:Encoding.UTF8.GetBytes("VoxH/"+v.FileId()+(v==CloudVendor.Custom?"/"+binding:""));
 internal static void SaveKeys(string dir,IReadOnlyDictionary<CloudVendor,string> changes,Action commit,string binding="",Dictionary<string,byte[]> extra=null){
  var pending=new Dictionary<string,byte[]>();var previous=new Dictionary<string,byte[]>();
  foreach(var (file,bytes) in extra??new()){
   if(file is not ("local-asr.bin" or "api-asr.bin")&&!System.Text.RegularExpressions.Regex.IsMatch(file,@"\Aaccount-[0-9a-f]{32}\.bin\z"))throw new ArgumentException();
   pending[Path.Combine(dir,file)]=bytes;
  }
  foreach(var (v,k) in changes){
   var file=Path.Combine(dir,v.FileId());
   if(k==null){pending[file]=null;continue;}
   if(!ValidKey(k))throw new ArgumentException();
   var raw=Encoding.UTF8.GetBytes(k);
   try{pending[file]=ProtectedData.Protect(raw,Context(v,binding),DataProtectionScope.CurrentUser);}
   finally{CryptographicOperations.ZeroMemory(raw);}
  }
  try{
   foreach(var (file,data) in pending){
    previous[file]=File.Exists(file)?File.ReadAllBytes(file):null;
    if(data==null)File.Delete(file);else Put(file,data);
   }
   commit();
  }catch{
   foreach(var (file,data) in previous){if(data==null)File.Delete(file);else Put(file,data);}
   throw;
  }
 }
 public static string ReadKey()=>Profiles.Key(Profiles.Primary(Current));
 public static string ReadKey(CloudVendor vendor)=>ReadKey(vendor,Home,Current.Binding());
 internal static string ReadKey(CloudVendor vendor,string dir,string binding=""){
  var raw=ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(dir,vendor.FileId())),Context(vendor,binding),DataProtectionScope.CurrentUser);
  try{return Encoding.UTF8.GetString(raw);}finally{CryptographicOperations.ZeroMemory(raw);}
 }
 public static string License(){using var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("notice"));return r.ReadToEnd();}
}
