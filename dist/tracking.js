'use strict';
function syncOptions(){
  $('follow').setAttribute('aria-checked',pref.follow);
  $('status').classList.toggle('live',!!directory);
  $('status').textContent=directory?'监听中':'未连接';
  $('connect').querySelector('span').textContent=directory?'断开连接':'连接截图目录';
  $('connect').title=directory?'停止监听 '+directory.name:'选择游戏截图文件夹';
  $('locate').classList.toggle('active',!!position);
  save();
}
function updateInfo(){
  scheduleFloat();
  syncOptions();
  if(!position){
    $('reading').textContent=directory?'已连接 '+directory.name+'，等待游戏内截图。':'连接截图目录后，在游戏内截图即可更新位置。';
    return;
  }
  const {x,z,when,demo,old,manual,floor,yaw}=position;
  const source=demo?'示例位置':manual?'手动定位':old?'历史截图':'截图定位';
  const heading=yaw===null?'':(' · '+Math.round((yaw-map.north+360)%360)%360+'°');
  const stamp=when?new Date(when).toLocaleString('zh-CN',{month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit',hour12:false}):'';
  $('reading').innerHTML='<b>X '+fmt(x)+'　Z '+fmt(z)+'</b><small>'+source+' · '+floorName(floor)+heading+(stamp?'　'+stamp:'')+'</small>';
}
function centerPlayer(){
  if(!position)return manual();
  clearInfo();[px,py]=proj.project(position);zoom=Math.max(zoom,1.65);
  if(pref.auto)setLevel(position.floor);
  schedule();
}
function locate(p,options={}){
  if(!p)return '无法识别坐标，请使用游戏内截图的完整文件名。';
  if(!proj.valid(p))return '坐标超出「'+map.name+'」范围，请确认左上角选择的地图。';
  const {demo,manual,when}=options;
  if(!position||demo||manual||position.demo||position.manual||Math.abs(when-position.when)>600000)tail=[];
  clearInfo();
  position={...p,...options,old:!!when&&Date.now()-when>1800000,uv:proj.project(p),floor:Navigation.level(map,p),t:demo?'示例位置':manual?'手动定位':'截图位置'};
  tail.push(position.uv);if(tail.length>150)tail.shift();
  if(pref.auto)setLevel(position.floor);
  if(pref.follow||demo||manual)centerPlayer();
  updateInfo();schedule();
  return '';
}
$('player').onclick=()=>{if(position&&!dragged&&!measuring)showInfo(position)};
$('locate').onclick=centerPlayer;
$('follow').onclick=()=>{pref.follow=!pref.follow;syncOptions();if(pref.follow&&position)centerPlayer()};
const directorySupported=()=>!!window.showDirectoryPicker&&window.isSecureContext&&window.self===window.top;
function disconnect(silent=false){
  session++;clearTimeout(watchTimer);directory=null;lastSeen=new Set();reading=false;
  updateInfo();
  if(!silent)notice('已停止监听，保留最后一次定位');
}
async function poll(token,first=false){
  if(!directory||token!==session||reading)return;
  reading=true;
  try{
    const result=await Navigation.scan(directory,lastSeen,first);
    if(token!==session)return;
    lastSeen=result.names;
    let msg='';
    for(const {position:p,when} of result.updates){
      msg=locate(p,{when});
      if(!msg&&first)msg=position.old?'已读取历史截图，请在当前对局重新截图':'已读取目录中最新的截图';
    }
    if(first&&!result.updates.length)msg='已连接，等待游戏内截图';
    if(msg)notice(msg,5000);
  }catch(error){
    if(token!==session)return;
    disconnect(true);notice(error.name==='NotAllowedError'?'目录读取权限已失效，请重新连接。':'无法读取截图目录，请检查文件夹后重新连接。',5500);
  }finally{
    if(session===token){reading=false;watchTimer=setTimeout(()=>poll(token),1000)}
  }
}
async function connect(){
  if(directory){disconnect();return}
  if(!directorySupported()){
    manual('自动读取需要用桌面版 Edge 或 Chrome 在独立窗口打开本页。也可以在此手动定位。');return;
  }
  try{
    const handle=await window.showDirectoryPicker({mode:'read',id:'eft-screenshots',startIn:'documents'});
    if(modal.open)modal.close();
    if(compact())drawer(false);
    directory=handle;lastSeen=new Set();tail=[];position=null;clearInfo();updateInfo();schedule();
    poll(++session,true);
  }catch(e){
    if(e.name!=='AbortError')manual('未取得文件夹读取权限。请只选择游戏的 Screenshots 子目录，或直接选择截图。');
  }
}
$('connect').onclick=connect;
document.addEventListener('visibilitychange',()=>{
  if(!document.hidden&&directory&&!reading){clearTimeout(watchTimer);poll(session)}
});
function manual(warning=''){
  openDialog('手动定位',
    '<p>当前地图为 <strong>'+map.name+'</strong>。将游戏截图拖入本页，或选择本地截图。只读取文件名。</p>'+
    (warning?'<p id="warning">'+esc(warning)+'</p>':'')+
    '<button class="outline" id="browse">'+icon('image')+'选择截图</button>'+
    '<form id="filename"><label for="entry">截图文件名或 X, Y, Z 坐标</label><input id="entry" type="text" autocomplete="off" spellcheck="false" placeholder="粘贴游戏截图文件名"><div class="links"><button type="button" class="link" id="example">填入示例</button><button type="button" class="link" id="format">如何获取坐标？</button></div>'+
    '<p id="error" role="alert"></p><button class="primary" type="submit">'+icon('target')+'定位到地图</button></form>');
  $('entry').focus();
  let sample='';
  $('example').onclick=()=>{
    const p=items.find(p=>p.k==='label'&&!p.level&&p.rank===4)||items.find(p=>p.k==='spawn')||items[0];
    sample='2026-01-01[12-00]_'+p.x+', '+p.y+', '+p.z+'_0.00000, 0.92388, 0.00000, 0.38268_8.60 (0).png';
    $('entry').value=sample;$('entry').focus();$('entry').select();$('error').textContent='';
  };
  $('format').onclick=guide;
  $('browse').onclick=()=>$('pick').click();
  $('filename').onsubmit=e=>{
    e.preventDefault();
    const value=$('entry').value.trim();
    const problem=locate(Navigation.parse(value),{manual:true,demo:value===sample});
    if(problem){$('error').textContent=problem;return}
    modal.close();if(compact())drawer(false);notice(position.demo?'当前显示示例位置':'已根据坐标定位');
  };
}
$('manual').onclick=()=>manual();
function importFile(file){
  if(!file)return;
  const problem=locate(Navigation.parse(file.name),{when:file.lastModified});
  if(problem){
    if(!modal.open||!$('error'))manual();
    $('error').textContent=problem;return;
  }
  if(modal.open)modal.close();
  if(compact())drawer(false);
  notice(position.old?'已定位至历史截图':'已根据截图定位');
}
$('pick').onchange=e=>{importFile(e.target.files[0]);e.target.value=''};
window.addEventListener('dragover',e=>{
  e.preventDefault();if(e.dataTransfer.types.includes('Files'))$('drop').hidden=false;
});
window.addEventListener('dragleave',e=>{if(!e.relatedTarget)$('drop').hidden=true});
window.addEventListener('drop',e=>{
  e.preventDefault();$('drop').hidden=true;
  const files=Array.from(e.dataTransfer.files).sort((a,b)=>b.lastModified-a.lastModified);
  importFile(files.find(f=>Navigation.parse(f.name))||files[0]);
});
function guide(){
  openDialog('如何实时定位',
    '<p><strong>1　选择当前地图</strong><br>点击地图名切换。本工具只读取文件名，无法从重叠的坐标范围判断所在地图。</p>'+
    '<p><strong>2　连接截图目录</strong><br>用桌面版 Edge 或 Chrome 打开本站，点击「连接截图目录」，在文档下选择游戏的截图文件夹。</p>'+
    '<code>文档 &#92; Escape from Tarkov &#92; Screenshots</code>'+
    '<p><strong>3　在对局中使用游戏自带的截图键</strong><br>通常为 Print Screen，以游戏按键设置为准。每张新截图更新一次位置和朝向。Steam 与系统截图通常没有坐标。后台标签页可能延迟更新。</p>'+
    '<p>只在本机读取文件名和修改时间，不上传或删除截图。点击「断开连接」停止监听。无需授权目录也能拖入单张截图。</p>'+
    '<p><small>滚轮缩放 · Alt + 滚轮切楼层 · 空格回到定位点 · M 测距 · 0 复位 · F 全屏 · / 搜索</small></p>'+
    '<div class="links"><button class="link" id="viewOptions">地图设置</button><button class="link" id="viewSource">数据与许可</button></div>'+
    '<button id="try" class="primary">手动定位或试用示例</button>');
  $('try').onclick=()=>manual();$('viewOptions').onclick=settings;$('viewSource').onclick=credits;
}
$('guide').onclick=$('liveHelp').onclick=guide;
function settings(){
  const options=[['color','彩色地图'],['auto','根据截图高度自动切层'],['trail','显示本次截图轨迹'],['grid','地图网格'],['follow','自动跟随定位']];
  openDialog('地图设置',options.map(([k,t])=>'<div class="setting">'+t+'<button class="toggle" aria-label="'+t+'" role="switch" data-opt="'+k+'" aria-checked="'+pref[k]+'"></button></div>').join('')+
    '<div class="setting"><label for="size">地名字号 <span id="sizeValue">'+pref.size+'</span></label><input type="range" id="size" min="12" max="21" value="'+pref.size+'"></div>'+
    '<button class="outline" id="floatSettings">置顶浮窗设置</button><button class="outline" id="clearHistory">清除本次位置和轨迹</button><small>只清除本页中的点位，不影响本地截图。设置会保存在当前浏览器。</small>'+
    '<div class="links"><button class="link" id="restore">恢复默认设置</button><button class="link" id="source">数据与许可</button></div>');
  document.querySelectorAll('[data-opt]').forEach(btn=>btn.onclick=()=>{
    const k=btn.dataset.opt;pref[k]=!pref[k];btn.setAttribute('aria-checked',pref[k]);
    if(k==='follow'&&pref.follow&&position)centerPlayer();
    if(k==='auto'&&pref.auto&&position)setLevel(position.floor);
    syncOptions();schedule();
  });
  $('size').oninput=()=>{pref.size=+$('size').value;$('sizeValue').textContent=pref.size;save();schedule()};
  $('clearHistory').onclick=()=>{tail=[];position=null;clearInfo();updateInfo();schedule();modal.close();notice('已清除本次定位和轨迹')};
  $('restore').onclick=()=>{pref={...defaults,map:map.id};layerButtons();syncOptions();settings();schedule()};
  $('source').onclick=credits;
  $('floatSettings').onclick=configureFloat;
}
$('settings').onclick=settings;
function credits(){
  openDialog('数据与许可','<p><strong>UT-TFM</strong> 是个人非商业地图工具，与 Battlestate Games 无隶属关系。</p>'+
   '<p>底图由 Shebuka 及 <a href="https://github.com/the-hideout/tarkov-dev-svg-maps" target="_blank" rel="noreferrer">Tarkov.dev 地图贡献者</a> 绘制。已调整色彩、拆分楼层并叠加中文标记。底图及改编图按 <a href="https://creativecommons.org/licenses/by-nc-sa/4.0/" target="_blank" rel="noreferrer">CC BY-NC-SA 4.0</a> 共享，禁止用于作弊。</p>'+
   '<p>坐标、楼层及静态点位来自 <a href="https://tarkov.dev" target="_blank" rel="noreferrer">Tarkov.dev</a>。数据快照为 2026 年 12 月。地图更新可能引起偏差，BOSS 标记仅代表可能刷新区域，撤离条件请以当局为准。</p>'+
   '<p>Escape from Tarkov 及场景图片版权归 Battlestate Games 所有。<a href="https://skycoach.gg/blog/escape-from-tarkov/articles/tarkov-leveling-guide" target="_blank" rel="noreferrer">图片来源</a></p><p><a href="NOTICE.txt" target="_blank" rel="noreferrer">查看第三方许可</a></p>');
}
$('credit').onclick=credits;
document.addEventListener('keydown',e=>{
  if(modal.open||e.target.matches('input,textarea')||e.altKey||e.ctrlKey||e.metaKey)return;
  const key=e.key.toLowerCase();
  if(key==='escape'){stopMeasure();clearInfo();if(compact())drawer(false);return}
  if(key==='/'){e.preventDefault();drawer(true);$('search').focus();return}
  if(key===' '&&e.target.tagName!=='BUTTON'){e.preventDefault();centerPlayer()}
  if(key==='f')$('full').click();
  if(key==='p'&&!e.repeat)$('floatMap').click();
  if(key==='m')$('ruler').click();
  if(key==='+'||key==='=')setZoom(1.4);
  if(key==='-')setZoom(1/1.4);
  if(key==='0')fitMap();
  if(key.startsWith('arrow')){
    e.preventDefault();const d=65/scale;
    if(key==='arrowup')py-=d;if(key==='arrowdown')py+=d;
    if(key==='arrowleft')px-=d;if(key==='arrowright')px+=d;schedule();
  }
});
loadMap(pref.map);
new ResizeObserver(resize).observe(view);
