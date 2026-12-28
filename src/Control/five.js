// Additional controls share the settings draft. The engine only receives saved options.
const tx=(zh,en)=>englishUI?en:zh;
const choices=(id,list,value)=>extraSelect(id,list.map(([v,t])=>opt(v,t,String(v)===String(value))).join(""));
const labelField=(label,control)=>'<label>'+label+control+'</label>';
const inherit=tx("跟随全局","Use global setting");
function appRoutes(){
 return [["",inherit],["local",tx("仅本地","Offline only")],
   ["message",tx("千问 · 消息模式","Qwen · Message")],["stream",tx("千问 · 流式模式","Qwen · Streaming")],
   ...names().filter(([id])=>id!=="0").map(([id,name,ok])=>[id,name+(ok?"":tx(" · 未配置"," · Not set up"))])];
}
const extraHotkeys=[["",tx("关闭","Off")]];
for(const mods of ["Ctrl+Shift","Ctrl+Alt"]){
 for(const key of [..."ABCDEFGHIJKLMNOPQRSTUVWXYZ",...Array.from({length:11},(_,i)=>"F"+(i+1))]){
  if(mods==="Ctrl+Alt"&&["F8","F9"].includes(key))continue;
  const combo=mods+"+"+key;
  extraHotkeys.push([combo,combo.replaceAll("+"," + ")]);
 }
}
const extraRow=(label,note,control)=>'<div class="row"><div class="row-info"><div class="row-title">'+label+'</div><div class="row-note">'+note+'</div></div><div class="row-control">'+control+'</div></div>';
const optionalSwitch=(id,label,note)=>extraRow(label,note,'<button type="button" class="switch" role="switch" aria-label="'+label+'" id="'+id+'"></button>');
insert(0,box("dictation-keys",tx("更多听写选项","More dictation options"),
 extraRow(tx("额外快捷键","Additional shortcut"),tx("保留 Win + H。请选择不与其他应用冲突的组合。","Win + H stays active. Avoid shortcuts used by other apps."),choices("dictation-key",extraHotkeys,""))+
 optionalSwitch("local-finish",tx("本地停听时补齐尾字","Finish offline dictation"),tx("使用内置模型时，再按 Win + H 立即停麦，短暂等待尾字。按 Esc 或继续打字可取消收尾。","With the built-in model, press Win + H again to stop capture and briefly wait for final words. Press Esc or type to cancel."))+
 optionalSwitch("finish-key",tx("单次自然收尾","Finish the last phrase"),tx("按 Ctrl + Alt + F9 停止收音，最多等 3 秒。按 Esc 立即停止。","Ctrl + Alt + F9 stops capture and waits up to 3 seconds. Esc stops immediately."))+
 optionalSwitch("keep-history",tx("最近听写","Recent dictations"),tx("托盘中查看最近 10 条，每条保留末尾 4096 个字符。仅在内存中，锁屏、关闭此选项或退出时清空。跳过搜索、兼容和敏感窗口。","View up to 10 entries in the tray, 4096 characters each. Memory only. Cleared on lock, disable or exit. Skips search, compatibility and sensitive windows."))));
$v("dictation-key").style.width="178px";
$v("dictation-key").onchange=e=>{opts().shortcut=e.target.value;updateDirty();};
$v("api-fields").insertAdjacentHTML("beforeend",optionalSwitch("api-finish",tx("停听时提交最后一段","Submit the last segment on stop"),
 tx("再按 Win + H 时停麦，将未提交的末段上传至公网 API 并等待结果。可能计费。按 Esc 可取消等待。","Press Win + H again to stop capture, upload the remaining audio to the public API and wait for results. Charges may apply. Esc cancels the wait.")));
$v("local-finish").onclick=()=>{opts().localFinish=!opts().localFinish;syncAllUI();};
$v("api-finish").onclick=()=>{opts().apiFinish=!opts().apiFinish;syncAllUI();};
$v("finish-key").onclick=()=>{opts().finishKey=!opts().finishKey;syncAllUI();};
$v("keep-history").onclick=()=>{opts().keepHistory=!opts().keepHistory;syncAllUI();};
const appStyles=[
 ["inherit",tx("自动适配","Automatic")],["plain",tx("保留全局标点","Keep global punctuation")],
 ["chat",tx("聊天 · 只留句中逗号","Chat · inner commas")],["code",tx("编程 · 技术词和句中逗号","Code · terms and inner commas")],
 ["document",tx("文档 · 正常标点","Document · full punctuation")],["search",tx("搜索 · 无自动标点","Search · no punctuation")]
];
function accountSettings(a){
 return '<details id="profile-detail"><summary>'+tx("模型偏好与专用词典","Model preferences and vocabulary")+'</summary><div class="fx-form inset">'+
 labelField(tx("听写语言","Language"),choices("a-lang",[[-1,inherit],[0,tx("中英混合","Bilingual")],[1,"English"]],a?.languageMode??-1))+
 labelField(tx("连接超时","Connect timeout"),choices("a-limit",[[0,inherit],...[1600,2800,4500].map(n=>[n,n+" ms"])],a?.timeoutMs??0))+
 '<label id="a-heat-row">'+tx("千问云端热词","Qwen cloud vocabulary")+choices("a-heat",[[-1,inherit],[0,tx("仅本机替换","Local only")],[1,tx("发送合规词条","Send eligible terms")]],a?.hotwords==null?-1:Number(a.hotwords))+'</label>'+
 labelField(tx("该账号专用词条","Account vocabulary"),'<textarea id="a-terms" class="dict-area" maxlength="39000" placeholder="type script=TypeScript">'+safe(a?.terms||"")+'</textarea>')+
 '<div class="row-note">'+tx("每行一条。开启云端热词后，千问主账号可能收到个人和应用词条。备用连接只做本机替换。","One per line. Qwen may receive personal and app terms if enabled. Fallback routes use local replacements only.")+'</div></div></details>';
}
function profileOptions(vendor,val){
 return {languageMode:+val("lang"),timeoutMs:+val("limit"),terms:val("terms"),hotwords:vendor!==0||val("heat")==="-1"?null:val("heat")==="1"};
}
let systemMic="";
const micId=()=>opts().captureId||systemMic;
const presetText=tx("设备偏好","Device profile");
function syncPreset(){
 const d=opts().devices?.find(v=>v.id===micId());
 const current=inputs?.find(v=>v.id===micId());
 $v("preset").disabled=!current&&!d;
 $v("profile-note").textContent=[current?.name,d?[(d.distance?tx("远场","Room"):tx("近场","Near")),d.gain+"%",[tx("不降噪","No filter"),tx("轻降噪","Light"),tx("标准降噪","Standard")][d.suppression]].join(" · "):inherit].filter(Boolean).join("  ·  ");
}
function changePreset(){
 const id=micId(),o=opts(),prev=o.devices?.find(v=>v.id===id);
 if(!id)return;
 if(micBusy)endMicCheck();
 const name=inputs?.find(v=>v.id===id)?.name||tx("已断开的麦克风","Disconnected microphone");
 function change(next){
  o.devices=(o.devices||[]).filter(d=>d.id!==id);
  if(next)o.devices.push(next);
  syncPreset();updateDirty();
 }
 const actions=[{label:tx("取消","Cancel"),ghost:true},{label:tx("完成","Done"),primary:true,onClick:()=>{
  const n=k=>Number($v("mic-"+k).value);
  change({id,gain:n("gain"),distance:n("distance"),speech:!!n("enhance"),suppression:n("filter"),quiet:n("silence")});
 }}];
 if(prev)actions.unshift({label:tx("恢复全局","Reset"),onClick:()=>change(null)});
 openModal(presetText,'<div class="fx-form"><strong>'+safe(name)+'</strong>'+
 labelField(tx("拾音距离","Distance"),choices("mic-distance",[[0,tx("近场 · 耳麦","Near · headset")],[1,tx("远场 · 外放","Far · speakers")]],prev?.distance??o.micMode))+
 labelField(tx("外放时突出人声","Focus on speech during playback"),choices("mic-enhance",[[1,tx("启用 Windows 语音处理","Windows speech processing")],[0,tx("常规录音","Standard capture")]],Number(prev?.speech??o.speechCapture)))+
 labelField(tx("输入增益","Input gain"),choices("mic-gain",[50,75,100,125,150,175,200].map(v=>[v,v+"%"]),prev?.gain??100))+
 labelField(tx("降噪","Noise suppression"),choices("mic-filter",[[0,tx("关闭","Off")],[1,tx("轻度","Light")],[2,tx("标准","Standard")]],prev?.suppression??(o.denoise?2:0)))+
 labelField(tx("持续安静后停止","Stop after silence"),choices("mic-silence",[[20,"20 s"],[45,"45 s"],[90,"90 s"],[0,tx("从不","Never")]],prev?.quiet??o.quietSeconds))+
 '<div class="row-note">'+tx("这台设备的偏好优先于全局设置。增益只影响 VoxH。","Overrides global settings for this microphone. Gain only affects VoxH.")+'</div></div>',actions);
}
$v("device-policy").insertAdjacentHTML("afterend",'<div class="row"><div class="row-note" id="profile-note"></div>'+button("preset",presetText)+'</div>');
$v("preset").onclick=changePreset;
$v("save-diag").insertAdjacentHTML("beforebegin",button("report-copy",tx("复制报告","Copy report")));
$v("report-copy").disabled=true;
$v("report-copy").onclick=()=>post({type:"copyReport"});
const correctionRow=document.querySelector('[data-toggle-row="learn"]');
correctionRow.insertAdjacentHTML("beforebegin",'<div class="row"><div class="row-info"><div class="row-title">'+tx("选词纠错","Teach a word")+'</div><div class="row-note">'+tx("关闭设置后，选中错词按 Ctrl + Alt + F8。确认后，下次听写生效。带 # VoxH-local: 标记的词条只在本机替换。","Close Settings, select a word and press Ctrl + Alt + F8. Confirm to use it next time. Entries marked # VoxH-local: stay on this device.")+'</div></div><button class="switch" role="switch" aria-label="'+tx("选词纠错","Teach a word")+'" id="correction-key"></button></div>');
$v("correction-key").onclick=()=>{opts().correctionKey=!opts().correctionKey;syncAllUI();};
$v("key-help").insertAdjacentHTML("beforeend",'<div id="teach-hint"><kbd>Ctrl + Alt + F8</kbd> '+tx("选词纠错","Teach a word")+'</div>');
$v("probe-note").insertAdjacentHTML("beforebegin",'<div class="row-note" id="account-stats"></div>');
function refreshAccountStats(){
 const row=state.metrics?.accounts?.[activeId()],el=$v("account-stats");
 el.hidden=!row?.count;
 if(el.hidden){el.textContent="";return;}
 const rate=Math.round(1000*(row.count-row.failed)/row.count)/10;
 const delay=row.median>0?row.median+" ms":"—";
 el.textContent=tx("近 "+row.count+" 次 · 成功率 "+rate+"% · 首字中位 "+delay+" · 失败 "+row.failed+" 次",
   "Last "+row.count+" · "+rate+"% success · Median first write "+delay+" · "+row.failed+" failed");
}
$v("test-api").textContent=tx("测试连通性","Test connection");
$v("sample-api").textContent=tx("试转写样句","Try sample");
const compareText=tx("对比模型","Compare models");
$v("probe-note").insertAdjacentHTML("afterend",'<div class="row"><div class="row-note">'+tx("用同一条合成语音对比两个已保存的账号。","Compare two saved accounts with one synthetic sample.")+'</div>'+button("compare",compareText)+'</div><div class="row-note" role="status" id="compare-results"></div>');
$v("compare").insertAdjacentHTML("afterend",button("stop-compare",tx("取消测试","Cancel test")));
$v("stop-compare").hidden=true;
$v("stop-compare").onclick=()=>post({type:"stopCompare"});
$v("compare").onclick=()=>{
 if(state.dirty)return showAlert(tx("请先保存账号和设置，再打开对比。","Save your accounts and settings before comparing."));
 if(opts().mode===1)return showAlert(tx("仅本地模式不连接云端。","Offline mode does not connect to cloud services."));
 const available=names().filter(row=>row[2]);
 if(available.length<2)return showAlert(tx("请先配置两个语音账号。","Configure at least two accounts first."));
 const id=available.some(a=>a[0]===activeId())?activeId():available[0][0],other=available.find(a=>a[0]!==id)?.[0];
 openModal(compareText,'<div class="fx-form">'+labelField(tx("账号一","First account"),choices("compare-a",available,id))+labelField(tx("账号二","Second account"),choices("compare-b",available,other))+'<div id="compare-warning" class="row-note" role="alert"></div>'+
 '<div class="row-note">'+tx("依次把 2.73 秒的合成语音「今天测试语音输入」发给两个账号，各一次，可能计费。不会启动麦克风或发送词典。结果仅供本次参考。","Each account receives one synthetic 2.73 s Mandarin sample. Charges may apply. No microphone or personal vocabulary. This is one sample only.")+'</div></div>',
 [{label:tx("取消","Cancel")},{label:tx("确认并测试","Test both"),primary:true,close:false,onClick:()=>{
   const ids=[$v("compare-a").value,$v("compare-b").value];
   if(ids[0]===ids[1]){
     $v("compare-warning").textContent=tx("请选择两个不同的账号。","Choose two different accounts.");return;
   }
   closeModal();$v("compare").disabled=true;$v("stop-compare").hidden=false;$v("compare-results").textContent=tx("正在依次识别样本…","Testing in order…");
   post({type:"compare",ids});
 }}]);
};
function refreshFive(){
 $v("dictation-key").value=opts().shortcut||"";
 setFlag("local-finish",opts().localFinish);setFlag("api-finish",opts().apiFinish);
 setFlag("finish-key",opts().finishKey);setFlag("keep-history",opts().keepHistory);
 setFlag("correction-key",opts().correctionKey);$v("teach-hint").hidden=!opts().correctionKey;
 syncPreset();syncUpdates();refreshAccountStats();
}
function fiveMessage(msg){
 if(msg.type==="reportCopy"){
   $v("report-copy").textContent=msg.ok?tx("已复制","Copied"):tx("请重试","Try again");return true;
 }
 if(msg.type==="modelResults"){
   $v("compare").disabled=false;$v("stop-compare").hidden=true;
   const result=$v("compare-results");result.replaceChildren();
   for(const row of msg.results){
     const line=document.createElement("div");
     line.textContent=row.name+" · "+(row.ms>0?tx("首字 ","First text ")+row.ms+" ms · "+row.text:tx("未完成","Incomplete"));
     result.appendChild(line);
   }
   if(msg.cancelled)result.append(tx("测试已停止，已发送的请求仍可能计费。","Stopped. Requests already sent may still be billed."));
   return true;
 }
 return updateMessage(msg);
}

const channel=tx("版本与下载","Releases & downloads");
let getting=false;
const toggle5=(id,title,note)=>'<div class="row"><div class="row-info"><div class="row-title">'+title+'</div><div class="row-note">'+note+'</div></div><button class="switch" role="switch" id="'+id+'" aria-label="'+title+'"></button></div>';
insert(5,box("releases",channel,toggle5("gh-check",tx("启动时查看 GitHub 新版本","Check GitHub at startup"),tx("仅提醒。仅本地模式暂停联网检查。","Notify only. Paused in offline mode."))+
 '<div class="row"><div class="row-title">'+tx("更新通道","Channel")+'</div>'+choices("release-channel",[[0,tx("稳定版","Stable")],[1,tx("包含预览版","Include previews")]],0)+'</div>'+
 '<div class="row-note" role="status" id="release-hint"></div><div id="release-list"></div>',button("check-gh",tx("查看版本","Check now"))));
const installUpdate=document.querySelector('[data-toggle-row="autoUpdate"]');
installUpdate.querySelector(".row-title").textContent=tx("启动时检查安装更新源","Check installation feed at startup");
$v("releases").append(installUpdate);
const hint=text=>$v("release-hint").textContent=text;
function syncUpdates(){
 setFlag("gh-check",!!opts().gitHubUpdates);
 $v("release-channel").value=opts().previewUpdates?"1":"0";
}
$v("gh-check").onclick=()=>{opts().gitHubUpdates=!opts().gitHubUpdates;syncAllUI();};
$v("release-channel").onchange=e=>{
 opts().previewUpdates=e.target.value==="1";updateDirty();$v("release-list").replaceChildren();hint("");
};
function openDownloads(){
 if(getting)return;
 jump(5,"releases");
 $v("check-gh").click();
}
$v("check-gh").onclick=()=>{
 if(state.preview||getting)return;
 if(opts().mode===1)return hint(tx("仅本地模式暂停联网检查。","Online checks are paused in offline mode."));
 $v("release-list").replaceChildren();hint(tx("正在查看 GitHub…","Checking GitHub…"));
 $v("check-gh").disabled=$v("release-channel").disabled=true;
 post({type:"findReleases",preview:!!opts().previewUpdates});
};
function showReleases(list){
 const entry=$v("release-list");
 if(!list?.length)return;
 entry.innerHTML='<div class="row">'+choices("which-release",list.map((r,i)=>[i,r.version+(r.preview?tx(" · 预览"," · Preview"):"")+(r.skipped?tx(" · 已跳过"," · Skipped"):"")]),0)+button("notes-btn",tx("更新说明","Read notes"))+'</div>';
 $v("notes-btn").onclick=()=>{
   const item=list[Number($v("which-release").value)];
   const labels={"Setup.exe":tx("安装包","Setup"),"win-x64.zip":tx("完整便携版","Portable"),"Lite-win-x64.zip":"Lite"};
   const preferred=!item.newer&&item.files.includes("win-x64.zip")?"win-x64.zip":item.files[0];
   const actions=[{label:tx("关闭","Close"),ghost:true},{label:tx("下载并校验","Download & verify"),primary:true,onClick:()=>{
    if(opts().mode===1)return;
    getting=true;hint(tx("开始下载…","Starting…"));$v("release-list").hidden=true;
    $v("check-gh").disabled=$v("release-channel").disabled=true;$v("stop-gh").hidden=false;
    post({type:"downloadRelease",version:item.version,edition:$v("which-file").value});
   }}];
   if(item.newer)actions.unshift({label:tx("跳过此版","Skip version"),onClick:()=>post({type:"skipVersion",version:item.version})});
   openModal("VoxH "+item.version,'<div class="fx-form">'+choices("which-file",item.files.map(f=>[f,labels[f]]),preferred)+
      '<div class="row-note">'+tx("按 GitHub SHA-256 校验。只保存，不运行。要回退，请将旧版便携包解压到新目录，退出当前引擎后启动。","Checked against GitHub SHA-256. Saves only. To roll back, extract a previous portable build to a new folder and quit the current engine first.")+'</div><div id="release-notes">'+safe(item.notes)+'</div></div>',actions);
 };
}
$v("release-hint").insertAdjacentHTML("afterend",button("stop-gh",tx("取消下载","Cancel download")));
$v("stop-gh").hidden=true;$v("stop-gh").onclick=()=>post({type:"stopDownload"});
function updateMessage(msg){
 if(msg.type==="openUpdates"){openDownloads();return true;}
 if(msg.type==="availableVersions"){
   $v("check-gh").disabled=$v("release-channel").disabled=false;
   hint(msg.error?tx("暂时无法检查。请结束听写，确认已保存联网模式并检查网络。","Check failed. Stop dictation and check your saved network mode and connection."):
      msg.list.some(r=>r.newer)?tx("有可用新版本。","Update available."):tx("当前通道暂无更高版本。","No newer release on this channel."));
   showReleases(msg.list);return true;
 }
 if(msg.type==="releaseProgress"){hint(tx("正在下载 ","Downloading ")+msg.value+"%");return true;}
 if(msg.type==="releaseSkipped"){hint(tx("下次启动不再提醒这个版本。","This release will be skipped at startup."));return true;}
 if(msg.type==="releaseSaved"){
   getting=false;$v("stop-gh").hidden=true;$v("release-list").hidden=false;
   $v("check-gh").disabled=$v("release-channel").disabled=false;
   hint(msg.ok?tx("已保存，SHA-256 校验通过。","Saved and verified (SHA-256)."):msg.cancelled?tx("已取消。","Cancelled."):msg.conflict?tx("请使用原文件名并选择没有同名文件的目录。","Keep the original filename and choose an empty location."):tx("下载或校验失败，未替换原文件。","Download or verification failed. Original files are intact."));
   return true;
 }
 return false;
}
