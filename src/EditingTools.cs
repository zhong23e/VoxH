using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Globalization;

// A candidate is made only after a backspace over an uninterrupted voice suffix,
// followed by a replacement in the same field. No general keystroke text is read.
sealed class CandidateBook {
 internal DictionaryChange Undo {get;set;}
 readonly Dictionary<(string From,string To),int> counts=new();
 readonly List<(string From,string To)> waiting=new();
 readonly HashSet<string> dismissed=new(StringComparer.OrdinalIgnoreCase);
 public int Size=>waiting.Count;
 public int Seen((string From,string To) pair)=>counts.GetValueOrDefault(pair);
 public (string From,string To)? Pending=>Size==0?null:waiting[0];
 static bool Token(char c)=>char.IsAsciiLetterOrDigit(c)||c is '_' or '.' or '-';
 static bool Word(string v){
  if(v is not {Length:>=2 and <=18}||!char.IsLetter(v[0]))return false;
  // Allow short product names, never addresses, long numbers, paths or prose.
  if(v is "C++" or "C#" or "Node.js" or "Vue.js" or "Next.js")return true;
  if(v.Count(char.IsAsciiDigit)>2)return false;
  if(v.Contains(' ')){
   var terms=v.Split(' ');
   if(terms.Length is <2 or >5||terms.Any(t=>t.Length==0||!t.All(char.IsAsciiLetter)))return false;
   return terms.All(t=>t.Length==1)||terms.Length==2&&terms[0].Length<=3&&terms[0].All(char.IsAsciiLetterUpper);
  }
  return v.All(c=>char.IsAsciiLetterOrDigit(c)||c is >= '\u4e00' and <= '\u9fff')||
      v.Count(c=>c=='-')==1&&v[^1]!='-'&&v.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-');
 }
 public static (string From,string To)? Compare(string anchor,int backspaces,string end){
  if(anchor==null||end==null||backspaces is <1 or >18||anchor.Length<backspaces+2)return null;
  string prefix=anchor[..^backspaces];
  int position=end.LastIndexOf(prefix,StringComparison.Ordinal);
  if(position<0||position!=end.IndexOf(prefix,StringComparison.Ordinal))return null;
  // Editing just "hub" in "github" describes a correction to GitHub, not
  // a global spelling rule for the ordinary word "hub".
  int start=prefix.Length;
  if(Token(anchor[start]))while(start>0&&Token(anchor[start-1]))start--;
  if(start<2||anchor[start-1] is '@' or '/' or '\\' or ':' or '#' or '=')return null;
  string from=anchor[start..],to=end[(position+start)..];
  if(!Word(from)||!Word(to)||from==to||Math.Abs(from.Length-to.Length)>7)return null;
  if(backspaces==1&&!from.Equals(to,StringComparison.OrdinalIgnoreCase))return null;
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
 public void Clear(){counts.Clear();waiting.Clear();dismissed.Clear();Undo=null;}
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
  if(!x.cfg.Learn||x.cfg.StopOnBackspace||up||x.target==null)return;
  if(navigate||x.target.Selected||x.target.Fallback||x.target.Search||x.cfg.Profile==AppProfile.Search||
     x.focusGap!=0||x.requireSameEditor||x.target.Composing){ForgetCorrection(x);return;}
  if(k==8){
   if(x.learningAnchor==null&&x.edit.Editable>=4){
    string anchor=x.OwnSuffix(28);
    if(SimpleTail(anchor))x.learningAnchor=anchor;
   }
   if(x.learningAnchor!=null&&++x.backspaces>Math.Min(18,x.learningAnchor.Length-2))ForgetCorrection(x);
  }
  if(x.learningAnchor!=null)x.correctionAt=Environment.TickCount64+550;
 }
 async void CheckCorrection(Session x){
  if(x.learningAnchor==null||!x.cfg.Learn||x.checking||x.verify||Editing(x)||Environment.TickCount64<x.correctionAt)return;
  int version=x.checkVersion,count=x.backspaces;string anchor=x.learningAnchor;
  ForgetCorrection(x);
  if(count<1||!Same(x)||x.edit.Editable>0||x.target.Fallback||x.target.Search||practice?.Handle==x.window||
     EditorTarget.IsConsoleWindow(x.window)||EditorTarget.IsConsoleWindow(x.focus))return;
  string app=AppName(x.window);
  if(app.Length==0||Profiles.NoVoiceActions(app)||Profiles.Blocked(Local.Current,app))return;
  try{
   var target=x.target;
   string end=await FocusAcquisition.GatedRead(()=>target.Tail(x.focus,Math.Min(46,anchor.Length+7)),380);
   if(session!=x||x.stopped||!Same(x)||version!=x.checkVersion||!Local.Current.Learn||x.edit.Editable>0||
      !target.SameAs(x.target)||Editing(x))return;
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
    "Local replacement only. Replaces a matching rule. Choose No to dismiss or Cancel to review later.":$"已修正 {candidates.Seen(pair)} 次。将「{pair.From}」改为「{pair.To}」并加入个人词典？\n\n"+
    "仅在本机替换，同名规则会更新。选「否」忽略此词，选「取消」稍后再看。",
    Language.T("VoxH · 建议词条"),MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
  if(answer==DialogResult.Cancel||exiting||sessionLocked||sleeping||candidates.Pending!=pair||Local.Current!=opt||session!=null||Bridge.Check(Bridge.Settings))return;
  if(answer==DialogResult.Yes){
   try{
    SaveCorrection(opt,pair.From,pair.To);
   }catch{Tip("词条重复或无法保存，请在个人词典中查看。");return;}
  }
  candidates.Dismiss();review.Visible=candidates.Size>0;
 }
}
