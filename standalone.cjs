const fs=require('node:fs'),vm=require('node:vm'),path=require('node:path');
const read=(name,encoding='utf8')=>fs.readFileSync(path.join(__dirname,'dist',name),encoding);
const css=read('ui.css').replace('industrial.jpg','data:image/jpeg;base64,'+read('industrial.jpg','base64'));
const notice=read('NOTICE.txt')+'\n'+read('map-license.txt');
const code=['atlas','engine','icons','app','floating','tracking'].map(n=>read(n+'.js')).join('\n;\n')
 .replace('href="NOTICE.txt" target="_blank"','href="data:text/plain;base64,'+Buffer.from(notice).toString('base64')+'" download="NOTICE.txt"');
const html=read('index.html').replaceAll('dragon.svg','data:image/svg+xml;base64,'+read('dragon.svg','base64')).replace('<link rel="stylesheet" href="ui.css">',()=>'<style>'+css+'</style>')
 .replace(/<script src="atlas\.js">[\s\S]*?<\/body>/,()=>'<noscript>请下载后使用 Edge 或 Chrome 打开此文件，并允许 JavaScript。</noscript><script>\n(()=>{\n'+code.replace(/<\/script/gi,'<\\/script')+'\n})();\n</script></body>');
if(!html.includes('<style>')||/<script src=|<link rel="stylesheet"|industrial\.jpg/.test(html))throw Error('Incomplete bundle');
new vm.Script(html.match(/<script>([\s\S]*)<\/script>/)[1]);
const total=vm.runInNewContext(read('atlas.js')+'\n'+read('engine.js')+'\natlas.filter(m=>m.svg.includes("<svg")&&Navigation.projection(m).width>0).length');
if(total!==11)throw Error('Map data missing');
fs.writeFileSync(path.join(__dirname,'UT-TFM-Color.html'),html);
console.log(total,Buffer.byteLength(html));

