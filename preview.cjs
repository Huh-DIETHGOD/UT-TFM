const {createServer}=require('node:http');
const fs=require('node:fs'),path=require('node:path');
const types={'.html':'text/html; charset=utf-8','.js':'text/javascript; charset=utf-8','.css':'text/css; charset=utf-8','.jpg':'image/jpeg','.txt':'text/plain; charset=utf-8'};
createServer((req,res)=>{
 const url=req.url.split('?')[0];
 const name=url==='/'?'index.html':url.slice(1);
 const type=types[path.extname(name)];
 if(!type||!/^[\w.-]+$/.test(name)){res.writeHead(404);return res.end()}
 fs.readFile(path.join(__dirname,'dist',name),(err,buf)=>{
   if(err){res.writeHead(404);return res.end()}
   res.writeHead(200,{'content-type':type,'cache-control':'no-store'});res.end(buf);
 });
}).listen(4386,'127.0.0.1',()=>console.log('http://127.0.0.1:4386/'));
