
// Only the profile metadata enters options. Passwords stay in separate save drafts.
const $v=id=>document.getElementById(id), opts=()=>state.options;
const accountKeys=Object.create(null);
let practiceAfterSave=false,commandDefaults="",micBusy=false,chosen="local",wizardStep=0;
const safe=v=>esc(String(v)).replaceAll('"',"&quot;").replaceAll("'","&#39;");
const button=(id,t)=>`<button type="button" class="btn btn-secondary mini" id="${id}">${t}</button>`;
const box=(id,t,body,tools="")=>`<div class="section" id="${id}"><div class="section-head"><span class="section-title">${t}</span><div class="fx-tools">${tools}</div></div>${body}</div>`;
const insert=(i,content)=>document.querySelector('.page[data-page="'+i+'"]').insertAdjacentHTML('beforeend',content);
const opt=(v,t,selected)=>`<option value="${safe(v)}" ${selected?"selected":""}>${safe(t)}</option>`;
const extraSelect=(id,html)=>`<select class="input" id="${id}">${html}</select>`;
const guid=()=>Array.from(crypto.getRandomValues(new Uint8Array(16)),v=>v.toString(16).padStart(2,"0")).join("");
function setupHelp(el,vendor){
 el.hidden=vendor===3;
 el.textContent=vendor===1?"接入说明 ↗":"获取密钥 ↗";
 el.onclick=()=>post({type:"keyHelp",vendor});
}
const englishUI=document.documentElement.lang==="en";
const languageLabel=englishUI?"简体中文":"English";
function changeLanguage(){
 if(!state.preview&&(getting||!$v("stop-compare").hidden||$v("test-api").disabled))return showAlert(tx("请先结束测试或下载。","Finish the test or download first."));
 if(state.dirty&&!state.preview){showAlert("先保存更改再切换界面语言。");return;}
 post({type:"displayLanguage",english:!englishUI});
}
$v("language-switch").textContent=languageLabel;
$v("language-switch").onclick=changeLanguage;
let localRevision=0;
function resetLocalProbe(){
 localRevision++;
 $v("test-local-note").textContent="使用静音样本测试，不会开启麦克风。";
 updateApiTarget();
}
for(const [id,key] of [["server-url","serverUrl"],["server-model","serverModel"]])
 $v(id).oninput=e=>{opts()[key]=e.target.value.trim();resetLocalProbe();updateDirty();};
$v("server-key").oninput=()=>{state.removeServerKey=false;$v("remove-server-key").textContent="移除本地密钥";resetLocalProbe();updateDirty();};
$v("remove-server-key").onclick=()=>{
 resetLocalProbe();state.removeServerKey=!state.removeServerKey;$v("server-key").value="";
 $v("server-key").placeholder=state.removeServerKey?"待移除":"";
 $v("remove-server-key").textContent=state.removeServerKey?"撤销移除":"移除本地密钥";updateDirty();
};
$v("test-local").onclick=()=>{
 if(state.preview||opts().mode===3)return;
 setProbeBusy(true);$v("test-local-note").textContent="正在连接…";
 post({type:"testLocal",revision:localRevision,options:opts(),serverKey:$v("server-key").value,removeServerKey:!!state.removeServerKey});
};
function updateApiTarget(){
 const url=opts().apiUrl||"";
 let target=tx("支持域名、/v1 或完整转写地址。聊天接口不适用。","Use a base URL, /v1 or full transcription URL. Chat endpoints are not supported.");
 if(url){
  try{
   const u=new URL(url);
   if(u.protocol!=="https:"||/[?#@\\|\s]/.test(url))throw Error();
   const path=u.pathname.replace(/\/+$/,"");
   if(!path||/\/v1$/i.test(path))u.pathname=(path||"/v1")+"/audio/transcriptions";
   target="POST "+u.href;
  }catch{target=tx("请填写 HTTPS 地址，密钥单独填写。","Enter an HTTPS address. Keep credentials separate.");}
 }
 $v("api-target").textContent=target;
 $v("test-api-note").textContent=tx("连通测试发送 1 秒静音，样句测试发送合成中文。两项均可能计费。","Connectivity sends 1 s of silence. The sample uses synthetic Mandarin. Both may be billed.");
}
$v("open-api").onclick=()=>{
 document.querySelector('[data-seg="mode"] [data-val="3"]').click();
 $v("api-url").scrollIntoView({block:"center"});$v("api-url").focus();
};
for(const [id,k] of [["api-url","apiUrl"],["api-model","apiModel"]])
 $v(id).oninput=e=>{opts()[k]=e.target.value.trim();localRevision++;updateApiTarget();updateDirty();};
$v("api-key").oninput=()=>{localRevision++;state.removeApiKey=false;$v("remove-api-key").textContent="移除密钥";updateApiTarget();updateDirty();};
$v("remove-api-key").onclick=()=>{
 localRevision++;state.removeApiKey=!state.removeApiKey;$v("api-key").value="";
 $v("api-key").placeholder=state.removeApiKey?"待移除":"已保存，留空沿用";
 $v("remove-api-key").textContent=state.removeApiKey?"撤销移除":"移除密钥";updateApiTarget();updateDirty();
};
function setProbeBusy(busy){
 for(const id of ["test-local","test-api","sample-api"])$v(id).disabled=busy;
}
function probeApi(sample){
 if(state.preview||opts().mode!==3||$v("test-api").disabled)return;
 setProbeBusy(true);
 $v("test-api-note").textContent=sample?tx("正在试转写中文样句…","Transcribing sample…"):"正在连接…";
 post({type:"testLocal",api:true,sample,revision:localRevision,options:opts(),serverKey:$v("api-key").value,removeServerKey:!!state.removeApiKey});
}
$v("test-api").onclick=()=>probeApi(false);
$v("sample-api").onclick=()=>{
 if(opts().mode!==3)return;
 const revision=localRevision;
 openModal(tx("试转写中文样句","Transcribe a sample"),
  '<div class="fx-form"><div>'+tx("向下方服务发送一次 2.73 秒的合成语音「今天测试语音输入」。可能计费。不会打开麦克风或发送个人词典。","Send a 2.73 s synthetic Mandarin sample (“今天测试语音输入”) once. Charges may apply. No microphone or personal vocabulary.")+'</div>'+
  '<div class="row-note" style="overflow-wrap:anywhere">'+safe($v("api-target").textContent)+'</div><div>'+safe(opts().apiModel||"")+'</div></div>',
  [{label:tx("取消","Cancel")},{label:tx("发送样句","Send sample"),primary:true,onClick:()=>{
   if(revision===localRevision)probeApi(true);
  }}]);
};
function sampleResult({status,ms,text}){
 const label=status==="match"?tx("样句匹配","Sample matched"):
  status==="empty"?tx("已连接，但未返回文字","Connected, no transcript"):tx("与样句不一致","Different transcript");
 return label+" · "+ms+" ms"+(text?" · "+text:"");
}
let defaultMaps=[];
function effectiveLanguage(){
 const o=opts(),lang=o.accounts?.find(a=>a.id===o.accountId)?.languageMode;
 return o.mode!==1&&o.mode!==3&&lang>=0?lang:o.speechLanguage;
}
function updateCommandLanguage(){
 commandDefaults=defaultMaps[effectiveLanguage()];
 $v("commands-map").value=opts().commandMap||commandDefaults;
}
const baseSection=$v("provider-note").closest(".section");
baseSection.insertAdjacentHTML("beforebegin",box("account-panel","当前账号",`
 <div class="row"><div class="row-info" style="flex:1"><select aria-label="当前账号" class="input" id="active-account"></select></div>
 <div class="fx-tools">${button("account-help","获取密钥")}${button("inspect-account","测试连接")}${button("edit-account","编辑")}</div></div>
 <div class="row-note" id="probe-note" role="status"></div>
 <div class="row"><div class="row-info"><div class="row-title">按顺序尝试备用云端</div>
 <div class="row-note">仅自动模式。主账号发送音频前连接失败时，按顺序尝试已选账号。备用账号共享剩余时间，超时后停止尝试。已发出的音频不会转给其他云端。</div></div>
 <button class="switch" id="backup-enable" role="switch" aria-label="备用云端"></button></div>
 <div id="backup-area"></div>`,button("new-account","＋ 添加账号")));
baseSection.querySelector(".section-title").textContent="内置服务";
insert(5,box("diagnosis","诊断与反馈",`
 <p class="row-note">检查已保存的配置和本机状态，不录音，不发起识别。导出内容不含录音、密钥、词典或窗口标题。</p>
 <div class="row"><div class="row-info"><div class="row-title">输入框兼容性</div><div class="row-note" id="field-result" role="status">点击后请在 3 秒内切到目标输入框。只检查焦点，不写入文字。</div></div>${button("inspect-field","检测输入框")}</div>
 <div class="diag-list" id="diag-results"></div>
 <div class="row fx-tools">${button("run-diag","运行诊断")}${button("save-diag","导出报告")}${button("write-test","打开试写窗口")}</div>`));
insert(4,box("phrases","语音快捷短语",`
 <div class="row"><div class="row-info"><div class="row-title">用一句口令输入常用文字</div>
 <div class="row-note">单独说出口令，定稿后只插入文字，不发送。仅在可确认的编辑框中生效。</div></div>
 <button id="phrases-enable" class="switch" role="switch" aria-label="语音快捷短语"></button></div>
 <div id="phrase-body" hidden>
 <div class="row-note">每行填写「口令=文字」。短语保存在本机设置中，请勿填写密码或密钥。</div>
 <textarea id="phrases-map" class="dict-area" aria-label="快捷短语列表" placeholder="检查项目=检查相关功能，修复问题后运行测试" maxlength="55000" spellcheck="false"></textarea>
 <div class="row fx-tools"><input class="input" style="flex:1" id="phrase-trial" maxlength="60" placeholder="输入口令，在本机试一下" aria-label="试用口令">${button("try-phrase","预览文字")}</div>
 <div id="phrase-result" role="status" class="row-note" style="overflow-wrap:anywhere;white-space:pre-wrap"></div>
 </div>`));
$v("phrases-enable").onclick=()=>{opts().quickPhrases=!opts().quickPhrases;syncAllUI(true);};
$v("phrases-map").oninput=e=>{opts().phraseMap=e.target.value;$v("phrase-result").textContent="";updateDirty();};
$v("phrase-trial").oninput=()=>{$v("phrase-result").textContent="";};
$v("try-phrase").onclick=()=>post({type:"tryPhrase",word:$v("phrase-trial").value,options:opts()});
insert(4,box("scope-section","应用词典与输入权限",`
 <div class="row-note">可单独设置听写方式和词典。应用词典优先于通用规则。禁止听写也会拦截文字恢复。</div>
 <div id="scope-list"></div>`,button("new-scope","＋ 添加应用")));
insert(2,box("voice-section","语音编辑指令",`
 <div class="row"><div class="row-info"><div class="row-title">识别单独说出的口令</div>
 <div class="row-note">等一句话结束后再说口令。只在确认焦点的输入框生效，终端和远程窗口不执行。换行不会模拟 Enter。撤销只处理可核验的连续听写文字。</div></div>
 <button class="switch" id="commands-enable" role="switch" aria-label="语音指令"></button></div>
 <div id="commands-body"><textarea class="dict-area" id="commands-map" aria-label="自定义语音口令" maxlength="3000" spellcheck="false"></textarea>
 <div class="row-note">每行一个「口令=动作」。可用动作有换行、下一段、逗号、左括号、右括号、删上句、撤销、停止。</div>
 ${button("default-commands","恢复默认口令")}</div>`));
// The engraving is generated once. Only four small layers move while visible.
// It is decorative and never reads microphone samples.
const strip=document.querySelector(".shortcut-strip");
const print=strip.querySelector(".voice-print");
const keys=strip.querySelector(".keys");
const reduced=matchMedia("(prefers-reduced-motion: reduce)");
function impression(side,layer){
 const svg=document.createElementNS("http://www.w3.org/2000/svg","svg");
 svg.setAttribute("viewBox","0 0 240 100");
 svg.setAttribute("preserveAspectRatio","none");
 const dots=Array.from({length:5},()=>"");
 const bell=(x,center,width)=>Math.exp(-(((x-center)/width)**2));
 for(let i=0;i<=84;i++){
   const u=i/84,p=u*12+side*2.5+layer*.8;
   const a=(.18+bell(u,.52+side*.07,.27)*.7+bell(u,.26,.1)*.26);
   for(let j=-8;j<=8;j++){
     const v=j/8;
     const wave=Math.sin(p+v*.93)*14+Math.cos(2.16*p-v*.36)*5;
     const y=50+(v*(21+5*Math.cos(p*1.47))+wave)*a+layer*3;
     const shade=Math.round(4*Math.min(1,(1-Math.abs(v)*.84)*a*(1+.43*Math.sin(v*3+p))));
     const step=layer?2:1;
     if(i%step||layer&&j%step)continue;
     dots[shade]+="M"+(i*2.85).toFixed(2)+" "+y.toFixed(2)+"h.01";
   }
 }
 for(let k=0;k<dots.length;k++){
   const ink=document.createElementNS(svg.namespaceURI,"path");
   ink.setAttribute("d",dots[k]);ink.setAttribute("stroke-width",String(.78+k*.25));
   ink.setAttribute("opacity",String(.22+k*.19));
   svg.append(ink);
 }
 return svg;
}
for(const side of [0,1]){
 const wing=document.createElement("div");wing.className="wing";
 wing.append(impression(side,0),impression(side,1));print.append(wing);
}
const waveToggle=strip.querySelector(".wave-toggle");
waveToggle.onclick=()=>{
 const paused=strip.classList.toggle("still");
 waveToggle.title=paused?"继续动画":"暂停动画";
 waveToggle.setAttribute("aria-label",waveToggle.title);
 waveToggle.querySelector("path").setAttribute("d",paused?"M5 3.5 12 8 5 12.5Z":"M5 3v10M11 3v10");
};
const watchArt=new IntersectionObserver(entries=>strip.classList.toggle("offstage",!entries[0].isIntersecting));
watchArt.observe(strip);
document.addEventListener("visibilitychange",()=>strip.classList.toggle("sleep",document.hidden));
keys.onclick=()=>{
 const help=$v("key-help");
 const settings=strip.parentElement.querySelectorAll(".section");
 const oldY=settings[0].getBoundingClientRect().top;
 help.hidden=!help.hidden;
 keys.setAttribute("aria-expanded",String(!help.hidden));
 if(!reduced.matches){
    const dy=oldY-settings[0].getBoundingClientRect().top;
    for(const section of settings){
      section.getAnimations().forEach(a=>a.cancel());
      section.animate([{transform:"translateY("+dy+"px)"},{transform:"none"}],{duration:245,easing:"cubic-bezier(.22,.8,.27,1)"});
    }
    if(!strip.classList.contains("still"))for(const wing of print.children){
      wing.getAnimations().forEach(a=>a.cancel());
      wing.animate([{scale:"1 1"},{scale:"1 1.26",offset:.35},{scale:"1 1"}],{duration:680,easing:"ease-out"});
    }
    for(const [i,key] of [...keys.querySelectorAll(".key-cap")].entries()){
      key.getAnimations().forEach(a=>a.cancel());
      key.animate([{transform:"translateY(0)"},{transform:"translateY(4px)",offset:.22},{transform:"translateY(4px)",offset:.48},{transform:"translateY(-.6px)",offset:.83},{transform:"translateY(0)"}],{duration:330,delay:i*60,easing:"ease-out"});
    }
 }
};
const toolsList=document.createElement("div");
toolsList.className="tools-list";
for(const [id,label,path] of [
 ["go-rules","按应用设置","M3 4h7v7H3zM14 4h7v7h-7zM3 15h7v6H3zM17.5 14v7M14 17.5h7"],
 ["go-diag","运行诊断","M2 12h5l3-8 4 16 3-8h5"],
 ["welcome-again","使用引导","M3 5q5-2 9 1 4-3 9-1v14q-5-2-9 1-4-3-9-1ZM12 6v14"]
]){
 const el=document.createElement("button");
 el.type="button";el.id=id;el.className="nav-item";
 el.innerHTML='<svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.65" stroke-linecap="round" stroke-linejoin="round"><path d="'+path+'"/></svg>'+label;
 toolsList.append(el);
}
document.querySelector(".nav-scroll").append(toolsList);
function jump(i,id){switchTab(i);$v(id).scrollIntoView({block:"start"});}
$v("go-mic").onclick=()=>{switchTab(5);$v("device-id").focus();};
$v("go-rules").onclick=()=>jump(4,"scope-section");
$v("go-diag").onclick=()=>{jump(5,"diagnosis");$v("run-diag").click();};
$v("run-diag").onclick=()=>post({type:"diagnostics"});
$v("save-diag").onclick=()=>post({type:"diagnostics",export:true});
$v("inspect-field").onclick=()=>{
 $v("inspect-field").disabled=true;
 $v("field-result").textContent="请在 3 秒内点到目标输入框，保持焦点约 2 秒，再回来查看结果。";
 post({type:"inspect-field"});
};
$v("write-test").onclick=()=>post({type:"practice"});
const activeId=()=>opts().accountId||String(opts().provider);
function names(){
 const list=vendors.map((name,i)=>[String(i),name+" · 默认",drafts[i]?.remove!==true&&(!!state.keyStatus[i]||typeof drafts[i]==="string")]);
 for(const a of opts().accounts||[])list.push([a.id,a.name+" · "+vendors[a.vendor],true]);
 return list;
}
function refreshProfile(){
 const o=opts(), active=activeId(),accounts=names(),a=o.accounts?.find(a=>a.id===active);
 if(commandDefaults!==defaultMaps[effectiveLanguage()])updateCommandLanguage();
 if($v("active-account").value!==active)$v("probe-note").textContent="";
 $v("active-account").innerHTML=accounts.map(([id,t,ok])=>opt(id,t+(ok?"":" · 未配置"),id===active)).join("");
 $v("edit-account").style.display=a?"":"none";
 baseSection.hidden=!!a;
 setupHelp($v("account-help"),a?.vendor??o.provider);
 if(a){
    const q=a.vendor===0;
    for(const id of ["dialect","sendWords","micMode"]){
      const row=document.querySelector('[data-toggle-row="'+id+'"]')||document.querySelector('[data-seg="'+id+'"]')?.closest(".row");
      if(row)row.classList.toggle("disabled",!q||(id==="dialect"&&effectiveLanguage()===1));
    }
    state.configured=true;
    if(o.mode!==1&&o.mode!==3)$v("status-text").textContent=(o.mode===0?"自动切换":"仅云端")+" · "+a.name;
 }
 $v("backup-enable").disabled=o.mode!==0;
 setFlag("backup-enable",o.cloudFallback&&o.mode===0);
 const backups=o.backups||[];
 const area=$v("backup-area");area.hidden=!(o.mode===0&&o.cloudFallback);
 if(!area.hidden){
   const other=accounts.filter(([id,t,ok])=>id!==active&&ok&&!backups.includes(id));
   area.innerHTML=backups.map((id,i)=>`<div class="row"><span>${i+1}. ${safe(accounts.find(a=>a[0]===id)?.[1]||"失效账号")}</span><div class="fx-tools">${i?button("up"+i,"上移"):""}${button("del"+i,"移除")}</div></div>`).join("")+
    extraSelect("backup-add",opt("",other.length?"选择备用账号…":"没有其他已配置的账号",true)+other.map(([id,t])=>opt(id,t)).join(""));
   backups.forEach((id,i)=>{if(i)$v("up"+i).onclick=()=>{[backups[i-1],backups[i]]=[id,backups[i-1]];syncAllUI(true);};$v("del"+i).onclick=()=>{backups.splice(i,1);syncAllUI(true);};});
   $v("backup-add").onchange=e=>{if(e.target.value)backups.push(e.target.value);syncAllUI(true);};
 }
 setFlag("phrases-enable",o.quickPhrases);$v("phrase-body").hidden=!o.quickPhrases;
 setFlag("commands-enable",o.voiceCommands);$v("commands-body").hidden=!o.voiceCommands;
}
function setFlag(id,value){$v(id).classList.toggle("on",!!value);$v(id).setAttribute("aria-checked",String(!!value));}
function selectAccount(id){
 const o=opts();
 o.accountId=id.length===1?"":id;if(!o.accountId)o.provider=Number(id);
 o.backups=o.backups.filter(b=>b!==id);o.cloudFallback=false;
 showDraft();syncAllUI(true);scheduleTryRule(true);
}
$v("active-account").onchange=e=>selectAccount(e.target.value);
$v("backup-enable").onclick=()=>{opts().cloudFallback=!opts().cloudFallback;syncAllUI(true);};
function testService(){
 if(opts().mode===1)return showAlert(tx("仅本地模式不连接云端。","Offline mode does not connect to cloud services."));
 const id=activeId(),o=opts(),key=o.accountId?accountKeys[id]:drafts[o.provider];
 if(key?.remove){$v("probe-note").textContent="该密钥待移除";return;}
 const profile=o.accounts.find(a=>a.id===id);
 const target=profile?.vendor===3?profile.url:!profile&&o.provider===3?o.customUrl:vendors[profile?.vendor??o.provider];
 openModal("测试连接","将使用该账号的密钥连接 "+safe(target)+"，只验证实时连接握手，不录音、不发送文本。",[
 {label:"取消",ghost:true},{label:"连接",primary:true,onClick:()=>{
 $v("probe-note").textContent="正在连接…";$v("inspect-account").disabled=true;
 post({type:"testService",id,options:o,key:key||""});}}]);
}
$v("inspect-account").onclick=testService;
function accountForm(a){
 const o=opts(), id=a?.id||guid(), v=a?.vendor??o.provider;
 const html=`<div class="fx-form"><label>账号名称<input class="input" id="a-name" maxlength="36" placeholder="例如  工作账号" value="${safe(a?.name||"")}"></label>
 <label>服务${extraSelect("a-vendor",vendors.map((t,i)=>opt(i,t,i===v)).join(""))}</label>
 <label id="a-stream-wrap">千问模型${extraSelect("a-stream",opt(0,"Message",!a?.streaming)+opt(1,"Streaming",a?.streaming))}</label>
 <div id="a-custom" class="fx-form"><label>协议${extraSelect("a-proto",["Deepgram · Token","Deepgram · Bearer","豆包 · API Key"].map((t,i)=>opt(i,t,i===(a?.protocol||0))).join(""))}</label>
 <input id="a-url" class="input" placeholder="wss://… 完整地址，不带参数" value="${safe(a?.url||"")}">
 <input id="a-model" class="input" placeholder="模型或资源 ID" value="${safe(a?.model||"")}"></div>
 ${accountSettings(a)}
 <label>API Key<input id="a-key" class="input" type="password" autocomplete="off" maxlength="512" placeholder="${a?"留空沿用原密钥":"输入此账号的密钥"}"></label>
 <div class="row-note" id="a-error">修改服务后需要重新填入密钥。保存设置后生效。</div></div>`;
 const controls=[{label:"取消",ghost:true},{label:"使用此账号",primary:true,close:false,onClick:()=>{
   const val=n=>$v("a-"+n).value.trim(),vendor=Number(val("vendor"));
   const next={id,name:val("name"),vendor,...profileOptions(vendor,val),streaming:vendor===0&&val("stream")==="1",protocol:vendor===3?Number(val("proto")):0,url:vendor===3?val("url"):"",model:vendor===3?val("model"):""};
   const warn=t=>$v("a-error").textContent=t;
   const used=new Set();
   for(const raw of next.terms.split("\n")){
     const line=raw.trim();if(!line||line.startsWith("#"))continue;
     const pair=line.split("=").map(t=>t.trim()),key=pair[0].toLowerCase();
     if(pair.length>2||pair.some(t=>!t||t.length>64)||used.has(key)||used.size>=300){
       $v("profile-detail").open=true;$v("a-terms").focus();
       return warn(tx("请检查账号词条。每行一条，原词不能重复。","Check vocabulary. Use one unique source per line."));
     }
     used.add(key);
   }
   if(!next.name||o.accounts.some(x=>x.id!==id&&x.name===next.name))return warn("请填写唯一的账号名称。");
   if(vendor===3&&(!/^wss:\/\/[^?#@\s]+$/i.test(next.url)||!/^[a-zA-Z0-9._-]{1,100}$/.test(next.model)))return warn("请检查 WSS 地址及模型名称。");
   const changed=!a||["vendor","url","model","protocol"].some(k=>next[k]!==a[k]);
   if((changed||val("key"))&&!/^[!-~]{8,512}$/.test(val("key")))return warn("请重新填写此服务对应的密钥。");
   if(val("key"))accountKeys[id]=val("key");
   o.accounts=a?o.accounts.map(x=>x.id===id?next:x):[...o.accounts,next];
   closeModal();
   if(activeId()===id){syncAllUI(true);scheduleTryRule(true);}
   else selectAccount(id);
 }}];
 if(a)controls.unshift({label:"删除",ghost:true,close:false,onClick:()=>o.appRules.some(r=>r.route===id)?
   showAlert(tx("请先在应用规则里移除此账号的引用。","Remove this account from app rules first.")):
   openModal("删除账号","保存设置后删除「"+safe(a.name)+"」和对应的本地密钥。",[{label:"取消"},{label:"删除",primary:true,onClick:()=>{
   delete accountKeys[id];o.accounts=o.accounts.filter(x=>x.id!==id);o.backups=o.backups.filter(b=>b!==id);selectAccount(String(o.provider));}}])});
 openModal(a?"编辑语音账号":"添加语音账号",html,controls);
 const show=()=>{$v("a-heat-row").hidden=$v("a-vendor").value!=="0";$v("a-stream-wrap").hidden=$v("a-vendor").value!=="0";$v("a-custom").hidden=$v("a-vendor").value!=="3";};
 show();$v("a-key").value=accountKeys[id]||"";
 for(const id of ["a-vendor","a-url","a-model","a-proto"])$v(id).oninput=()=>{$v("a-key").value="";show();};
}
$v("new-account").onclick=()=>accountForm(null);
$v("edit-account").onclick=()=>accountForm(opts().accounts.find(x=>x.id===activeId()));

const scopeLabels={auto:"跟随全局",strict:"严格检测",compat:"兼容模式",block:"禁止听写"};
const scopeInputs={inherit:"跟随全局",continuous:"连续模式",single:"单条模式"};
const scopeInputNotes={
 inherit:"使用「输入习惯」中的回车、退格、点击发送和切换输入框设置。",
 continuous:"退格后继续。按 Enter、Ctrl + Enter 或点击发送后，须确认原输入框才继续。同窗口换框须确认新框可编辑。终端等敏感应用仅支持退格后继续。",
 single:"按 Enter 或 Ctrl + Enter、点击发送或切换输入框时停止。按 Shift + Enter 或检测到用回车选词时，可在原输入框继续。终端等敏感窗口仍会停止。退格跟随全局设置。"
};
function drawScopes(){
 syncLearning(opts());
 const rules=opts().appRules;
 const select=$v("trial-profile"),previous=select.value;
 select.querySelectorAll("[data-scope]").forEach(el=>el.remove());
 const defaults=new Set(Array.from(select.options,o=>o.value.toLowerCase()));
 for(const rule of rules){
   if(!rule.enabled||defaults.has(rule.process.toLowerCase()))continue;
   const item=new Option(rule.process,rule.process);
   item.dataset.scope="1";
   select.add(item);
 }
 select.value=previous;
 if(select.selectedIndex<0)select.selectedIndex=0;
 if($v("inp-trial").value)scheduleTryRule();
 const countLabel=words=>{
   const n=words.split(/\n/).filter(t=>t.trim()&&!t.startsWith("#")).length;
   return englishUI?n+(n===1?" rule":" rules"):n+" 条规则";
 };
 $v("scope-list").innerHTML=rules.map((r,i)=>`<div class="row"><div class="row-info"><div class="row-title">${safe(r.process)}</div><div class="row-note">${r.enabled?scopeLabels[r.mode]:"已暂停"} · ${countLabel(r.words)} · ${safe(appStyles.find(a=>a[0]===(r.style||"inherit"))?.[1]||"")}</div></div><div class="fx-tools">${button("scopeToggle"+i,r.enabled?"暂停":"启用")}${button("scopeEdit"+i,"编辑")}</div></div>`).join("");
 rules.forEach((r,i)=>{$v("scopeToggle"+i).onclick=()=>{r.enabled=!r.enabled;drawScopes();updateDirty();};$v("scopeEdit"+i).onclick=()=>scopeForm(i);});
 const labels=new Map(appRoutes());
 rules.forEach((r,i)=>{
   const row=$v("scopeEdit"+i).closest(".row").querySelector(".row-note");
   if(r.input==="continuous"||r.input==="single")row.textContent+=" · "+scopeInputs[r.input];
   if(r.route)row.textContent+=" · "+(labels.get(r.route)||tx("请检查账号","Check account"));
   if(r.process.toLowerCase()==="codex"&&rules.some(x=>x.enabled&&x.process.toLowerCase()==="chatgpt"&&["block","strict"].includes(x.mode)))
    row.textContent+=tx(" · 同时遵守 ChatGPT 的限制"," · ChatGPT restrictions also apply");
 });
}
function scopeForm(i){
 const all=opts().appRules, r=all[i]||{process:"",mode:"auto",words:"",enabled:true};
 const actions=[{label:"取消",ghost:true},{label:"完成",primary:true,close:false,onClick:()=>{
    const p=$v("scope-name").value.trim().replace(/\.exe$/i,"");
    if(!p||/[\\\/:*?"<>|]/.test(p)||all.some((x,j)=>i!==j&&x.process.toLowerCase()===p.toLowerCase())){$v("scope-message").textContent="请使用不重复的进程名，不带路径。";return;}
    const next={process:p,style:$v("scope-style").value,mode:$v("scope-mode").value,input:$v("scope-input").value,route:$v("scope-route").value,words:$v("scope-words").value,enabled:r.enabled};
    if(i<0)all.push(next);else all[i]=next;
    closeModal();drawScopes();updateDirty();
 }}];
 if(i>=0)actions.unshift({label:"删除",ghost:true,onClick:()=>{all.splice(i,1);drawScopes();updateDirty();}});
 openModal("应用规则",`<div class="fx-form"><label>程序名<input id="scope-name" class="input" placeholder="例如 Code.exe、WeChat.exe" maxlength="100" value="${safe(r.process)}"></label>
 <label>输入权限${extraSelect("scope-mode",Object.entries(scopeLabels).map(([k,v])=>opt(k,v,r.mode===k)).join(""))}</label>
 <div id="scope-message" class="row-note">${tx("严格模式只用标准输入框。兼容模式需验证可写，只追加文字。","Strict uses standard fields. Compatibility requires a writable field and only appends.")}</div>
 ${labelField("听写方式",choices("scope-input",Object.entries(scopeInputs),r.input||"inherit"))}
 <div id="scope-input-note" class="row-note" aria-live="polite"></div>
 ${labelField(tx("写作习惯","Writing style"),choices("scope-style",appStyles,r.style||"inherit"))}
 ${labelField(tx("识别模型或账号","Model or account"),choices("scope-route",appRoutes(),r.route||""))}
 <div class="row-note">${tx("全局「仅本地」优先。指定云端账号后不会转发到备用云端。Codex 桌面版请填 Codex。","Offline mode takes priority. Explicit accounts skip cloud backups. Use Codex for the desktop app.")}</div>
 <label>此应用的词典<textarea id="scope-words" class="dict-area" placeholder="原词=正确写法，每行一条" maxlength="39000">${safe(r.words)}</textarea></label>
 <div class="row-note">开启千问云端热词时，合规词条可能随识别发送。</div></div>`,actions);
 const input=$v("scope-input");
 input.setAttribute("aria-describedby","scope-input-note");
 input.onchange=()=>{$v("scope-input-note").textContent=scopeInputNotes[input.value];};
 input.onchange();
}
$v("new-scope").onclick=()=>scopeForm(-1);
$v("commands-enable").onclick=()=>{opts().voiceCommands=!opts().voiceCommands;syncAllUI(true);};
$v("commands-map").oninput=e=>{opts().commandMap=e.target.value;updateDirty();};
$v("default-commands").onclick=()=>{opts().commandMap="";$v("commands-map").value=commandDefaults;updateDirty();};
function setExtras(msg){
  requestDevices();
  defaultMaps=[msg.commandDefaults,msg.englishCommands];updateCommandLanguage();
  $v("api-url").value=opts().apiUrl||"";
  $v("api-model").value=opts().apiModel||"";
  $v("api-key").placeholder=msg.hasApiKey?"已保存，留空沿用":"";
  $v("remove-api-key").hidden=!msg.hasApiKey;
  updateApiTarget();
  $v("server-url").value=opts().serverUrl;
  $v("server-model").value=opts().serverModel;
  $v("server-key").placeholder=msg.hasServerKey?"已保存，留空沿用":"";
  $v("remove-server-key").hidden=!msg.hasServerKey;
  const o=opts();o.appRules??=[];o.accounts??=[];o.backups??=[];o.accountId??="";
  $v("phrases-map").value=o.phraseMap||"";
  $v("commands-map").value=o.commandMap||commandDefaults;drawScopes();
  if(msg.firstUse){firstTime=true;chosen=state.localAvailable?'local':'cloud';guide(1);}
}
function extraMessage(msg){
 if(fiveMessage(msg))return true;
 if(msg.type==="localTestResult"){
  setProbeBusy(false);
  if(msg.revision===localRevision)$v(msg.api?"test-api-note":"test-local-note").textContent=msg.result?sampleResult(msg.result):msg.note;
  return true;
 }
 if(msg.type==="fieldResult"){$v("inspect-field").disabled=false;$v("field-result").textContent=msg.note;return true;}
 if(msg.type==="phraseResult"){$v("phrase-result").textContent=msg.text;return true;}
 if(msg.type==="report"){
  $v("report-copy").disabled=false;$v("report-copy").textContent=tx("复制报告","Copy report");
  $v("diag-results").innerHTML=Object.entries(msg.data).map(([k,v])=>`<div><span>${safe(k)}</span><strong>${safe(v)}</strong></div>`).join("");return true;
 }
 if(msg.type==="probeResult"){
   $v("inspect-account").disabled=false;
   $v("probe-note").textContent=msg.id===activeId()?msg.note:"账号已切换，请重新测试。";return true;
 }
 if(msg.type==="micList"){
   if(msg.revision!==deviceVersion)return true;
   systemMic=msg.systemMic||"";inputs=msg.inputs||[];refreshEveryday();drawChoices($v("guide-mic"),guideMic);
   if(!micBusy){
     const area=$v(wizardStep===2?"mic-note":"device-note");
     const missing="未找到麦克风，请检查连接并刷新设备。";
     if(area&&(!inputs.length||area.textContent===missing))area.textContent=inputs.length?deviceHint:missing;
   }
   return true;
 }
 if(msg.type==="level"){
   if(micBusy&&msg.test===testNumber){
     if(wizardStep===2)waveLevel(msg.level);
     else $v("device-level").style.width=100*msg.level+"%";
   }
   return true;
 }
 if(msg.type==="micDone"){
   if(micBusy&&msg.test===testNumber){micBusy=false;endMicCheck(msg.note);}
   return true;
 }
 return false;
}


// The four toggles remain the source of truth, including after manual changes.
const styleFlags=["periods","commas","questions","exclamations"];
const styles=[["chat","日常聊天",14],["inner","仅句中逗号",2],["writing","正式写作",15],["plain","精简标点",0]];
const styleMask=()=>styleFlags.reduce((m,k,i)=>opts()[k]?m|(1<<i):m,0);
const atTop=(page,markup)=>document.querySelector('.page[data-page="'+page+'"] .page-header').insertAdjacentHTML("afterend",markup);
atTop(2,box("writing-style","标点习惯",`
 <div class="style-buttons">${styles.map(([id,label])=>'<button type="button" data-style="'+id+'" aria-pressed="false">'+label+'</button>').join("")}</div>
 <div class="style-example" role="status" id="style-example"></div>
 <div class="row-note" id="style-note"></div>`));
$v("writing-style").after(document.querySelector(".punct-grid").closest(".section"));
for(const [id,,mask] of styles)$v("writing-style").querySelector('[data-style="'+id+'"]').onclick=()=>{
 opts().innerCommas=id==="inner";
 styleFlags.forEach((k,i)=>opts()[k]=!!(mask&(1<<i)));syncAllUI();scheduleTryRule(true);
};
function refreshStyle(){
 const mask=styleMask();
 const inner=mask===2&&!!opts().innerCommas;
 for(const [id,,bits] of styles)$v("writing-style").querySelector('[data-style="'+id+'"]').setAttribute("aria-pressed",String(bits===mask&&(id!=="inner"||inner)));
 const en=effectiveLanguage()===1||englishUI;
 $v("style-note").textContent=inner?"逗号后有正文才显示，过滤其他常见自动标点。手动调整下方开关会退出此模式。":"仅调整下方四种自动标点，仍可单独修改。示例取决于识别结果。";
 if(inner){
   $v("style-example").textContent=en?"It started raining, so I went home":"外面下雨了，所以我先回家";
   return;
 }
 const marks=Array.from(en?".,?!":"。，？！").map((symbol,i)=>mask&(1<<i)?symbol:"");
 const [period,comma,question,bang]=marks;
 $v("style-example").textContent=en?
    "Hi"+comma+" are you free"+question+" Great"+bang+" See you at six"+period:
    "\u4f60\u597d"+comma+"\u4f60\u6709\u7a7a\u5417"+question+"\u592a\u597d\u4e86"+bang+"\u516d\u70b9\u89c1"+period;
}
atTop(5,box("mic-panel","听写麦克风",`
 <div class="mic-controls"><select class="input" id="device-id" aria-label="听写麦克风"></select>${button("device-check","测试麦克风")}</div>
 <div class="mic-track" aria-hidden="true"><i id="device-level"></i></div>
 <div class="row-note" id="device-note" role="status"></div>
 <div class="row-note" id="device-policy"></div>`,button("device-refresh","刷新设备")));
let inputs=null,guideMic="",testNumber=0,deviceVersion=0;
const deviceHint="仅在本机检测 4 秒，不保存录音";
function requestDevices(){post({type:"micList",revision:++deviceVersion});}
function drawChoices(select,id){
 if(!select)return;
 const choices=[new Option("跟随系统默认设备","")];
 const counts=new Map();
 for(const item of inputs||[]){
   const count=(counts.get(item.name)||0)+1;counts.set(item.name,count);
   choices.push(new Option(item.name+(count>1?" ("+count+")":""),item.id));
 }
 const absent=id&&inputs&&!inputs.some(item=>item.id===id);
 if(id&&!choices.some(item=>item.value===id))choices.push(new Option(absent?"所选设备未连接":"正在读取设备",id));
 select.replaceChildren(...choices);select.value=id;
 select.title=select.selectedOptions[0]?.textContent||"";
}
function refreshEveryday(){
 refreshFive();
 refreshStyle();
 drawChoices($v("device-id"),opts().captureId||"");
 const pinned=!!opts().captureId;
 $v("device-policy").textContent=pinned?tx("固定使用所选麦克风。断开后不会切换到其他设备。","Pinned to this microphone. No other input will be used."):"使用系统默认的录音设备。";
 if(!micBusy&&!$v("device-note").textContent)$v("device-note").textContent=deviceHint;
 const row=document.querySelector('[data-toggle-row="retryMic"]');
 row.querySelector(".row-title").textContent=pinned?tx("重连指定麦克风","Reconnect pinned microphone"):tx("跟随默认麦克风","Follow default microphone");
 row.querySelector(".row-note").textContent=pinned?tx("断开后短暂重试三次，只使用原设备。","Retry the same device up to three times."):tx("更换耳机后自动切换设备，并应用该设备的收音偏好。","Switch devices and apply their capture profiles when the default changes.");
}
function endMicCheck(note=deviceHint){
 if(micBusy)post({type:"stopMic"});
 micBusy=false;testNumber++;waveLevel(0);
 $v("device-level").style.width="0";
 const guided=wizardStep===2, key=guided?"mic-start":"device-check";
 if($v(key))$v(key).textContent=note===deviceHint?"测试麦克风":"再测一次";
 const area=$v(guided?"mic-note":"device-note");
 if(area)area.textContent=note;
}
function checkMic(guided){
 if(state.preview)return;
 if(micBusy){endMicCheck();return;}
 micBusy=true;
 $v(guided?"mic-start":"device-check").textContent="停止测试";
 $v(guided?"mic-note":"device-note").textContent="正在本机检测，请说话…";
 post({type:"testMic",test:++testNumber,captureId:guided?guideMic:opts().captureId,speech:opts().speechCapture,options:opts()});
}
$v("device-id").onchange=e=>{
 const id=e.target.value;endMicCheck();opts().captureId=id;refreshEveryday();updateDirty();
};
$v("device-refresh").onclick=()=>{endMicCheck();requestDevices();};
$v("device-check").onclick=()=>checkMic(false);

// First run is a separate view, without a second window or web request.
let field=null,pausedField=false;
const guideRoot=document.createElement("div");guideRoot.id="guide";guideRoot.hidden=true;
guideRoot.setAttribute("role","dialog");guideRoot.setAttribute("aria-modal","true");
document.body.appendChild(guideRoot);
let guideStartup=false,guideSpeech=0,guideVendor=0,guideKey="",firstTime=false;
function waveLevel(value){
  guideRoot.querySelectorAll(".meterbar").forEach((b,i)=>b.style.height=(4+58*value*(.34+.66*Math.abs(Math.cos(i*.36+performance.now()/150))))+"px");
}
function dismissGuide(){
 if(!guideRoot.hidden)post({type:"guideVisibility",visible:false});
 if(micBusy)endMicCheck();
 field?.destroy();field=null;guideKey="";micBusy=false;wizardStep=0;guideRoot.hidden=true;guideRoot.replaceChildren();
 document.querySelector(".app").inert=false;
}
function guide(step){
 if(micBusy)endMicCheck();
 if(!step){dismissGuide();return;}
 if($v("guide-key"))guideKey=$v("guide-key").value;
 if(chosen==="local"&&!state.localAvailable)chosen="advanced";
 wizardStep=step;
 if(guideRoot.hidden){guideStartup=state.startup;guideMic=opts().captureId||"";guideSpeech=firstTime&&englishUI?1:opts().speechLanguage;post({type:"guideVisibility",visible:true});}
 guideRoot.hidden=false;document.querySelector(".app").inert=true;
 const modes=[["local","本地听写","无需账号，声音留在这台电脑","M3 4h18v13H3z M8 21h8 M12 17v4 M7 10v2 M10 7v7 M13 9v4 M16 8v5"],
   ["cloud","云端听写","使用自己的千问或豆包密钥","M7 19a5 5 0 0 1-.6-9.97A6 6 0 0 1 18 8a5.5 5.5 0 0 1-1 11H7Z"],
   ["advanced","自行配置","自建本机模型、其他服务和账号","M3 6h5m4 0h9M3 12h12m4 0h2M3 18h3m4 0h11 M8 4h4v4H8z M15 10h4v4h-4z M6 16h4v4H6z"]];
 const choose=modes.map(([id,t,desc,path])=>`<button class="pick" data-pick="${id}" aria-pressed="${chosen===id}" ${id==="local"&&!state.localAvailable?"disabled":""}>
 <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" stroke-width="1.5"><path d="${path}"/></svg>
 <span>${t}<small>${id==="local"&&!state.localAvailable?"当前版本未安装离线模型":desc}</small></span><i></i></button>`).join("");

 const heading=step===1?"想用哪种方式听写？":step===2?"试试你的麦克风":chosen==="cloud"?"连接语音服务":"按一下，开始听写";
 const blurb=step===1?"随时可以在设置里更换。":step===2?"说几句话，看看音量条是否跟着变化。" :chosen==="cloud"?"填好密钥，就能按 Win + H 试写。":"光标放在输入框里，边说边出字。";
 const content=step===1?`<div class="guide-choices">${choose}</div>${state.localAvailable?"":'<button id="guide-full">没有密钥？获取含离线模型的完整版</button>'}`:
 step===2?`<div class="mic-controls"><select class="input" id="guide-mic" aria-label="听写麦克风"></select><button id="guide-refresh">刷新设备</button></div><div class="micview"><div class="meterline">${Array.from({length:43},()=>'<b class="meterbar"></b>').join("")}</div>
 <small id="mic-note" role="status">仅在本机检测 4 秒，不保存录音</small>
 <button id="mic-start">测试麦克风</button></div>
 <label class="speech-choice">听写语言<select id="guide-speech" class="input">
 <option value="0">中英混合</option><option value="1">英语</option></select></label>`:
 chosen==="cloud"?`<div class="guide-choices keysetup">
 <label>语音服务${extraSelect("guide-vendor",["千问 · 北京","豆包 · 流式 2.0 小时版"].map((t,i)=>opt(i,t,i===guideVendor)).join(""))}</label>
 <div class="keytitle"><label for="guide-key">API Key</label><button id="guide-help"></button></div><input class="input" id="guide-key" type="password" autocomplete="off" maxlength="512">
 <small id="guide-note">音频发往所选服务，按平台规则计费。密钥仅在本机加密保存。</small></div>`:
 `<div class="keys-art"><kbd><svg width="24" height="24" viewBox="0 0 22 22" fill="currentColor"><path d="M1 1h9v9H1zM12 1h9v9h-9zM1 12h9v9H1zM12 12h9v9h-9z"/></svg></kbd><span>+</span><kbd>H</kbd></div>
 <div class="guide-tip">${chosen==="advanced"?"配置服务后即可试写。":opts().stopOnBackspace?"退格或按 Esc 停止，手打和粘贴可继续听写。":"再按一次或按 Esc 停止。手打时听写会继续。"} </div>`;
 let frame=guideRoot.querySelector(".guide-frame");
 if(!frame){frame=document.createElement("div");frame.className="guide-frame";guideRoot.appendChild(frame);}
 frame.innerHTML=`<div class="guide-top"><div>${document.querySelector(".brand-mark").outerHTML}<strong>VoxH</strong></div>
 <div class="steps" aria-label="第 ${step} 步，共 3 步">${[1,2,3].map(i=>'<i class="'+(i<=step?"past":"")+'"></i>').join("")}</div>
 <div>${step===1?`<button id="guide-language">${languageLabel}</button>`:""}<button id="guide-skip">${firstTime?"跳过引导":"返回设置"}</button></div></div>
 <div class="guide-main"><div class="guide-center">
 <h1>${heading}</h1><p>${blurb}</p>${content}
 ${step===3?'<label class="guide-startup"><input type="checkbox" id="guide-startup">登录后在后台接管 Win + H 快捷键</label>':""}</div></div>
 <div class="guide-bottom"><button id="guide-back" style="visibility:${step>1?"visible":"hidden"}">上一步</button><button id="field-pause" aria-label="暂停或继续背景动画"></button>
 <button id="guide-next">${step===3?(chosen==="advanced"?"前往配置":"保存并试写"):"继续"} <span aria-hidden="true">→</span></button></div>`;
 guideRoot.setAttribute("aria-label",heading);
 frame.querySelector("h1").tabIndex=-1;
 frame.querySelector("h1").focus({preventScroll:true});
 if(!field){try{field=VoxField.mount(guideRoot);}catch{guideRoot.querySelector("canvas")?.remove();}}
 const toggleField=()=>{field?.pause(pausedField);$v("field-pause").textContent=pausedField?"▷  继续动画":"Ⅱ  暂停动画";};
 $v("field-pause").hidden=!field||matchMedia("(prefers-reduced-motion: reduce)").matches;
 $v("field-pause").onclick=()=>{pausedField=!pausedField;toggleField();};toggleField();
 if($v("guide-language"))$v("guide-language").onclick=changeLanguage;
 $v("guide-skip").onclick=dismissGuide;
 $v("guide-back").onclick=()=>guide(step-1);
 guideRoot.querySelectorAll("[data-pick]").forEach(b=>b.onclick=()=>{
   chosen=b.dataset.pick;guideRoot.querySelectorAll("[data-pick]").forEach(x=>x.setAttribute("aria-pressed",String(x===b)));
 });
 if($v("guide-startup")){
   $v("guide-startup").checked=guideStartup;
   $v("guide-startup").onchange=e=>guideStartup=e.target.checked;
 }
 if($v("guide-full"))$v("guide-full").onclick=()=>post({type:"fullEdition"});
 if(step===2){
   drawChoices($v("guide-mic"),guideMic);requestDevices();
   $v("guide-mic").onchange=e=>{guideMic=e.target.value;endMicCheck();};
   $v("guide-refresh").onclick=()=>{endMicCheck();requestDevices();};
   $v("guide-speech").value=String(guideSpeech);
   $v("guide-speech").onchange=e=>{guideSpeech=Number(e.target.value);};
 }
 if(step===2)$v("mic-start").onclick=()=>checkMic(true);
 if($v("guide-key")){
   const load=()=>{setupHelp($v("guide-help"),guideVendor);$v("guide-key").value=guideKey;$v("guide-key").placeholder=state.keyStatus[guideVendor]?"已保存，留空沿用":"粘贴该服务的密钥";};
   load();$v("guide-vendor").onchange=e=>{guideVendor=Number(e.target.value);guideKey="";load();};
 }
 $v("guide-next").onclick=()=>{
   if(step<3){guide(step+1);return;}
   const applySpeech=()=>{state.startup=guideStartup;opts().captureId=guideMic;opts().speechLanguage=guideSpeech;updateCommandLanguage();};
   if(chosen==="advanced"){applySpeech();dismissGuide();syncAllUI(true);switchTab(1);return;}
   if(chosen==="cloud"){
     const key=$v("guide-key").value.trim();
     if((!state.keyStatus[guideVendor]||key)&&!/^[!-~]{8,512}$/.test(key)){$v("guide-note").textContent="请填写此服务的 API Key。";$v("guide-key").focus();return;}
     if(key)drafts[guideVendor]=key;
     opts().mode=0;selectAccount(String(guideVendor));
   }else {opts().mode=1;opts().localServer=false;}
   applySpeech();dismissGuide();syncAllUI(true);practiceAfterSave=true;$v("btn-save").click();
 };
}
$v("welcome-again").onclick=()=>{
 if(state.dirty){showAlert("请先保存设置，再打开引导。");return;}
 if(micBusy)endMicCheck();firstTime=false;chosen=opts().mode===3?"advanced":opts().mode===1?(opts().localServer?"advanced":"local"):opts().accountId||opts().provider>1?"advanced":"cloud";guideVendor=Math.min(1,opts().provider);guide(1);
};
