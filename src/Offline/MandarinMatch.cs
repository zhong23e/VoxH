// Only compare two independent local recognizers. Never generate a word,
// operate on editor text or use phonetics to override a published prefix.
static class MandarinMatch {
 const int First=0x4e00,Last=0x9fff;
 static bool Han(char c)=>c is >=(char)First and <=(char)Last;
 static readonly Lazy<ushort[]> groups=new(()=>{
  var result=new ushort[Last-First+1];
  using var file=typeof(MandarinMatch).Assembly.GetManifestResourceStream("VoxH.Mandarin");
  if(file==null)return result;
  using var reader=new StreamReader(file);
  ushort id=0;
  while(reader.ReadLine() is {} line){
   id++;
   foreach(char c in line)if(Han(c))result[c-First]=id;
  }
  return result;
 });
 internal static bool SoundAlike(string a,string b){
  if(a.Length!=b.Length||a.Length is <3 or >8)return false;
  const string protectedChars="零〇一二两三四五六七八九十百千万亿点正负不没别无非未";
  for(int i=0;i<a.Length;i++){
   char x=a[i],y=b[i];
   if(!Han(x)||!Han(y))return false;
   if(x==y)continue;
   if(protectedChars.Contains(x)||protectedChars.Contains(y))return false;
   var table=groups.Value;
   if(table[x-First]==0||table[x-First]!=table[y-First])return false;
  }
  return true;
 }
 // Recover a shortened initialism only between two matching Chinese spans.
 // With no letter at all, require a recognized file type immediately before
 // the corresponding noun. The streaming decoder sometimes merges the same
 // syllable on both sides of a skipped foreign term.
 internal static bool AnchoredAcronym(string a,string b){
  if(a.Length<6||b.Length-a.Length is <1 or >5)return false;
  int left=0;
  while(left<a.Length&&Han(a[left])&&a[left]==b[left])left++;
  int end=left;
  while(end<b.Length&&char.IsAsciiLetter(b[end]))end++;
  if(left<3||end-left is <2 or >4||b.Length-end<3)return false;
  for(int i=end;i<b.Length;i++)if(!Han(b[i]))return false;
  var suffix=b.AsSpan(end);
  if(left<a.Length&&a[left]==b[left]&&a.AsSpan(left+1).SequenceEqual(suffix))return true;
  if(!a.AsSpan(left).SequenceEqual(suffix)&&
     !(a[left-1]==suffix[0]&&a.AsSpan(left-1).SequenceEqual(suffix)))return false;
  return b[left..end] switch{
   "zip" or "rar" or "tar"=>suffix.StartsWith("压缩包")||suffix.StartsWith("归档文件"),
   "png" or "jpg" or "jpeg" or "svg" or "gif"=>suffix.StartsWith("图片")||suffix.StartsWith("图像"),
   "pdf" or "docx" or "txt"=>suffix.StartsWith("文档")||suffix.StartsWith("文件"),
   "json" or "csv" or "xml"=>suffix.StartsWith("数据")||suffix.StartsWith("文件"),
   _=>false
  };
 }
}
