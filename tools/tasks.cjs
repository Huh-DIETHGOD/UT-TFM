// Run with Node.js 20+ from the repository root. Only public regular-mode data.
const fs=require('node:fs');
const get=async path=>{
 const res=await fetch('https://json.tarkov.dev/regular/'+path,{signal:AbortSignal.timeout(45000)});
 if(!res.ok)throw Error(path+' '+res.status);
 return (await res.json()).data;
};
async function run(){
 const [source,maps,en]=await Promise.all(['tasks','maps','tasks_en'].map(get));
 let zh;
 for(const lang of ['zh','zh-cn','ch','zh-tw']){
  try{const t=await get('tasks_'+lang);if(t&&/[\u4e00-\u9fff]/.test(JSON.stringify(t))){zh=t;console.log('Locale',lang);break}}catch{}
 }
 if(!zh)throw Error('Chinese translations unavailable');
 const text=(k,lang=zh)=>String(lang[k]||en[k]||k||'').trim();
 const gameMaps=Object.fromEntries(Object.entries(maps.maps).map(([id,m])=>[id,m.normalizedName]));
 const mapName=k=>gameMaps[k]||k;
 const traders={'656f0f98d80a697f855d34b1':'装甲车司机 BTR Driver','54cb50c76803fa8b248b4571':'普拉波尔 Prapor','54cb57776803fa99248b456e':'治疗师 Therapist','58330581ace78e27b8b10cee':'滑雪者 Skier','5935c25fb3acc3127c3d8cd9':'和平卫士 Peacekeeper','5a7c2eca46aef81a7ca2145d':'机械师 Mechanic','5ac3b934156ae10c4430e83c':'服装商 Ragman','5c0647fdd443bc2504c2d371':'耶格 Jaeger','579dc571d53a0658a154fbec':'黑商 Fence','638f541a29ffd1183d187f57':'灯塔商人 Lightkeeper','6617beeaa9cfa777ca915b7c':'裁判 Ref'};
 const tasks=Object.values(source.tasks).map(t=>{
  const locations=new Set(),pins=[];
  function add(k){const v=mapName(k);if(v&&v!=='any'&&typeof v==='string')locations.add(v)}
  add(t.map);
  const steps=t.objectives.map(obj=>{
   for(const k of obj.maps||[])add(k);
   const label=text(obj.description);
   for(const z of [...obj.zones||[],...obj.possibleLocations||[]]){
    const map=mapName(z.map||t.map);add(map);const p=z.position;
    if(map&&p&&[p.x,p.y,p.z].every(Number.isFinite)&&!pins.some(a=>a.map===map&&Math.hypot(a.x-p.x,a.z-p.z)<1&&Math.abs(a.y-p.y)<2))
     pins.push({map,x:p.x,y:p.y,z:p.z,step:label});
   }
   return (obj.optional?'[可选] ':'')+label;
  }).filter(Boolean);
  return {id:t.id,name:text(t.name),en:text(t.name,en),trader:traders[t.trader]||t.trader,level:t.minPlayerLevel||0,xp:t.experience||0,maps:[...locations],steps,pins,requires:(t.taskRequirements||[]).map(r=>r.task?.id||r.task).filter(Boolean)};
 }).filter(t=>t.id&&t.name).sort((a,b)=>a.level-b.level||a.en.localeCompare(b.en));
 if(tasks.length<300||new Set(tasks.map(t=>t.id)).size!==tasks.length||tasks.filter(t=>/[\u4e00-\u9fff]/.test(t.name)).length<200)throw Error('Invalid task snapshot');
 const db={version:1,updated:new Date().toISOString().slice(0,10),source:'https://json.tarkov.dev/regular/tasks',tasks};
 console.log('Stats',tasks.length,tasks.filter(t=>t.pins.length).length,tasks.reduce((s,t)=>s+t.pins.length,0));
 console.log('Example',JSON.stringify(tasks.find(t=>t.pins.length)||tasks[0]).slice(0,600));
 const old=JSON.parse(fs.readFileSync('data/tasks.json','utf8'));
 const path='data/sync.json';
 const last=fs.existsSync(path)?JSON.parse(fs.readFileSync(path,'utf8')):null;
 const byId=list=>new Map(list.map(q=>[q.id,q]));
 const before=byId(old.tasks),after=byId(tasks);
 const added=tasks.filter(q=>!before.has(q.id));
 const removed=old.tasks.filter(q=>!after.has(q.id));
 const changed=tasks.filter(q=>before.has(q.id)&&JSON.stringify(q)!==JSON.stringify(before.get(q.id)));
 const countPins=list=>list.reduce((n,q)=>n+q.pins.length,0);
 if(removed.length>old.tasks.length*.05||added.length>old.tasks.length*.25||countPins(tasks)<countPins(old.tasks)*.85||tasks.some(q=>!q.en||!q.trader||!q.steps.length||!q.steps.every(s=>typeof s==='string'&&s.trim())||!Number.isInteger(q.xp)||!Number.isInteger(q.level)||q.pins.some(p=>typeof p.map!=='string'||Math.abs(p.x)>10000||Math.abs(p.z)>10000)))throw Error('Suspicious task changes - review before publishing');
 const sample=['5936d90786f7742b1420ba5b','5936da9e86f7742d65037edf','5d2495a886f77425cd51e403','5967733e86f774602332fc84'];
 if(sample.some(id=>!after.has(id)))throw Error('Missing reference tasks');
 const fetchRef=async url=>{
  const r=await fetch(url,{headers:{'User-Agent':'UT-TFM-catalog/1.0 (https://github.com/Huh-DIETHGOD/UT-TFM)'},signal:AbortSignal.timeout(12000)});
  if(!r.ok)throw Error('reference unavailable');
  return r.text();
 };
 let other=[];
 try{other=JSON.parse(await fetchRef('https://raw.githubusercontent.com/TarkovTracker/tarkovdata/master/quests.json'))}catch{}
 const checks=[];
 for(const id of sample){
  const q=after.get(id),match=other.find(t=>t.gameId===id);
  let wiki='未获取';
  try{
   const title=encodeURIComponent(q.en.replace(/ /g,'_'));
   const html=await fetchRef('https://escapefromtarkov.fandom.com/wiki/'+title);
   const heading=html.match(/<h1\b[^>]*>([\s\S]*?)<\/h1>/i)?.[1].replace(/<[^>]*>/g,'').trim();
   const merchant=html.replace(/<[^>]*>/g,' ').replace(/\s+/g,' ').match(/(?:Given by|Trader|Giver)\s*:?\s*(Prapor|Therapist|Mechanic)\b/i)?.[1];
   if(heading)wiki=heading.toLowerCase()!==q.en.toLowerCase()?'名称待核对':merchant?(q.trader.toLowerCase().includes(merchant.toLowerCase())?'名称和商人一致':'商人待核对'):'仅名称一致';
  }catch{}
  const tracker=!match?'未获取':match.title.toLowerCase()===q.en.toLowerCase()?'名称一致':'名称差异';
  checks.push(q.name+' · Wiki '+wiki+' / Tracker '+tracker);
 }
 const now=new Date().toISOString();
 const names=arr=>arr.map(t=>t.name);
 const log={time:now,added:names(added),removed:names(removed),changed:names(changed)};
 const history=last?.history||[];
 const different=added.length+removed.length+changed.length>0;
 if(different||!last)history.unshift(log);
 if(different)fs.writeFileSync('data/tasks.json',JSON.stringify(db));
 const body=fs.readFileSync('data/tasks.json');
 const digest=require('node:crypto').createHash('sha256').update(body).digest('hex');
 const meta={version:1,checked:now,published:different?now:last?.published||old.updated,sha256:digest,count:tasks.length,checks,history:history.slice(0,12)};
 fs.writeFileSync(path,JSON.stringify(meta,null,2)+'\n');
 console.log('Sync OK',meta.count,added.length,changed.length,removed.length,checks);
}
run().catch(e=>{console.error(e);process.exitCode=1});
