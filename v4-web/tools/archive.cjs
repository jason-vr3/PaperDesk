// Reproducible ZIP writer for the small, fixed set of PaperDesk release files.
// Node >= 22. UTF-8 paths, deflate, no time zone or host path in the archive.
const fs=require('node:fs'),path=require('node:path'),zlib=require('node:zlib');
const files=(dir)=>fs.readdirSync(dir,{recursive:true,withFileTypes:true})
  .filter(d=>d.isFile()).map(d=>path.relative(dir,path.join(d.parentPath,d.name)).replaceAll('\\','/')).sort();
function pack(target,entries){
  const parts=[],central=[];
  const u16=n=>{const b=Buffer.alloc(2);b.writeUInt16LE(n);return b};
  const u32=n=>{const b=Buffer.alloc(4);b.writeUInt32LE(n);return b};
  let offset=0;
  for(const [name,source] of entries){
    const label=Buffer.from(name),raw=fs.readFileSync(source),data=zlib.deflateRawSync(raw,{level:9});
    const fields=Buffer.concat([u16(20),u16(0x0800),u16(8),u16(0),u16(33),u32(zlib.crc32(raw)),u32(data.length),u32(raw.length),u16(label.length),u16(0)]);
    const local=Buffer.concat([u32(0x04034b50),fields,label]);
    parts.push(local,data);
    central.push(Buffer.concat([u32(0x02014b50),u16(20),fields,Buffer.alloc(10),u32(offset),label]));
    offset+=local.length+data.length;
  }
  const index=Buffer.concat(central);
  fs.writeFileSync(target,Buffer.concat([...parts,index,u32(0x06054b50),Buffer.alloc(4),u16(central.length),u16(central.length),u32(index.length),u32(offset),u16(0)]))
}
function sourceFiles(){
  const pinned=[
    '.gitignore','app.js','actions.js','controls.js','layout.js','icons.js','index.html','style.css','mark.svg','folder.svg','aurora.svg',
    'icon-192.png','icon-512.png','manifest.webmanifest','sw.js','LICENSE','LUCIDE-LICENSE.txt',
    'README.md','DEPLOY.md','VALIDATION.md','ENGINE.md','Launch-Web.cmd',
    'engine/manifest.json','engine/vendor/LICENSE','engine/vendor/README.md','engine/vendor/package.json',
    ...JSON.parse(fs.readFileSync('engine/manifest.json','utf8')),
    'engine/tests/check_output.py','engine/tests/suite.mjs','engine/tests/verify.mjs',
    'deploy/compose.private.yaml','deploy/compose.yaml','deploy/headers.txt','deploy/private-worker.mjs','deploy/bootstrap.conf','deploy/proxy-https.conf',
    'deploy/private.toml','deploy/public.toml','deploy/site.conf','deploy/site.private.conf',
    'tools/serve.cjs','tools/serve.py','tools/archive.cjs','tools/build.cjs','tools/build-list.cjs','tools/icons.cjs','tools/icons-png.cjs',
    'tools/check.cjs','tools/page-copy.cjs','tools/home-info.cjs','tools/rotated-crops.cjs','tools/preview-cost.cjs','tools/fixtures.py','tools/integration.cjs','tools/screens.cjs','tools/test-worker.mjs','tools/verify-nginx.cjs'
  ];
  return pinned.sort().map(s=>[s,s])
}
module.exports={sourceFiles,pack};
if(require.main===module){
  process.chdir(path.join(__dirname,'..'));
  const build=require('node:child_process').execFileSync;
  for(const flags of [[],['--private']])build(process.execPath,['tools/build.cjs',...flags],{stdio:'inherit'});
  fs.mkdirSync('release',{recursive:true});
  const title='release/PaperDesk-Web-v4.0-beta.3-';
  const publicFiles=require('./build-list.cjs').published.map(f=>[f,'dist/'+f]);
  pack(title+'public.zip',publicFiles);
  const secrets=/(\.key$|\.env|\.htpasswd|^\.wrangler|\.pem|\.dev\.vars)/;
  const deployment=['dist','private-dist'].flatMap(dir=>require('./build-list.cjs').published.map(f=>[dir+'/'+f,dir+'/'+f]));
  if(deployment.some(([p])=>secrets.test(p)))throw Error('Unexpected configuration file');
  pack(title+'deploy.zip',[...sourceFiles(),...deployment]);
  fs.copyFileSync('dist/PaperDesk-Web-source.zip',title+'source.zip');
  for(const name of files('release').filter(f=>f.endsWith('.zip')))console.log(name,fs.statSync('release/'+name).size);
}
