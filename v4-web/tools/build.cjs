const fs=require('fs'),path=require('path'),crypto=require('crypto');
process.chdir(path.join(__dirname,'..'));
const sha=crypto.createHash('sha256');
const out=process.argv.includes('--private')?'private-dist':'dist';
const {runtime:resources}=require('./build-list.cjs');
for(const f of resources){
  const target=path.join(out,f);
  fs.mkdirSync(path.dirname(target),{recursive:true});
  let buf=f==='app.js'?Buffer.from(['app.js','actions.js','controls.js'].map(p=>fs.readFileSync(p,'utf8')).join('\n')):fs.readFileSync(f);
  if(out==='private-dist'){
    if(f==='app.js')buf=Buffer.from(buf.toString().replace("if('serviceWorker' in navigator&&window.isSecureContext)","if(false)")
       .replaceAll('外观与离线使用','外观与访问').replace('通过 HTTPS 或本机地址打开，首次联网加载完成后可离线使用。私密站点可由部署者关闭缓存。','此版本未启用离线缓存。重新打开站点时需要网络连接和有效授权。')
       .replace('只缓存应用资源，不保存文档。清理站点数据或设备存储不足时缓存可能失效。','浏览器可能记住访问凭据。在公用设备上请使用隐私窗口并在使用后关闭所有隐私窗口。'));
    if(f==='index.html')buf=Buffer.from(buf.toString().replace('>离线使用<','>在线访问<').replace('外观与离线设置','外观与访问'));
    if(f==='manifest.webmanifest')buf=Buffer.from(buf.toString().replace('，离线也能使用',''));
  }
  if(buf.length>25*1024*1024)throw Error('超出静态文件上限 '+f);
  fs.writeFileSync(target,buf);sha.update(f);sha.update(buf)
}
const sw=fs.readFileSync('sw.js','utf8');sha.update(sw);
const version=sha.digest('hex').slice(0,14);
fs.writeFileSync(path.join(out,'sw.js'),out==='dist'?sw.replace('__CACHE__',version).replace('__ASSETS__',JSON.stringify(resources)):"self.addEventListener('install',()=>self.skipWaiting());self.addEventListener('activate',e=>e.waitUntil(self.registration.unregister()))");
const headers=fs.readFileSync('deploy/headers.txt','utf8').replace(/\r/g,'');
fs.writeFileSync(path.join(out,'_headers'),out==='private-dist'?headers.replace(/\/sw\.js\n[\s\S]*?\/engine\//,'  Cache-Control: private, no-store\n/engine/'):headers);
const config=fs.readFileSync('deploy/site.conf','utf8');
fs.writeFileSync('deploy/site.private.conf',config.replace('    server_tokens off;', '    auth_basic "PaperDesk";\n    auth_basic_user_file /etc/nginx/paperdesk.htpasswd;\n    server_tokens off;').replace('"no-cache"','"private, no-store"'));
const {pack,sourceFiles}=require('./archive.cjs');
pack(path.join(out,'PaperDesk-Web-source.zip'),sourceFiles());
console.log(out,version,resources.length,'resources');
