using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Globalization;

// A candidate is made only after a backspace over an uninterrupted voice suffix,
// followed by a replacement in the same field. No general keystroke text is read.
sealed class CandidateBook {
 readonly Dictionary<(string From,string To),int> counts=new();
 readonly List<(string From,string To)> waiting=new();
 readonly HashSet<string> dismissed=new(StringComparer.OrdinalIgnoreCase);
 public int Size=>waiting.Count;
 public int Seen((string From,string To) pair)=>counts.GetValueOrDefault(pair);
 public (string From,string To)? Pending=>Size==0?null:waiting[0];
 static bool Word(string v)=>v.Length is >=2 and <=18&&v.All(c=>char.IsAsciiLetter(c)||c is >= '\u4e00' and <= '\u9fff');
 public static (string From,string To)? Compare(string anchor,int backspaces,string end){
  if(anchor==null||end==null||backspaces<2||backspaces>18||anchor.Length<backspaces+3)return null;
  string prefix=anchor[..^backspaces];
  string from=anchor[^backspaces..];
  int position=end.LastIndexOf(prefix,StringComparison.Ordinal);
  if(position<0)return null;
  string to=end[(position+prefix.Length)..];
  if(!Word(from)||!Word(to)||from==to||Math.Abs(from.Length-to.Length)>7)return null;
  return (from,to);
 }
 public bool Offer((string From,string To) pair){
  if(!Word(pair.From)||!Word(pair.To)||pair.From==pair.To)return false;
  if(dismissed.Contains(pair.From))return false;
  if(counts.Count>=48&&!counts.ContainsKey(pair))counts.Remove(counts.Keys.First(k=>!waiting.Contains(k)));
  int count=counts[pair]=counts.GetValueOrDefault(pair)+1;
  if(count<2)return false;
  int i=waiting.FindIndex(x=>x.From.Equals(pair.From,StringComparison.OrdinalIgnoreCase));
  bool added=i<0;
  if(added){
   if(waiting.Count>=12)return false;
   waiting.Add(pair);
  }else if(count>Seen(waiting[i]))waiting[i]=pair;
  waiting.Sort((a,b)=>Seen(b).CompareTo(Seen(a)));
  return added;
 }
 public void Dismiss(){
  if(Pending is not {} current)return;
  if(dismissed.Count>=96)dismissed.Remove(dismissed.First());
  dismissed.Add(current.From);waiting.RemoveAt(0);
 }
 public void Clear(){counts.Clear();waiting.Clear();dismissed.Clear();}
}

partial class Live {
 readonly CandidateBook candidates=new();
 readonly ToolStripMenuItem review=new("查看建议词条…"){Visible=false};
 readonly System.Windows.Forms.Timer expireUndo=new(){Interval=15000};
 sealed record Segment(nint Window,nint Focus,EditorTarget Target,int Offset,string Tail,long Expires);
 Segment undo;
 bool undoHeld,undoing;
 int physicalAction;
 [System.Runtime.InteropServices.DllImport("kernel32",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
 static extern int GetPackageFamilyName(Microsoft.Win32.SafeHandles.SafeProcessHandle handle,ref uint length,System.Text.StringBuilder name);
 [System.Runtime.InteropServices.DllImport("kernel32")]
 static extern Microsoft.Win32.SafeHandles.SafeProcessHandle OpenProcess(uint rights,bool inherit,uint pid);
 internal static string AppIdentity(string process,string family)=>process.Equals("ChatGPT",StringComparison.OrdinalIgnoreCase)&&
    string.Equals(family,"OpenAI.Codex_2p2nqsd0c76g0",StringComparison.OrdinalIgnoreCase)?"Codex":process;
 static string AppName(nint h) {
  GetWindowThreadProcessId(h,out uint pid);
  try{
   using var p=Process.GetProcessById((int)pid);
   string name=p.ProcessName;
   if(!name.Equals("ChatGPT",StringComparison.OrdinalIgnoreCase))return name;
   uint size=128;
   var family=new System.Text.StringBuilder((int)size);
   using var handle=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
   if(handle.IsInvalid)return "";
   return GetPackageFamilyName(handle,ref size,family) switch{
    0=>AppIdentity(name,family.ToString()),15700=>name, // APPMODEL_ERROR_NO_PACKAGE
    _=>""
   };
  }catch{return "";}
 }
 static bool SimpleTail(string s)=>s.Length is >0 and <=160&&s.All(c=>!char.IsControl(c)&&!char.IsSurrogate(c)&&
     char.GetUnicodeCategory(c) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.Format or UnicodeCategory.EnclosingMark));
 static Segment Owned(Session x){
  if(!x.cfg.Undo||x.target==null||x.edit.Editable==0||x.edit.Editable>160||x.target.Selected||x.target.Composing)return null;
  var suffix=x.OwnSuffix(160);
  return SimpleTail(suffix)?new(x.window,x.focus,x.target,x.expectedOffset,suffix,Environment.TickCount64+15000):null;
 }
 void DropUndo(){undo=null;expireUndo.Stop();}
 void Remember(Session x){
  DropUndo();
  if(!x.keepUndo||!Same(x))return;
  undo=Owned(x);
  if(undo!=null)expireUndo.Start();
 }
 static bool SamePlace(Segment u)=>u!=null&&GetForegroundWindow()==u.Window&&TargetFocus()==u.Focus;
 internal static bool MayErase(EditorTarget initial,EditorTarget now,string known,string actual,int expected){
  return initial!=null&&initial.SameAs(now)&&!now.Selected&&!now.Composing&&SimpleTail(known)&&
     (expected<0||now.Offset==expected)&&known==actual;
 }
 async void UndoVoice(Segment segment,Session x,int generation){
  if(undoing||segment==null||Environment.TickCount64>=segment.Expires||!SamePlace(segment))return;
  undoing=true;DropUndo();
  try{
   long until=Environment.TickCount64+1250;
   while((Mod()||Down(8))&&Environment.TickCount64<until)await Task.Delay(20);
   if(Mod()||Down(8)||generation!=physicalAction||session!=x||!SamePlace(segment))return;
   bool ok=await FocusAcquisition.GatedRead(()=>{
    var target=EditorTarget.Read(false,segment.Focus);
    return segment.Target.SameAs(target)&&!target.Selected&&!target.Composing&&
     MayErase(segment.Target,target,segment.Tail,target.Tail(segment.Focus,segment.Tail.Length),segment.Offset);
   },580);
   if(!ok){Tip("无法确认光标前的听写内容，已保留文字。");return;}
   if(generation!=physicalAction||session!=x||x?.stopped==true||Mod()||Down(1)||Down(2)||
       !SamePlace(segment)||Composing(segment.Focus))return;
   var keys=new Input[segment.Tail.Length*2];
   for(int i=0;i<keys.Length;i+=2){keys[i]=K(8);keys[i+1]=K(8,2);}
   if(SendInput((uint)keys.Length,keys,40)!=keys.Length){if(x!=null)Cancel();return;}
   if(x!=null){
    x.Protect(150);x.delivered=Math.Max(0,x.delivered-segment.Tail.Length);
    x.expectedOffset=-1;Recheck(x,85);ForgetCorrection(x);
   }
  }catch{}finally{undoing=false;}
 }
 static void ForgetCorrection(Session x){
  x.learningAnchor=null;x.correctionAt=0;x.backspaces=0;
 }
 static void ManualEdit(Session x,int k,bool up,bool navigate){
  if(!x.cfg.Learn||up||x.target==null)return;
  if(navigate||x.target.Selected){ForgetCorrection(x);return;}
  if(k==8){
   if(x.learningAnchor==null&&x.edit.Editable>=5){
    string anchor=x.OwnSuffix(28);
    if(SimpleTail(anchor))x.learningAnchor=anchor;
   }
   if(x.learningAnchor!=null&&++x.backspaces>Math.Min(18,x.learningAnchor.Length-3))ForgetCorrection(x);
  }
  if(x.learningAnchor!=null)x.correctionAt=Environment.TickCount64+550;
 }
 async void CheckCorrection(Session x){
  if(x.learningAnchor==null||!x.cfg.Learn||x.checking||x.verify||Editing(x)||Environment.TickCount64<x.correctionAt)return;
  int version=x.checkVersion,count=x.backspaces;string anchor=x.learningAnchor;
  ForgetCorrection(x);
  if(count<2||!Same(x))return;
  try{
   string end=await FocusAcquisition.GatedRead(()=>x.target.Tail(x.focus,Math.Min(46,anchor.Length+7)),380);
   if(session!=x||x.stopped||!Same(x)||version!=x.checkVersion||!Local.Current.Learn)return;
   var pair=CandidateBook.Compare(anchor,count,end);
   if(pair!=null&&candidates.Offer(pair.Value)){
    review.Visible=true;
    if(candidates.Size==1)Tip("发现重复修正的词，听写结束后可在托盘里确认。");
   }
  }catch{}
 }
 void ReviewWord(){
  if(candidates.Pending is not {} pair)return;
  if(session!=null||Bridge.Check(Bridge.Settings)){Tip("请先结束听写并关闭设置，再确认建议词条。");return;}
  var opt=Local.Current;
  var answer=MessageBox.Show(Language.English?
    $"Corrected {candidates.Seen(pair)} times. Add “{pair.From}” → “{pair.To}” to your dictionary?\n\n"+
    (opt.SendWords?"Eligible terms may be sent to Qwen.":"Local replacement only."):$"已修正 {candidates.Seen(pair)} 次。将「{pair.From}」改为「{pair.To}」并加入个人词典？\n\n"+
    (opt.SendWords?"你已开启云端热词，符合条件的正确词会随千问听写发送。":"只在本机替换。"),
    Language.T("VoxH · 建议词条"),MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
  if(answer==DialogResult.Cancel||candidates.Pending!=pair||Local.Current!=opt||session!=null||Bridge.Check(Bridge.Settings))return;
  if(answer==DialogResult.Yes){
   try{
    var updated=opt with {Words=(opt.Words.TrimEnd()+"\r\n"+pair.From+"="+pair.To).TrimStart()};
    _=new Lexicon(updated);Local.Save(updated);Tip("已加入词典，下次听写生效。");
   }catch{Tip("词条重复或无法保存，请在个人词典中查看。");return;}
  }
  candidates.Dismiss();review.Visible=candidates.Size>0;
 }
}
