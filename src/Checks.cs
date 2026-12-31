using System.Text.Json.Nodes;
using static System.Runtime.InteropServices.Marshal;

partial class Live {
 static int Test(){
  foreach(bool back in new[]{true,false})
  foreach(bool enter in new[]{true,false})
   if(Enumerable.Range(1,254).Any(k=>IsStopKey(k,back,enter)!=(k==27||enter&&k==13||back&&k==8)))return 19;
  if(MainClick(0x207)||MainClick(0x20a)||MainClick(0x20e)||!EditBoundary.Check()||!EditorTarget.Test())return 17;
  if(!new Size(Indicator.W,Indicator.H).Equals(new Size(54,40)))return 18;
  if(SizeOf<Input>()!=40||StreamText.Diff("测试一下","测试一下。")!=(0,"。")||StreamText.Diff("测试遗下","测试一下")!=(2,"一下")||StreamText.Diff("a😀b","ac")!=(2,"c"))return 2;
  foreach(float dpi in new[]{1f,1.25f,1.5f,2f}){
   var area=new Rectangle(-1920,0,1920,1040);
   var box=new Rectangle(-1350,820,780,220);
   using var bmp=Indicator.Base(dpi);
   var pos=Indicator.Position(area,box,dpi,bmp.Size);
   if(!area.Contains(pos)||pos.Y+(int)(56*dpi)>box.Top)return 40;
   var standard=Indicator.Position(area,new Rectangle(-1600,130,290,65),dpi,bmp.Size);
   if(Math.Abs(standard.X+bmp.Width/2+960)>1||standard.Y<=pos.Y)return 41;
  }
  var st=new StreamText();
  string Put(int i,string t,bool end=false)=>st.Update(JsonSerializerNode(i,t,end));
  if(Put(1,"测")!="测"||Put(1,"测试",true)!="测试"||Put(1,"错")!="测试"||Put(2,"一下")!="测试一下")return 3;
    if(SizeOf<Gui>()!=72||SizeOf<Input>()!=40)return 5;
  var before="原有文字";var changing="";var field=before;
  foreach(var proposed in new[]{"测","测试","测试一夏","测试一下","测试一下。","测试一下。","测试一下。好的"}){
   var change=StreamText.Diff(changing,proposed);
   if(change.erase>changing.Length)return 6;
   field=field.Substring(0,field.Length-change.erase)+change.add;
   if(field!=before+proposed)return 7;
   changing=proposed;
  }
  if(Put(2,"一下。",true)!="测试一下"||Put(3,"你好，世界。")!="测试一下你好，世界")return 8;
  if(StreamText.WithoutPeriods("价格3.14，网址example.com，文件test.py。")!="价格3.14，网址example.com，文件test.py")return 9;
  if(StreamText.WithoutPeriods("你好。可以吗？行！")!="你好可以吗？行！")return 10;
  if(StreamText.WithoutPeriods("Hello, world. Next...")!="Hello, world Next...")return 11;
  if(StreamText.WithoutPeriods("完成．")!="完成")return 12;
  if(BehaviorChecks.Run() is int result&&result!=0)return result;
  try{Cue.Validate();if(!Local.License().Contains("MIT License"))return 13;}catch{return 4;}return 0;
 }
 static JsonNode JsonSerializerNode(int i,string t,bool end)=>new JsonObject{["sentence_id"]=i,["text"]=t,["sentence_end"]=end};
}
