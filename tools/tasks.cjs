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
 fs.mkdirSync('data',{recursive:true});fs.writeFileSync('data/tasks.json',JSON.stringify(db));
}
run().catch(e=>{console.error(e);process.exitCode=1});
