'use strict';
let pip=null,miniFrame=0,miniCenter=null,miniMap=null,miniFloor=null,miniScale=1;
const sizes=[[320,260],[440,340],[600,460]];
const opts={size:1,zoom:3,follow:true,markers:true,path:true,bar:true};
try{Object.assign(opts,JSON.parse(localStorage.getItem('raid-pip')))}catch{}
function persistMini(){
  try{localStorage.setItem('raid-pip',JSON.stringify(opts))}catch{}
  scheduleFloat();
}
function scheduleFloat(){
  if(pip&&!pip.closed&&!miniFrame)miniFrame=pip.requestAnimationFrame(()=>{miniFrame=0;paintMini()});
}
function configureFloat(){
  openDialog('置顶浮窗设置','<strong>启动尺寸</strong><div id="floatSizes">'+sizes.map(([w,h],i)=>'<button data-size="'+i+'" class="'+(i===opts.size?'active':'')+'">'+w+' × '+h+'</button>').join('')+'</div><small>重新打开时生效，也可以拖动浮窗边缘调整。</small>'+
  '<div class="setting">缩放 <span id="miniValue">'+opts.zoom+'×</span><input id="miniZoom" aria-label="浮窗缩放" type="range" min="1" max="12" step=".5" value="'+opts.zoom+'"></div>'+
  [['follow','跟随我的位置'],['markers','显示主地图标记'],['path','显示移动轨迹'],['bar','常显工具栏']].map(([k,t])=>'<div class="setting">'+t+'<button role="switch" aria-label="'+t+'" aria-checked="'+opts[k]+'" class="toggle" data-mini="'+k+'"></button></div>').join('')+
  '<small>使用桌面版 Edge 或 Chrome，保持主页面打开。游戏建议使用无边框窗口。浮窗内可滚轮缩放、拖动平移，按 P 关闭。</small><button class="primary" id="launchMini">'+(pip?'关闭浮窗':'打开置顶浮窗')+'</button>');
  document.querySelectorAll('[data-size]').forEach(b=>b.onclick=()=>{opts.size=+b.dataset.size;persistMini();configureFloat()});
  document.querySelectorAll('[data-mini]').forEach(b=>b.onclick=()=>{const k=b.dataset.mini;opts[k]=!opts[k];b.setAttribute('aria-checked',opts[k]);persistMini()});
  $('miniZoom').oninput=e=>{opts.zoom=+e.target.value;$('miniValue').textContent=opts.zoom+'×';persistMini()};
  $('launchMini').onclick=()=>{modal.close();toggleFloat()};
}
function floatButton(){
  $('floatMap').setAttribute('aria-pressed',!!pip);
  $('floatMap').querySelector('span').textContent=pip?'关闭浮窗':'置顶浮窗';
  $('floatMap').title=(pip?'关闭浮窗':'置顶浮窗')+' (P)';
}
async function toggleFloat(){
  if(pip&&!pip.closed){pip.close();return}
  const [width,height]=sizes[opts.size];
  $('floatMap').disabled=true;
  try{
    if(!window.documentPictureInPicture)throw Error('unsupported');
    const win=await window.documentPictureInPicture.requestWindow({width,height,preferInitialWindowPlacement:true});
    pip=win;miniFrame=0;miniMap=null;miniCenter=null;
    win.addEventListener('pagehide',()=>{if(pip===win){pip=null;miniFrame=0;floatButton()}},{once:true});
    const doc=win.document;
    doc.title='UT-TFM';
    document.querySelectorAll('style,link[rel="stylesheet"]').forEach(s=>{
      const copy=s.cloneNode(true);if(s.href)copy.href=s.href;doc.head.append(copy);
    });
    const style=doc.createElement('style');
    style.textContent='body{background:#151515;user-select:none;touch-action:none;cursor:grab}#terrain{filter:none}#marks .mark{pointer-events:none;scale:.8;transform-origin:0 0}#marks .label{font-size:16px}#player{pointer-events:none;width:19px;height:19px}#player span{width:56px;height:60px}#player span:after{left:20px;bottom:11px}#pinLabel{top:7px;left:8px;transform:none;color:white;background:#141414de;max-width:94%;overflow:hidden;text-overflow:ellipsis;padding:5px 8px}nav{position:absolute;z-index:9;bottom:8px;right:8px;background:#151515eb;border:1px solid #4e4e4e;display:flex;border-radius:6px;align-items:center;cursor:default}nav button{width:32px;height:32px;color:#e4e4e4}nav .icon{width:17px}nav .on{color:var(--accent)}nav b{font:13px Consolas,monospace}body.hide:not(:hover) nav{opacity:0}';
    doc.head.append(style);
    const btn=(id,name,t)=>'<button id="'+id+'" title="'+t+'" aria-label="'+t+'">'+icon(name)+'</button>';
    doc.body.innerHTML='<div id="terrain"></div><svg id="routes"></svg><div id="marks"></div><div id="player"><span></span></div><div id="pinLabel"></div><nav>'+btn('less','minus','缩小')+'<b></b>'+btn('more','plus','放大')+btn('home','fit','全图')+btn('track','target','跟随位置')+btn('pins','layers','显示标记')+btn('closeMini','x','关闭')+'</nav>';
    const get=id=>doc.getElementById(id);
    const change=d=>{if(opts.follow&&!position){opts.follow=false;opts.zoom=1}opts.zoom=clamp(opts.zoom+d,1,12);persistMini()};
    get('less').onclick=()=>change(-.5);get('more').onclick=()=>change(.5);
    get('home').onclick=()=>{opts.follow=false;opts.zoom=1;miniCenter=null;persistMini()};
    get('track').onclick=()=>{opts.follow=!opts.follow;persistMini()};
    get('pins').onclick=()=>{opts.markers=!opts.markers;persistMini()};
    get('closeMini').onclick=()=>win.close();
    win.addEventListener('resize',scheduleFloat);
    win.onwheel=e=>change(e.deltaY>0?-.5:.5);
    win.onkeydown=e=>{if(e.key.toLowerCase()==='p'||e.key==='Escape')win.close()};
    let drag=null;
    doc.body.onpointerdown=e=>{
      if(e.target.closest('nav')||!miniCenter)return;
      drag=[e.clientX,e.clientY,...miniCenter];doc.body.setPointerCapture(e.pointerId);
    };
    doc.body.onpointermove=e=>{
      if(!drag)return;
      if(opts.follow&&!position)opts.zoom=1;opts.follow=false;
      miniCenter=[clamp(drag[2]-(e.clientX-drag[0])/miniScale,0,proj.width),clamp(drag[3]-(e.clientY-drag[1])/miniScale,0,proj.height)];
      scheduleFloat();
    };
    doc.body.onpointerup=doc.body.onpointercancel=()=>{drag=null;persistMini()};
    floatButton();paintMini();
  }catch(e){
    if(pip&&!pip.closed)pip.close();
    openDialog('浮窗未打开','<p>请将 HTML 下载到本地，用新版桌面 Edge 或 Chrome 在独立标签页打开，并允许画中画。聊天预览和部分内嵌浏览器不支持置顶浮窗。</p><small>'+esc(e.message==='unsupported'?'浏览器未提供文档画中画功能':e.name)+'</small>');
  }finally{$('floatMap').disabled=false}
}
function paintMini(){
  if(!pip||pip.closed)return;
  const doc=pip.document,get=id=>doc.getElementById(id),w=pip.innerWidth,h=pip.innerHeight;
  if(!get('terrain'))return;
  get('terrain').classList.toggle('colorMap',!!pref.color);
  if(miniMap!==map||miniFloor!==level){
    if(miniMap!==map)miniCenter=null;
    miniMap=map;miniFloor=level;
    get('terrain').replaceChildren($('terrain').firstElementChild.cloneNode(true));
  }
  if(!miniCenter||opts.follow)miniCenter=opts.follow&&position?proj.project(position):[proj.width/2,proj.height/2];
  const z=opts.follow&&!position?1:opts.zoom;
  miniScale=Math.min((w-16)/proj.width,(h-20)/proj.height)*z;
  const xy=([a,b])=>[w/2+(a-miniCenter[0])*miniScale,h/2+(b-miniCenter[1])*miniScale];
  Object.assign(get('terrain').style,{width:proj.width*miniScale+'px',height:proj.height*miniScale+'px'});
  place(get('terrain'),...xy([0,0]));
  const marks=get('marks');marks.replaceChildren();
  const taken=[];
  if(position)taken.push([...xy(position.uv),15]);
  if(opts.markers)for(const item of items){
    if(!pref.layers.includes(item.k)||(['key','label'].includes(item.k)&&item.floor&&item.floor!==level))continue;
    const [x,y]=xy(item.uv),r=item.k==='label'?item.t.length*7:11;
    if(x<0||y<0||x>w||y>h||taken.some(([a,b,c])=>Math.abs(x-a)<r+c&&Math.abs(y-b)<21))continue;
    const el=item.el.cloneNode(true);el.hidden=false;el.classList.remove('chosen');el.tabIndex=-1;
    place(el,x,y);marks.append(el);taken.push([x,y,r]);
  }
  get('routes').innerHTML=opts.path&&tail.length>1?'<polyline fill="none" stroke="#00ffff" stroke-width="2" stroke-dasharray="4 3" points="'+tail.map(xy).join(' ')+'"/>':'';
  const dot=get('player');dot.hidden=!position;
  if(position){
    place(dot,...xy(position.uv));dot.firstElementChild.hidden=position.yaw===null;
    dot.firstElementChild.style.transform='translateX(-50%) rotate('+proj.angle(position.yaw)+'deg)';
  }
  const state=!position?(directory?'等待截图':'未定位'):position.demo?'示例位置':position.old?'历史截图':position.manual?'手动定位':new Date(position.when).toLocaleTimeString('zh-CN',{hour12:false});
  get('pinLabel').textContent=map.name+' · '+floorName(level)+' · '+state;
  doc.body.classList.toggle('hide',!opts.bar);
  doc.querySelector('nav b').textContent=z+'×';
  get('track').classList.toggle('on',opts.follow);get('pins').classList.toggle('on',opts.markers);
}
$('floatMap').onclick=toggleFloat;

