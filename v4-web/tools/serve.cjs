const fs=require('fs'),path=require('path'),http=require('http');
const dir=path.resolve(__dirname,'..','dist');
const mime={'.html':'text/html; charset=utf-8','.js':'text/javascript; charset=utf-8','.css':'text/css; charset=utf-8','.svg':'image/svg+xml','.png':'image/png','.wasm':'application/wasm','.webmanifest':'application/manifest+json'};
mime['.zip']='application/zip';
const csp=fs.readFileSync(path.join(__dirname,'..','deploy','headers.txt'),'utf8').match(/Content-Security-Policy: (.+)/)[1];
const server=http.createServer((req,res)=>{
  let f;try{
    const url=new URL(req.url,'http://127.0.0.1');
    const name=decodeURIComponent(url.pathname==='/'?'/index.html':url.pathname);
    if (/[:\x00\\]/.test(name))throw Error();
    f=path.resolve(dir,'.'+name)
  }catch{res.writeHead(400).end();return}
  if(!['GET','HEAD'].includes(req.method)||!f.startsWith(dir+path.sep)||!fs.existsSync(f)||!fs.statSync(f).isFile()){res.writeHead(404).end();return}
  res.writeHead(200,{'Content-Type':mime[path.extname(f)]||'text/plain; charset=utf-8','Content-Security-Policy':csp,'Cache-Control':'no-cache','X-Content-Type-Options':'nosniff','Content-Length':fs.statSync(f).size});
  if(req.method==='HEAD')res.end();else fs.createReadStream(f).pipe(res)
});
server.listen(Number(process.argv[2])||48632,'127.0.0.1',()=>{
  const address='http://127.0.0.1:'+server.address().port+'/';
  console.log('PaperDesk · '+address+'   Ctrl+C to stop');
  if(process.argv.includes('--open')&&process.platform==='win32')
    require('node:child_process').execFile('rundll32.exe',['url.dll,FileProtocolHandler',address],{windowsHide:true},()=>{});
});
server.on('error',e=>{console.error(e.code==='EADDRINUSE'?'Port in use. Close any previous preview window and retry.':e.message);process.exitCode=1});
