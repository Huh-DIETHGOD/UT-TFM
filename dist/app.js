'use strict';
const $=id=>document.getElementById(id), view=$('view'),modal=$('modal');
const compact=()=>matchMedia('(max-width:800px)').matches;
const kinds={
  label:['地点名称','#d8d8d8'],pmc:['PMC 撤离点','#00ffff'],scav:['SCAV 撤离点','#d4d4d4'],
  transit:['转移点','#b0b0b0'],spawn:['PMC 出生点','#afafaf'],boss:['BOSS 刷新区','#9e9e9e'],
  key:['钥匙房','#bdbdbd'],power:['电源开关','#bcbcbc']
};
const defaults={map:'customs',layers:['label','pmc','transit','spawn','boss'],follow:true,auto:true,trail:true,grid:true,color:false,size:15};
let pref;
try{pref={...defaults,...JSON.parse(localStorage.getItem('atlas-pref-v1'))}}catch{pref={...defaults}}
function save(){try{localStorage.setItem('atlas-pref-v1',JSON.stringify(pref))}catch{}}
let map,proj,level,scale=1,sx,sy,base,zoom,px,py,items=[],active=null,position=null,tail=[],timer,frame,measuring=false,measure=[],cursor=null;
let directory=null,session=0,lastSeen=new Set(),watchTimer=0,reading=false,dragged=false;
const clamp=(x,min,max)=>Math.min(max,Math.max(min,x));
const fmt=n=>n.toFixed(1), floorName=n=>n<0?'B'+(-n):n+'F';
const esc=v=>String(v).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;');
function notice(message,ms=3300){
  clearTimeout(timer);$('notice').textContent=message;$('notice').hidden=false;
  timer=setTimeout(()=>$('notice').hidden=true,ms);
}
function drawer(open){
  if(compact())document.body.classList.toggle('drawer',open);
  else document.body.classList.toggle('collapsed',!open);
}
$('collapse').onclick=()=>drawer(compact()||document.body.classList.contains('collapsed'));
$('shade').onclick=()=>drawer(false);
function openDialog(title,html){
  $('content').innerHTML=html;
  modal.querySelector('h1').textContent=title;
  if(!modal.open)modal.showModal();
}
$('close').onclick=()=>modal.close();
modal.onclick=e=>{if(e.target===modal&& !e.target.closest('#content')){
  const r=modal.getBoundingClientRect();if(e.clientX<r.left||e.clientX>r.right||e.clientY<r.top||e.clientY>r.bottom)modal.close();
}};
function choose(){
  openDialog('切换地图','<div class="mapList">'+atlas.map(m=>'<button data-map="'+m.id+'" class="mapOption '+(m===map?'active':'')+'">'+m.name+'<small>'+m.title+'</small></button>').join('')+'</div>');
  document.querySelectorAll('.mapOption').forEach(btn=>btn.onclick=()=>{
    modal.close();if(compact())drawer(false);
    if(btn.dataset.map!==map.id)loadMap(btn.dataset.map);
  });
}
$('choose').onclick=$('mobileMap').onclick=choose;
function loadMap(id) {
  map=atlas.find(m=>m.id===id)||atlas[0];pref.map=map.id;save();
  proj=Navigation.projection(map);
  position=null;tail=[];stopMeasure();clearInfo();clearSearch();updateInfo();
  $('mapCn').textContent=map.name;$('mapEn').textContent=map.title;
  $('mobileMap').innerHTML=map.name+icon('down');
  $('duration').textContent=map.time+' 分钟';$('players').textContent=map.players+' 人';
  $('dial').style.transform='rotate('+(map.north-map.rotation)+'deg)';
  $('terrain').innerHTML=map.svg;
  const svg=$('terrain').firstElementChild;
  svg.removeAttribute('width');svg.removeAttribute('height');svg.setAttribute('aria-hidden','true');
  $('floors').hidden=map.floors.length<2;
  $('floors').innerHTML=icon('layers')+map.floors.map(f=>'<button data-level="'+f.n+'" title="切换至 '+floorName(f.n)+'">'+floorName(f.n)+'</button>').join('');
  $('floors').querySelectorAll('button').forEach(b=>b.onclick=()=>setLevel(+b.dataset.level));
  items=map.points.map((p,index)=>{
    const el=document.createElement('button');
    el.className='mark '+p.k;
    el.style.setProperty('--color',kinds[p.k][1]);
    el.setAttribute('aria-label',pinName(p));
    if(p.k==='label')el.textContent=p.t;else el.innerHTML=icon(p.k);
    const item={...p,index,el,uv:proj.project(p),floor:p.level??Navigation.level(map,p)};
    el.onclick=e=>{if(dragged||measuring)return;e.stopPropagation();showInfo(item)};
    return item;
  });
  $('marks').replaceChildren(...items.map(p=>p.el));
  layerButtons();setLevel(1);fitMap();
  if(directory)notice('已切换到'+map.name+'，请在新地图中截图定位');
}
function setLevel(n) {
  if(!map.floors.some(f=>f.n===n))return;
  level=n;
  const chosen=map.floors.find(f=>f.n===n).id,ground=map.floors.find(f=>f.n===1).id;
  for(const node of document.querySelectorAll('#terrain>svg>g')){
    const on=node.id===chosen||node.dataset.keepWithGroup===chosen;
    const bg=node.id===ground && !['factory','the-lab'].includes(map.id);
    node.classList.toggle('off',!on&&!bg);
    node.classList.toggle('dim',!on&&bg);
    node.classList.toggle('active',n!==1&&on);
    if(on&&n!==1)node.parentNode.append(node);
  }
  for(const btn of $('floors').querySelectorAll('button')){
    const on=+btn.dataset.level===n;btn.classList.toggle('active',on);btn.setAttribute('aria-pressed',on);
  }
  clearInfo();schedule();
}
function cycleLevel(dir){
  const index=map.floors.findIndex(f=>f.n===level);
  setLevel(map.floors[clamp(index+dir,0,map.floors.length-1)].n);
}
function pinName(p){
  return (p.k==='pmc'||p.k==='scav')&&!p.t.includes('撤离')?p.t+'撤离点':p.t;
}
function pulseLayer(k){
  const group=items.filter(p=>p.k===k);
  for(const p of group)p.pulse?.cancel();
  if(!pref.layers.includes(k))return;
  requestAnimationFrame(()=>{
    if(!pref.layers.includes(k))return;
    for(const p of group){
      if(p.el.hidden||!p.el.isConnected||!p.el.animate)continue;
      p.pulse?.cancel();
      const dim='0 0 0 0 #00ffff00,0 0 0 #00ffff00';
      p.pulse=p.el.animate([{boxShadow:dim},{boxShadow:'0 0 0 3px #00ffff,0 0 18px #00ffffaa'},{boxShadow:dim}],{duration:500,iterations:3,easing:'ease-in-out'});
    }
  });
}
function layerButtons(){
  const list=Object.keys(kinds).filter(k=>items.some(p=>p.k===k));
  $('layers').innerHTML=list.map(k=>{
    const [name,color]=kinds[k];
    return '<button class="layer" style="--color:'+color+'" role="switch" data-layer="'+k+'" aria-checked="'+pref.layers.includes(k)+'">'+icon(k)+'<span class="layerName">'+name+'</span><span class="count">'+items.filter(p=>p.k===k).length+'</span><span class="switch"></span></button>';
  }).join('');
  $('all').textContent=list.some(k=>pref.layers.includes(k))?'全部隐藏':'全部显示';
  $('layers').querySelectorAll('button').forEach(btn=>btn.onclick=()=>{
    const k=btn.dataset.layer;
    pref.layers=pref.layers.includes(k)?pref.layers.filter(v=>v!==k):[...pref.layers,k];
    if(active?.k===k)clearInfo();
    layerButtons();save();schedule();pulseLayer(k);
    $('layers').querySelector('[data-layer="'+k+'"]').focus({preventScroll:true});
  });
}
$('all').onclick=()=>{pref.layers=$('all').textContent==='全部隐藏'?[]:Object.keys(kinds);clearInfo();save();layerButtons();schedule();Object.keys(kinds).forEach(pulseLayer)};
function clearSearch(){$('search').value='';$('filterArea').hidden=false;$('results').hidden=true}
$('clearSearch').onclick=clearSearch;
$('search').oninput=()=>{
  const query=$('search').value.trim().toLowerCase();
  if(!query)return clearSearch();
  const found=items.filter(p=>[p.t,p.en||'',kinds[p.k][0]].join(' ').toLowerCase().includes(query));
  $('filterArea').hidden=true;$('results').hidden=false;$('matches').textContent='搜索结果 · '+found.length;
  $('items').innerHTML=found.length?found.map(p=>'<button class="result" data-index="'+p.index+'" style="--color:'+kinds[p.k][1]+'">'+icon(p.k)+esc(p.t)+'<small>'+kinds[p.k][0]+'</small></button>').join(''):'<p>没有匹配地点，试试其他名称。</p>';
  $('items').querySelectorAll('button').forEach(btn=>btn.onclick=()=>{
    const p=items[+btn.dataset.index];
    if(!pref.layers.includes(p.k)){pref.layers.push(p.k);save();layerButtons();requestAnimationFrame(()=>pulseLayer(p.k))}
    if(compact())drawer(false);clearSearch();stopMeasure();
    if(p.floor)setLevel(p.floor);
    [px,py]=p.uv;zoom=Math.max(zoom,2.2);showInfo(p);
  });
};
$('search').onkeydown=e=>{if(e.key==='Enter'&&$('search').value)$('items').querySelector('button')?.click();if(e.key==='Escape'){clearSearch();$('search').blur()}};

// Decorative contours are drawn only behind the map, never used as elevation data.
function backdrop(){
  const c=$('contours'),ctx=c.getContext('2d');
  c.width=sx;c.height=sy;
  const field=(u,v)=>Math.sin(u/135+Math.sin(v/81)*.68)+Math.cos(v/102-u/205)+.38*Math.sin(u/56+v/66)+.15*Math.cos(v/29+u/26)+.045*Math.sin(u/12-v/16);
  const step=6;let grid=[];
  for(let x=0;x<=sx+step;x+=step){
    grid.push([]);for(let y=0;y<=sy+step;y+=step)grid.at(-1).push(field(x,y));
  }
  ctx.lineWidth=.85;ctx.strokeStyle='rgba(145,168,155,0.105)';ctx.beginPath();
  for(let i=0;i<grid.length-1;i++)for(let j=0;j<grid[0].length-1;j++){
    const a=grid[i][j],b=grid[i+1][j],c=grid[i+1][j+1],d=grid[i][j+1];
    for(let v=Math.ceil(Math.min(a,b,c,d)*6)/6;v<=Math.max(a,b,c,d);v+=1/6){
      let start=true;
      const line=(x,y)=>{ctx[start?'moveTo':'lineTo']((i+x)*step,(j+y)*step);start=!start};
      if((a<v)!==(b<v))line((v-a)/(b-a),0);
      if((b<v)!==(c<v))line(1,(v-b)/(c-b));
      if((c<v)!==(d<v))line((v-d)/(c-d),1);
      if((d<v)!==(a<v))line(0,(v-a)/(d-a));
    }
  }
  ctx.stroke();
}
function fitMap(){
  px=proj.width/2;py=proj.height/2;zoom=1;
  clearInfo();resize();
}
function resize(){
  sx=view.clientWidth;sy=view.clientHeight;
  base=Math.min((sx-(compact()?36:92))/proj.width,(sy-143)/proj.height);
  base=Math.max(.03,base);
  if(sx!==$('contours').width||sy!==$('contours').height)backdrop();
  schedule();
}
function screen([u,v]){return [sx/2+(u-px)*scale,sy/2+(v-py)*scale]}
function world([u,v]){return [px+(u-sx/2)/scale,py+(v-sy/2)/scale]}
function local(e){const r=view.getBoundingClientRect();return [e.clientX-r.left,e.clientY-r.top]}
function schedule(){scheduleFloat();if(!frame)frame=requestAnimationFrame(render)}
function place(el,x,y){el.style.left=x+'px';el.style.top=y+'px'}
function setZoom(factor,x=sx/2,y=sy/2){
  const [u,v]=world([x,y]);
  zoom=clamp(zoom*factor,.55,24);scale=base*zoom;
  px=u-(x-sx/2)/scale;py=v-(y-sy/2)/scale;schedule();
}
function render(){
  $('terrain').classList.toggle('colorMap',!!pref.color);
  frame=0;scale=base*zoom;
  px=clamp(px,-sx*.28/scale,proj.width+sx*.28/scale);
  py=clamp(py,-sy*.28/scale,proj.height+sy*.28/scale);
  const [left,top]=screen([0,0]);
  const css=$('terrain').style;
  css.width=proj.width*scale+'px';css.height=proj.height*scale+'px';
  css.transform='translate('+left+'px,'+top+'px)';
  const ruler=[.5,1,2,5,10,20,25,50,100,200,500,1000,2000].filter(n=>n*scale<=130).pop()||.5;
  $('scale').style.width=ruler*scale+'px';$('scale').textContent=ruler+' m';
  $('grid').hidden=!pref.grid;$('grid').style.backgroundSize=ruler*scale+'px '+ruler*scale+'px';
  $('grid').style.backgroundPosition=left+'px '+top+'px';
  $('zoomIn').disabled=zoom>=24;$('zoomOut').disabled=zoom<=.55;
  view.style.setProperty('--label',pref.size+'px');
  let taken=[];
  // Keep icons and text legible at overview scale. Zooming resolves close points.
  const priority={pmc:2,scav:3,transit:4,boss:5,key:6,power:7,spawn:8,label:9};
  const rank=p=>p===active?-1:p.k==='label'&&p.rank<10?5.5:priority[p.k];
  for(const p of [...items].sort((a,b)=>rank(a)-rank(b))){
    const {el,k,uv}=p;
    const [x,y]=screen(uv);
    let visible=pref.layers.includes(k)&&x>-30&&y>-30&&x<sx+30&&y<sy+30;
    if((k==='key'||k==='label')&&p.floor&&level!==p.floor)visible=false;
    if(k==='label'&&p.rank>=10&&zoom<1.32&&p!==active)visible=false;
    let w=13,h=13,ox=0,oy=0;
    if(k==='label'){w=Array.from(p.t).reduce((sum,t)=>sum+(t.charCodeAt(0)>127?1:.6),0)*pref.size*.51+4;h=pref.size*.6}
    if(k==='spawn'){w=h=10}
    if(visible&&p!==active){
      const crowded=(dx,dy)=>taken.some(r=>Math.abs(x+dx-r.x)<w+r.w+3&&Math.abs(y+dy-r.y)<h+r.h+3);
      if(crowded(0,0)){
        visible=false;
        if(k==='label'||k==='scav'||k==='transit'){
          const offsets=k==='label'?[[0,-28],[0,28],[0,-44],[0,44]]:[[30,0],[-30,0],[0,-30],[0,30]];
          for(const [a,b] of offsets)if(!crowded(a,b)){ox=a;oy=b;visible=true;break}
        }
      }
    }
    el.hidden=!visible;
    if(visible){place(el,x+ox,y+oy);taken.push({x:x+ox,y:y+oy,w,h})}
  }
  $('player').hidden=$('pinLabel').hidden=!position;
  if(position){
    const [x,y]=screen(proj.project(position));
    place($('player'),x,y);
    const angle=proj.angle(position.yaw),head=$('player').firstElementChild;
    head.hidden=angle===null;head.style.transform='translateX(-50%) rotate('+angle+'deg)';
    const tag=$('pinLabel');tag.textContent=position.demo?'示例位置':position.old?'历史截图':position.floor!==level?floorName(position.floor):'';
    tag.hidden=!tag.textContent;place(tag,x,y+34);
  }
  if(active){
    const [x,y]=screen(active.uv),box=$('popup');
    const h=box.offsetHeight;
    place(box,clamp(x-118,10,sx-246),clamp(y>h+58?y-h-24:y+24,10,sy-h-10));
  }
  drawLines();showCoords(cursor||[sx/2,sy/2]);
}
function clearInfo(){
  active?.el?.classList.remove('chosen');active=null;$('popup').hidden=true;
}
function showInfo(item){
  clearInfo();active=item;
  item.el?.classList.add('chosen');
  const [category,color]=kinds[item.k]||['我的位置','#00ffff'];
  let note='';
  if(['pmc','scav'].includes(item.k))note='可用性与撤离条件以本局游戏为准。';
  if(item.k==='boss')note='可能刷新区域，无法反映本局实况。';
  if(item.k==='spawn')note='相邻小队出生点的代表位置。';
  if(position&&item!==position)note='距定位点 '+Math.round(Math.hypot(position.x-item.x,position.z-item.z))+' m · 直线距离';
  $('popup').innerHTML='<button aria-label="关闭详情">'+icon('x')+'</button><small class="category" style="--color:'+color+'">'+icon(item.k||'target')+category+'</small><strong>'+esc(pinName(item))+'</strong><small>X '+fmt(item.x)+'　Z '+fmt(item.z)+(item.floor?'　'+floorName(item.floor):'')+'</small><small>'+esc(note)+'</small>';
  $('popup').hidden=false;$('popup').querySelector('button').onclick=clearInfo;schedule();
}
function showCoords(pt){
  const {x,z}=proj.invert(...world(pt));
  $('coords').textContent='X '+fmt(x)+'   ·   Z '+fmt(z);
}
function drawLines(){
  let out='';
  const plot=(points,color,dash)=>{
    const visible=points.map(screen);
    out+='<polyline points="'+visible.map(pt=>pt.join(',')).join(' ')+'" stroke="'+color+'" stroke-width="2.5" fill="none" stroke-dasharray="'+dash+'"/>';
    for(const [x,y] of visible)out+='<circle cx="'+x+'" cy="'+y+'" r="4" fill="'+color+'" stroke="#141414"/>';
  };
  if(pref.trail&&tail.length>1)plot(tail,'#00ffff','5 5');
  if(measuring){
    plot(measure,'#00ffff','none');
    const dist=measure.reduce((s,[x,y],i)=>i?s+Math.hypot(x-measure[i-1][0],y-measure[i-1][1]):0,0);
    $('distance').textContent=measure.length<2?(measure.length?'请选择下一个点':'点击地图开始测距'):fmt(dist)+' m';
    $('undo').disabled=!measure.length;
  }
  $('routes').innerHTML=out;
}
function stopMeasure(){measure=[];measuring=false;view.classList.remove('measure');$('ruler').classList.remove('active');$('measuring').hidden=true;schedule()}
$('ruler').onclick=()=>{
  if(measuring)return stopMeasure();
  measuring=true;clearInfo();$('measuring').hidden=false;view.classList.add('measure');$('ruler').classList.add('active');schedule();
};
$('endMeasure').onclick=stopMeasure;$('undo').onclick=()=>{measure.pop();schedule()};
$('fit').onclick=fitMap;
$('zoomIn').onclick=()=>setZoom(1.4);$('zoomOut').onclick=()=>setZoom(1/1.4);
$('full').onclick=async()=>{
  try{if(document.fullscreenElement)await document.exitFullscreen();else await document.documentElement.requestFullscreen()}
  catch{notice('当前浏览器不支持网页全屏，请尝试 F11')}
};
document.onfullscreenchange=()=>{$('full').innerHTML=icon(document.fullscreenElement?'shrink':'full')};
view.onwheel=e=>{
  e.preventDefault();
  if(e.altKey){cycleLevel(e.deltaY>0?-1:1);return}
  setZoom(Math.exp(clamp(-e.deltaY*.002,-.55,.55)),...local(e));
};
const contacts=new Map();let start;
view.onpointerdown=e=>{
  if(e.button!==0)return;
  const pt=local(e);contacts.set(e.pointerId,pt);
  if(contacts.size===1){start=pt;dragged=false}
  if(!e.target.closest('button')||measuring)view.setPointerCapture(e.pointerId);
};
view.onpointermove=e=>{
  const now=local(e);cursor=now;showCoords(now);
  const before=contacts.get(e.pointerId);if(!before)return;
  if(!dragged&&contacts.size<2&&Math.hypot(now[0]-start[0],now[1]-start[1])<4)return;
  dragged=true;view.classList.add('dragging');
  if(!view.hasPointerCapture(e.pointerId))view.setPointerCapture(e.pointerId);
  if(contacts.size===2){
    const other=[...contacts.values()].find(x=>x!==before);
    const len=t=>Math.hypot(t[0]-other[0],t[1]-other[1]);
    setZoom(Math.max(1,len(now))/Math.max(1,len(before)),...other);
  }else{px-=(now[0]-before[0])/scale;py-=(now[1]-before[1])/scale;schedule()}
  contacts.set(e.pointerId,now);
};
view.onpointerup=view.onpointercancel=e=>{
  if(!contacts.has(e.pointerId))return;
  contacts.delete(e.pointerId);
  if(!contacts.size)view.classList.remove('dragging');
  if(e.type==='pointercancel'||dragged)return;
  if(measuring){measure.push(world(local(e)));schedule()}
  else if(!e.target.closest('button'))clearInfo();
};
view.onpointerleave=()=>{cursor=null};
view.ondblclick=e=>{if(!measuring&&!e.target.closest('button'))setZoom(1.65,...local(e))};
