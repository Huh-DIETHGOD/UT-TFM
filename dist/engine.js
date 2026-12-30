// EFT world coordinates are in metres; Y is elevation. Screen Y increases down.
const Navigation = (() => {
  const number = String.raw`[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:e[+-]?\d+)?`;
  const tuple = n => Array(n).fill('(' + number + ')').join('\\s*,\\s*');
  const filePattern = new RegExp('(?:^|_)\\s*'+tuple(3)+'\\s*_\\s*'+tuple(4)+'(?=\\s*(?:_|$|\\.(?:png|jpg|jpeg)$))','i');
  const positionPattern = new RegExp('^\\s*'+tuple(3)+'\\s*$','i');
  function parse(value) {
    const name = String(value).trim().replace(/^["']|["']$/g,'').split(/[\\/]/).pop().replaceAll('，',',');
    const match = name.match(filePattern) || name.match(positionPattern);
    if (!match) return null;
    const list=match.slice(1).map(Number);
    if (!list.every(Number.isFinite)) return null;
    const [x,y,z]=list;
    let yaw=null;
    if (list.length===7) {
      const norm=Math.hypot(...list.slice(3));
      if (norm>0.001 && Number.isFinite(norm)) {
        const [a,b,c,d]=list.slice(3).map(n=>n/norm);
        // Rotate Unity's forward vector, then project onto the XZ plane.
        const east=2*(a*c+b*d), forward=1-2*(a*a+b*b);
        if (Math.hypot(east,forward)>1e-5)
          yaw=(Math.atan2(east,forward)*180/Math.PI+360)%360;
      }
    }
    return {x,y,z,yaw};
  }
  function projection(map) {
    const [[x1,z1],[x0,z0]]=map.bounds;
    const r=map.rotation;
    const width=r===180?x1-x0:z0-z1, height=r===180?z0-z1:x1-x0;
    function project({x,z}) {
      if(r===90) return [z0-z,x1-x];
      if(r===270) return [z-z1,x-x0];
      return [x1-x,z-z1];
    }
    function invert(u,v){
      if(r===90) return {x:x1-v,z:z0-u};
      if(r===270) return {x:x0+v,z:z1+u};
      return {x:x1-u,z:z1+v};
    }
    function valid(p) {
      // Some exfil zones extend a few metres beyond the drawn boundary.
      const [u,v]=project(p), pad=Math.min(22,Math.max(width,height)*.035);
      return u>=-pad && v>=-pad && u<=width+pad && v<=height+pad;
    }
    const angle=yaw=>yaw==null?null:(yaw+360-r)%360;
    return {project,invert,valid,angle,width,height};
  }
  const within=(v,x,y)=>v>=Math.min(x,y)&&v<=Math.max(x,y);
  function level(m,{x,y,z}) {
    let found=1, best=-Infinity;
    for (const f of m.floors) for(const [min,max,rects] of f.regions||[]){
      if(y<min||y>=max)continue;
      if(rects?.length&&!rects.some(([[a,b],[c,d]])=>within(x,a,c)&&within(z,b,d)))continue;
      const score=(rects?.length?1e6:0)+min;
      if(score>best){best=score;found=f.n}
    }
    return found;
  }
  // Only read metadata. A file handle is never decoded, uploaded, written or removed.
  async function scan(dir, seen, first=false) {
    const names=new Set(),fresh=[];
    for await(const handle of dir.values()){
      if(handle.kind!=='file'||!/\.(png|jpe?g)$/i.test(handle.name))continue;
      const name=handle.name;
      names.add(name);
      if(!seen.has(name)&&parse(name))fresh.push(handle);
    }
    // For a directory with many old screenshots, only compare timestamps within
    // the most recent in-game minute. Counters and positions are not chronological.
    function stamp(h){return h.name.match(/^(\d{4}-\d\d-\d\d\[\d\d-\d\d\])/)?.[1]||''}
    let candidates=fresh;
    if(first&&fresh.length>50){
      let last=fresh.reduce((s,h)=>stamp(h)>s?stamp(h):s,'');
      candidates=fresh.filter(h=>stamp(h)===last||!stamp(h));
    }
    const updates=[];
    for(const handle of candidates){
      try{
        const file=await handle.getFile();
        updates.push({name:handle.name,when:file.lastModified,position:parse(handle.name)});
      }catch(error){
        if(error.name==='NotAllowedError'||error.name==='SecurityError')throw error;
        names.delete(handle.name);
      }
    }
    updates.sort((a,b)=>a.when-b.when);
    return {names,updates:first?updates.slice(-1):updates};
  }
  return {parse,projection,level,scan};
})();
if(typeof module!=='undefined')module.exports=Navigation;
