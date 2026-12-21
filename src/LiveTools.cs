partial class Live {
 Form practice;
 void OpenPractice(){
  if(exiting||session!=null)return;
  if(practice!=null&&!practice.IsDisposed){practice.Activate();return;}
  var form=practice=new Form{Text=Language.T("VoxH   /   试写"),StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(590,310),
    BackColor=Color.FromArgb(248,247,243),Font=new Font("Microsoft YaHei UI",10),Padding=new Padding(30),MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog};
  var box=new TextBox{Multiline=true,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Font=new Font("Microsoft YaHei UI",14),BorderStyle=BorderStyle.FixedSingle};
  form.Controls.Add(box);
  form.Controls.Add(new Label{Text=Language.T("按 Win + H，说一句话，再按一次结束。"),Dock=DockStyle.Top,Height=56,Font=new Font("Microsoft YaHei UI",14)});
  form.Controls.Add(new Label{Text=Language.T("可以穿插手打。关闭后清空，云端模式按所选服务正常计费。"),Dock=DockStyle.Bottom,TextAlign=ContentAlignment.BottomLeft,Height=44});
  form.FormClosing+=(_,_)=>{if(session?.window==form.Handle)Cancel();box.Clear();};
  form.Shown+=(_,_)=>{form.Activate();box.Focus();};
  form.Show();
 }
 static bool KnownEditor(string app)=>app.ToLowerInvariant() is "antigravity" or "codex" or "cursor" or "code" or "clawchat" or "blender" or "wechat" or "weixin" or "qq";
 void ApplyVoiceAction(Session x,VoiceAction action,string prior) {
  if(!x.CanWrite(session)||!Same(x)||!x.cfg.VoiceCommands)return;
  if(action==VoiceAction.Stop){Cancel();return;}
  if(Editing(x)||x.verify||x.target.Fallback||undoing||x.pending!=x.shown)return;
  var seg=Owned(x);
  if(seg==null)return;
  if(action==VoiceAction.Previous){
   if(!SimpleTail(prior??"")||!seg.Tail.EndsWith(prior,StringComparison.Ordinal))return;
   seg=seg with{Tail=prior};
  }
  UndoVoice(seg,x,physicalAction);
 }
 IEnumerable<Options> Switchable(){
  var o=Local.Current;
  return Enumerable.Range(0,4).Select(i=>Profiles.Resolve(o,i.ToString())).Concat(Profiles.List(o).Select(a=>a.Apply(o))).Where(Profiles.Has);
 }
 void SwitchAccount(){
  if(session!=null||Bridge.Check(Bridge.Settings)){Tip("请先结束听写并关闭设置。");return;}
  var current=Local.Current;
  var items=Switchable().Select(o=>new TrayMenu.Entry(Profiles.Name(o),1,()=>{
   if(session!=null||Local.Current!=current||Bridge.Check(Bridge.Settings))return;
   try{
    var next=current with{AccountId=o.AccountId,Provider=string.IsNullOrEmpty(o.AccountId)?o.Provider:current.Provider,
      CloudFallback=false,Mode=current.Mode==RecognitionMode.Offline?RecognitionMode.Auto:current.Mode};
    Local.Save(next);ApplySettings(true);Tip("当前语音账号 · "+Profiles.Name(o)+"。备用云端已关闭。");
   }catch{Tip("切换失败，请在设置中检查账号。");}
  },Dot:Profiles.Id(o)==Profiles.Id(current))).ToArray();
  var menu=new ContextMenuStrip{ShowImageMargin=false};
  foreach(var item in items)menu.Items.Add((item.Dot?"✓  ":"    ")+item.Text.Replace("&","&&"),null,(_,_)=>item.Run());
  menu.Closed+=(_,_)=>menu.Dispose();menu.Show(Cursor.Position);
 }
}
