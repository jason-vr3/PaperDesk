// Optional Windows loopback smoke test. Supply the path to an unpacked Nginx distribution.
const fs=require('node:fs'),path=require('node:path'),crypto=require('node:crypto'),assert=require('node:assert/strict');
const {execFileSync,spawn}=require('node:child_process');
const {chromium}=require('playwright');
const root=path.resolve(process.argv[2]),exe=path.join(root,'nginx.exe');
const opt={cwd:root,windowsHide:true}, slash=s=>s.replaceAll('\\','/');
const token=crypto.randomBytes(20).toString('hex');
const temp=fs.mkdtempSync(path.resolve('qa','nginx-check-'));
const user='paper-test',authpath=path.join(temp,'check.htpasswd'),conf=path.join(temp,'test.conf');
const config=(priv)=>fs.readFileSync('deploy/site'+(priv?'.private':'')+'.conf','utf8')
  .replace('listen 80;', 'listen 127.0.0.1:'+(priv?48636:48635)+';')
  .replace('/srv/paperdesk','"'+slash(path.resolve(priv?'private-dist':'dist'))+'"')
  .replace('/etc/nginx/mime.types','"'+slash(root)+'/conf/mime.types"')
  .replace('/etc/nginx/paperdesk.htpasswd','"'+slash(authpath)+'"');
fs.writeFileSync(authpath,user+':{PLAIN}'+token+'\n',{mode:0o600});
fs.writeFileSync(conf,'pid "' + slash(temp)+'/nginx.pid";\nmaster_process off;\ndaemon off;\nevents { worker_connections 64; }\nhttp {\n'+config(false)+'\n'+config(true)+'\n}');
const args=['-p',slash(root)+'/', '-c',slash(conf)];
(async()=>{
  let proc,br;
  try{
    console.log(execFileSync(exe,[...args,'-t'],opt).toString());
    proc=spawn(exe,args,{...opt,stdio:'inherit'});
    await new Promise(r=>setTimeout(r,850));assert.equal(proc.exitCode,null);
    const pub='http://127.0.0.1:48635/',priv='http://127.0.0.1:48636/';
    const headers={Authorization:'Basic '+Buffer.from(user+':'+token).toString('base64')};
    for(const name of ['','index.html','app.js','sw.js','engine/worker.js','engine/vendor/mupdf-wasm.wasm','manifest.webmanifest']){
      for (const [url,opts,status] of [[pub,{},200],[priv,{},401],[priv,{headers},200]]){
        const resp=await fetch(url+name,{method:'HEAD',...opts});
        assert.equal(resp.status,status,name+' '+url);
        if(status===200){
          if(name.endsWith('wasm'))assert.equal(resp.headers.get('content-type'),'application/wasm');
          if(url===priv)assert.match(resp.headers.get('cache-control'),/no-store/);
          assert.match(resp.headers.get('content-security-policy'),/wasm-unsafe-eval/);
        }
      }
    }
    console.log('Nginx public and Basic auth status, MIME, CSP, no-store checks passed');
    br=await chromium.launch({channel:'chrome',headless:true});
    for(const url of [pub,priv]){
      const ctx=await br.newContext(url===pub?{}:{httpCredentials:{username:user,password:token}});
      const page=await ctx.newPage();
      page.setDefaultTimeout(40000);
      await page.goto(url);
      if(url===pub)await page.getByText('已可离线使用').waitFor();
      else{await page.getByText('在线访问').waitFor();assert.equal(await page.evaluate(async()=>(await navigator.serviceWorker.getRegistrations()).length),0)}
      await page.click('[data-act="sample"]');await page.click('[data-act="export"]');await page.click('#go');await page.waitForSelector('#download');
      console.log('Nginx browser export OK',url);
      await ctx.close()
    }
  }finally{
    if(br)await br.close();
    if(proc&&proc.exitCode===null){
      try{execFileSync(exe,[...args,'-s','quit'],opt)}catch{proc.kill()}
      await new Promise(r=>setTimeout(r,650));if(proc.exitCode===null)proc.kill();
    }
    fs.unlinkSync(authpath)
  }
})().catch(err=>{console.error(err);process.exitCode=1})

