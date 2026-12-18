const root=self.registration.scope;
const prefix='paperdesk-4-'+new URL(root).pathname+'-';
const cacheName=prefix+'__CACHE__';
const files=__ASSETS__.map(p=>new URL(p==='index.html'?'./':p,root).href);
const entry=new URL('index.html',root).href;
self.addEventListener('install',e=>e.waitUntil((async()=>{
  const cache=await caches.open(cacheName);
  try{await cache.addAll(files.map(url=>new Request(url,{cache:'reload',credentials:'same-origin',redirect:'error'})))}
  catch(err){await caches.delete(cacheName);throw err}
})()));
self.addEventListener('activate',e=>e.waitUntil((async()=>{
  for(const k of await caches.keys())if(k.startsWith(prefix)&&k!==cacheName)await caches.delete(k);
  await self.clients.claim()
})()));
self.addEventListener('fetch',e=>{
  if(e.request.method!=='GET')return;
  const url=new URL(e.request.url);url.hash='';url.search='';
  const key=url.href===entry?root:url.href;
  if(!files.includes(key))return;
  e.respondWith(caches.open(cacheName).then(c=>c.match(key)).then(res=>res||fetch(e.request)))
})
