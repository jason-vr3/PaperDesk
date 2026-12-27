let scheme='system',offlineOK=false,install;
try{scheme=localStorage.getItem('paperdesk-theme')||'system'}catch{}
function applyTheme(){
  const dark=scheme==='dark'||(scheme==='system'&&matchMedia('(prefers-color-scheme:dark)').matches);
  document.documentElement.dataset.theme=dark?'dark':'light';
  getAct('theme').innerHTML=icons[dark?'Moon':'Sun'];
  document.querySelector('meta[name=theme-color]').content=dark?'#172b48':'#e6f2ff'
}
applyTheme();matchMedia('(prefers-color-scheme:dark)').addEventListener('change',applyTheme);
window.addEventListener('beforeinstallprompt',e=>{e.preventDefault();install=e});
function theme(){
  dialog('外观与离线使用',`<h3>界面外观</h3><div class="segments" id="themes">${[['system','跟随系统'],['light','浅色'],['dark','深色']].map(([k,t])=>`<button data-t="${k}" class="${scheme===k?'active':''}">${t}</button>`).join('')}</div>
  <h3>${offlineOK?'离线资源已就绪':'离线使用'}</h3><p>${offlineOK?'本机已缓存网页和 PDF 引擎。下次可在同一浏览器中离线打开。':'通过 HTTPS 或本机地址打开，首次联网加载完成后可离线使用。私密站点可由部署者关闭缓存。'}</p>
  <p>电脑可用浏览器的安装功能。iPhone 或 iPad 可在 Safari 中点分享，再选「添加到主屏幕」。</p>
  <p>只缓存应用资源，不保存文档。清理站点数据或设备存储不足时缓存可能失效。</p>
  <div class="dfoot">${install?button('install','安装到设备','Smartphone'):''}${button('close','完成','','primary')}</div>`);
  for(const b of $('themes').children)b.onclick=()=>{scheme=b.dataset.t;try{localStorage.setItem('paperdesk-theme',scheme)}catch{}applyTheme();theme()}
}
function help(){
  dialog('轻页 PaperDesk Web',`<p>${esc($('version').textContent)} · 作者 jason-vr3 · AI 辅助开发</p><h3>整理与导出</h3>
   <p>添加图片或 PDF，拖动缩略图排序。按住 Ctrl 或 Shift 多选，手机点缩略图的勾选框多选，双指缩放预览。通过「…」可移动、提取或插入指定页。</p>
   <p>「纸张」调整 A4 方向和边距。自动方向跟随内容，固定方向只改变纸张。导出可选全部、选中或指定页码。</p>
   <p>Ctrl+C 复制所选页，Ctrl+V 在选区后粘贴，保留复制时的旋转、裁剪和排版。页面仅可在当前标签页粘贴，新建或刷新后失效。Ctrl+D 直接创建副本。</p>
   <p>Ctrl+V 也可粘贴外部图片，Ctrl+Z 撤销，Ctrl+S 导出。Ctrl 加滚轮缩放，双击预览可放大工作区。</p>
   <h3>隐私与开源</h3><p>文件只在当前浏览器内处理，不上传、无遥测。关闭或刷新会丢失未下载的编辑内容。首页会从本站的 Cloudflare 接口读取访问 IP，使用 VPN 或代理时显示出口地址。应用不保存 IP。</p>
   <p><a href="./PaperDesk-Web-source.zip" download>下载本版本源码</a> · <a href="./LICENSE" target="_blank">AGPL-3.0-or-later</a> · <a href="./LUCIDE-LICENSE.txt" target="_blank">Lucide</a> · <a href="./engine/vendor/LICENSE" target="_blank">MuPDF.js</a></p>
   <div class="dfoot">${button('theme','外观与离线使用')}${button('close','知道了','','primary')}</div>`)
}
function sample(){
  const files=[];
  for(let i=0;i<3;i++){
    const c=document.createElement('canvas');c.width=i===1?1400:1000;c.height=i===1?1000:1414;
    const g=c.getContext('2d');g.fillStyle='white';g.fillRect(0,0,c.width,c.height);
    g.fillStyle='#196ae8';g.fillRect(80,88,47,47);g.font='bold 30px sans-serif';g.fillText('PAPERDESK    /    0'+(i+1),150,124);
    g.fillStyle='#193559';g.font='bold 62px sans-serif';g.fillText(['项目进度简报','季度工作计划','会议纪要'][i],80,270);
    g.fillStyle='#6a84a4';g.font='28px sans-serif';g.fillText('轻页  ·  示例文档     /     2026',80,330);
    const w=c.width-160;
    g.fillStyle='#eef6ff';g.fillRect(80,410,w,345);
    for(let n=0;n<7;n++){
      const h=[98,149,141,207,155,225,263][n];g.fillStyle=['#a0cdff','#4d96f8','#37bbaa'][i];
      g.fillRect(125+n*((w-60)/7),718-h,(w-100)/10,h)
    }
    for(let n=0;n<7;n++){g.fillStyle='#e0e8f3';g.fillRect(80,850+58*n,w*(n%3===2?.67:1),15)}
    files.push(new Promise(resolve=>c.toBlob(b=>resolve(new File([b],'示例 '+(i+1)+'.png',{type:'image/png'})))))
  }
  return Promise.all(files).then(v=>add(v))
}
async function act(a){
  if(a==='close'){close();return}
  if(pop.open)close();
  switch(a){
    case 'open':case 'add':pick();break;
    case 'insert':pick(true);break;
    case 'photo':$('camera').value='';$('camera').click();break;
    case 'paste':await paste();break;
    case 'sample':await sample();break;
    case 'organize':homeMode(false);break;
    case 'compressMode':homeMode(true);break;
    case 'help':case 'privacy':help();break;
    case 'theme':theme();break;
    case 'install':if(install){await install.prompt();install=null}break;
    case 'undo':restore(undo,redo);break;
    case 'redo':restore(redo,undo);break;
    case 'new':
      if(!dirty||!pages.length||await promptBox('新建文档','<p>当前修改尚未下载。继续后将清空页面和撤销记录。</p>','新建',()=>true))reset();
      break;
    case 'copy':duplicate();break;
    case 'delete':remove();break;
    case 'left':case 'right':edit(p=>({...p,rotation:(p.rotation+(a==='left'?270:90))%360}));break;
    case 'up':case 'down':shift(a==='up'?-1:1);break;
    case 'sort':{
      let n=await promptBox('移动所选页',`<label class="block">移到第几页（共 ${pages.length} 页）<input type="number" id="at" min="1" max="${pages.length}" value="${current+1}"></label>`,'移动',()=>{
        const n=Number($('at').value);if(n<1||n>pages.length||!Number.isInteger(n))throw Error('请输入有效页码。');return n
      });
      if(n){const list=pages.filter(p=>!selected.has(p.id)),items=selection(),start=Math.min(n-1,list.length);list.splice(start,0,...items);history();setPages(list,start,items)}
      break
    }
    case 'all':if(selected.size===pages.length)choose(current);else{selected=new Set(pages.map(p=>p.id));sync()}break;
    case 'prev':choose(current-1);break;
    case 'next':choose(current+1);break;
    case 'first':choose(0);break;
    case 'last':choose(pages.length-1);break;
    case 'paper':paperDialog();break;
    case 'more':more();break;
    case 'full':expand();break;
    case 'crop':await crop();break;
    case 'compress':output(true);break;
    case 'export':output();break;
    case 'extract':output(false,true);break;
    case 'zoomOut':magnify(1/1.2);break;
    case 'zoomIn':magnify(1.2);break;
    case 'zoom':dialog('预览大小',`<div class="menu">${button('fit','适合窗口','Maximize2')}${button('width','适合宽度','Scaling')}${button('actual','100%','Scan')}${button('double','200%','ZoomIn')}</div>`);break;
    case 'fit':case 'width':case 'actual':case 'double':zoom=({actual:1,double:2})[a]||a;preview();break
  }
}
document.addEventListener('click',safe(async e=>{
  const t=e.target.closest('[data-act]');if(t&&!t.disabled)await act(t.dataset.act)
}));
$('pageNo').onchange=e=>choose((parseInt(e.target.value)||1)-1);
$('pageNo').onkeydown=e=>{if(e.key==='Enter')e.target.blur()};
window.addEventListener('keydown',safe(async e=>{
  if(controller||pop.open||e.target.closest('input,select,textarea,[contenteditable]'))return;
  const mod=e.ctrlKey||e.metaKey,k=e.key.toLowerCase();
  if(k==='escape'&&document.body.classList.contains('expanded')){expand();return}
  const a=mod?({o:'open',s:'export',a:'all',d:'copy',z:e.shiftKey?'redo':'undo',y:'redo','+':'zoomIn','=':'zoomIn','-':'zoomOut','0':'fit'})[k]:({delete:'delete',arrowleft:'prev',arrowright:'next',pageup:'prev',pagedown:'next',home:'first',end:'last'})[k];
  if(!a||(!pages.length&&!['open','undo','redo'].includes(a)))return;
  e.preventDefault();
  if(a==='all'){selected=new Set(pages.map(p=>p.id));sync();return}
  await act(a)
}));
window.addEventListener('beforeunload',e=>{if(dirty&&pages.length){e.preventDefault();e.returnValue=''}});
homeMode(false);
// Cloudflare serves this path at the edge, including on custom domains.
// The optional label stays out of document views, exports and offline caches.
const accessIP=$('accessIP');
let ipRequest;
async function refreshIP(){
  ipRequest?.abort();
  accessIP.hidden=true;accessIP.textContent='';
  if(location.protocol!=='https:'||!navigator.onLine)return;
  const request=ipRequest=new AbortController();
  const timer=setTimeout(()=>request.abort(),4000);
  try{
    const res=await fetch('/cdn-cgi/trace',{signal:request.signal,credentials:'omit',
      redirect:'error',cache:'no-store',referrerPolicy:'no-referrer'});
    if(!res.ok||!res.headers.get('content-type')?.startsWith('text/plain'))return;
    const ip=(await res.text()).match(/^ip=([a-fA-F0-9:.]{2,45})$/m)?.[1];
    if(!ip||request.signal.aborted)return;
    if(ip.includes(':'))new URL('https://['+ip+']/'); // Reject malformed IPv6.
    else if(!/^\d{1,3}(?:\.\d{1,3}){3}$/.test(ip)||ip.split('.').some(n=>+n>255))return;
    accessIP.textContent='IP '+ip;accessIP.hidden=false
  }catch{/* Offline, non-Cloudflare hosts and restricted networks need no prompt. */}
  finally{clearTimeout(timer)}
}
window.addEventListener('pageshow',refreshIP);
window.addEventListener('online',refreshIP);
window.addEventListener('offline',refreshIP);
if('serviceWorker' in navigator&&window.isSecureContext){
  navigator.serviceWorker.register('./sw.js',{scope:'./'}).then(()=>navigator.serviceWorker.ready).then(async()=>{
    const keys=await caches.keys();
    offlineOK=keys.some(k=>k.startsWith('paperdesk-4-'));
    if(offlineOK)$('offline').querySelector('span').textContent='已可离线使用'
  }).catch(()=>{});
}
