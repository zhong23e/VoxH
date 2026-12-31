// Fixed text only. Runs without a microphone, model or network connection.
static class ReviewChecks {
 internal static int Run(){
  var checks=new (string cpu,string gpu,string prefix,string previous,bool expected)[]{
   ("在世时","再试试。","","",true),
   ("有事","有市。","","",false),
   ("明天","再见。","","",false),
   ("今天","今天你好我是一个助理","","",false),
   ("再试试","再试","","再试试",false),
   ("把旧的Z包单独放好","把旧的ZIP包单独放好。","","",true),
   ("请检查原文件内容","请检查CPU文件内容","","",false),
   ("请帮我仔细检查原文件的内容","请帮我仔细检查CPU文件的内容","","",false),
   ("请检查X文件内容","请检查zip文件内容","","",false),
   ("请打开刚才的图片看看","请打开刚才的PNG图片看看","","",true),
   ("请打开刚才的图片看看","请打开刚才的RAR图片看看","","",false),
   ("请检查压缩包","请检查压zip压缩包","","",true),
   ("请检查压缩包","请检查压zip压缩包","请检查压缩","",false),
   ("今天测式语音输入","今天测试语音输入。","今天测式","",false),
   ("再试试","再试试\n","","",false),
   ("今天","今天<标签>","","",false),
   ("你好","你好。","你好","",true)
  };
  int index=0;
  foreach(var (cpu,gpu,prefix,previous,expected) in checks){
   index++;
   if(QwenReview.Accept(cpu,gpu,prefix,previous)!=expected)return index;
  }
  if(QwenReview.Accept("在世时","再试试。","","",false)||
     MandarinMatch.SoundAlike("十天后","时天后")||MandarinMatch.SoundAlike("不能动","布能动"))return 20;
  if(!QwenReview.CanShowTail("明天早上","明天早上见")||QwenReview.CanShowTail("明天早上","明天早上七八九十")||
     QwenReview.CanShowTail("明天","昨天见")||QwenReview.CanShowTail("明天","明天8"))return 21;
  return 0;
 }
}
