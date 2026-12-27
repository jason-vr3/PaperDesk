import {icons} from './icons.js';
import {addSource,removeSource,renderBitmap,exportPDF} from './engine/index.js';
import {clamp,draw,paper,parseRange,size,cropEditor} from './layout.js';
const $=id=>document.getElementById(id);
const button=(act,label,icon,cls='')=>`<button type="button" data-act="${act}" class="${cls}">${icons[icon]||''}${label}</button>`;
const esc=v=>String(v).replace(/[<>&"']/g,c=>({'<':'&lt;','>':'&gt;','&':'&amp;','"':'&quot;',"'":'&#39;'}[c]));
const getAct=a=>document.querySelector(`[data-act="${a}"]`);
document.querySelectorAll('[data-i]').forEach(i=>i.outerHTML=icons[i.dataset.i]||'');
let seq=0,pages=[],selected=new Set(),current=0,anchor=0,undo=[],redo=[],preserve=false,dirty=false,zoom='fit',compressMode=false;
let pageClip=null;
let sourceInfo=new Map(),lastResult=null,controller=null,previewSeq=0,dropAt=-1,askInsert=false,flashTimer,jobId=0;
const isMobile=()=>matchMedia('(max-width:740px)').matches;
const selection=()=>pages.filter(p=>selected.has(p.id));
const pop=$('pop'),surface=$('surface'),sheet=$('sheet');
const safe=fn=>async(...args)=>{try{return await fn(...args)}catch(e){error(e)}};
function flash(t){clearTimeout(flashTimer);$('toast').textContent=t;$('toast').hidden=false;flashTimer=setTimeout(()=>$('toast').hidden=true,4200)}
function error(e){
  if(e.name==='AbortError')return flash('已取消');
  const msg=e.message||'处理未完成，请检查文件后重试。';
  if(pop.open&&$('warning')){$('warning').textContent=msg;$('warning').hidden=false}
  else{dialog('处理未完成',`<p>${esc(msg)}</p><div class="dfoot">${button('close','知道了','','primary')}</div>`)}
}
let disposeCrop;
function finishCrop(){
  if(!disposeCrop)return;
  disposeCrop();disposeCrop=null;
  pop.replaceChildren()
}
function dialog(title,body,cls=''){
  finishCrop();
  pop.className='glass '+cls;
  pop.innerHTML=`<div class="dhead"><h2 id="dlgtitle">${esc(title)}</h2><button data-act="close" aria-label="关闭">${icons.X}</button></div>${body}<div id="warning" class="tip danger" role="alert" hidden></div>`;
  pop.setAttribute('aria-labelledby','dlgtitle');if(!pop.open)pop.showModal();
  pop.scrollTop=0;
}
let pendingPrompt;
function close(value=null){
  if(pop.open)pop.close();
  finishCrop();
  if($('pwd'))$('pwd').value='';
  const done=pendingPrompt;pendingPrompt=null;done?.(value)
}
pop.oncancel=e=>{e.preventDefault();close()};
function promptBox(title,body,ok,read){
  return new Promise(resolve=>{
    dialog(title,body+`<div class="dfoot">${button('close','取消')}<button class="primary" id="submit">${ok}</button></div>`);
    pendingPrompt=resolve;
    $('submit').onclick=safe(()=>close(read()));
    const input=pop.querySelector('input'); if(input){input.focus();input.onkeydown=e=>{if(e.key==='Enter')$('submit').click()}}
  })
}
function waitStart(name,canCancel=true){
  const id=++jobId;controller=new AbortController();$('job').textContent=name;$('progress').removeAttribute('value');
  $('progressMessage').textContent='正在准备…';$('cancelJob').hidden=!canCancel;
  $('busy').showModal();
  return {id,signal:controller.signal}
}
function waitEnd(id){if(id===jobId){$('busy').close();controller=null}}
function progress(r,message){$('progress').value=clamp(r,0,1);$('progressMessage').textContent=message}
$('cancelJob').onclick=()=>{controller?.abort();$('progressMessage').textContent='正在取消…'};
$('busy').oncancel=e=>{e.preventDefault();if(!$('cancelJob').hidden)$('cancelJob').click()};
function take(){return {pages,current,selected:new Set(selected),preserve,dirty}}
function history(){undo.push(take());if(undo.length>50)undo.shift();redo=[];dirty=true}
function restore(from,to){
  if(!from.length)return;
  to.push(take());({pages,current,selected,preserve,dirty}=from.pop());anchor=current;refresh();
}
function releaseUnused(){
  const live=new Set(pageClip?.pages.map(p=>p.sourceId));
  for(const state of [...undo,...redo,{pages}]){
    for(const p of state.pages)live.add(p.sourceId);
    if(live.size===sourceInfo.size)return
  }
  for(const id of sourceInfo.keys())if(!live.has(id)){
    removeSource(id);sourceInfo.delete(id);
    for(const k of cache.keys())if(k.startsWith(id+'|'))evict(k);
  }
}
function reset(){
  pageClip=null;askInsert=false;$('picker').value='';$('camera').value='';
  close();pages=[];selected.clear();current=anchor=0;undo=[];redo=[];preserve=dirty=false;zoom='fit';discardOutput();
  for(const key of cache.keys())evict(key);
  releaseUnused();document.body.classList.remove('expanded');homeMode(false);refresh()
}
function homeMode(v){
  compressMode=v;
  getAct('organize').classList.toggle('active',!v);getAct('compressMode').classList.toggle('active',v);
  $('headline').textContent=v?'选择需要压缩的 PDF':isMobile()?'添加图片和 PDF':'把图片和 PDF 拖到这里';
  $('intro').textContent=v?'保留文字，按清晰度或目标大小优化文件':'合并文件、调整顺序、裁剪和旋转页面';
  $('formats').innerHTML=v?'仅在本机处理 · 原文件保持不变':'PDF <b>·</b> JPG <b>·</b> PNG <b>·</b> WebP';
  $('homePaste').hidden=$('photo').hidden=v;
}
function choose(index,extend=false,add=false){
  if(!pages.length)return;
  index=clamp(index,0,pages.length-1);
  if(extend)selected=new Set(pages.slice(Math.min(anchor,index),Math.max(anchor,index)+1).map(p=>p.id));
  else if(add){
    const id=pages[index].id;
    if(selected.has(id)&&selected.size>1){selected.delete(id);index=pages.findIndex(p=>selected.has(p.id))}
    else selected.add(id)
  }else selected=new Set([pages[index].id]);
  if(!extend)anchor=index;
  current=index;sync();preview();$('thumbs').children[current]?.scrollIntoView({block:'nearest',inline:'nearest'});
}
function setPages(list,index,sel){
  pages=list;current=anchor=clamp(index,0,Math.max(0,pages.length-1));
  selected=new Set((sel||pages.slice(current,current+1)).map(p=>p.id));refresh()
}
function edit(fn){
  const next=pages.map(p=>selected.has(p.id)?fn(p):p);
  history();setPages(next,current,next.filter(p=>selected.has(p.id)))
}
// Share the immutable source with the original, never its editable page state.
function clonePage(p){return {...p,crop:p.crop?{...p.crop}:null}}
function duplicate(items=selection()){
  if(!items.length)return;
  const copies=items.map(p=>({...clonePage(p),id:++seq}));
  const idx=pages.findLastIndex(p=>selected.has(p.id))+1;
  history();setPages([...pages.slice(0,idx),...copies,...pages.slice(idx)],idx,copies)
}
function remove(){
  const a=pages.findIndex(p=>selected.has(p.id));history();setPages(pages.filter(p=>!selected.has(p.id)),a);
  if(!pages.length)flash('页面已清空，可点击撤销恢复')
}
function reorder(at){
  const moved=selection(),left=pages.slice(0,at).filter(p=>!selected.has(p.id)),right=pages.slice(at).filter(p=>!selected.has(p.id));
  const list=[...left,...moved,...right];if(list.every((p,i)=>p===pages[i]))return;
  history();setPages(list,left.length,moved)
}
function shift(by){
  const list=pages.slice(),matches=selection();
  const order=list.map((_,i)=>i);if(by>0)order.reverse();
  for(const i of order)if(selected.has(list[i].id)&&list[i+by]&&!selected.has(list[i+by].id))[list[i],list[i+by]]=[list[i+by],list[i]];
  if(list.every((p,i)=>p===pages[i]))return;
  history();setPages(list,list.indexOf(pages[current]),matches)
}
// A single entry may exceed the mobile budget at maximum zoom. It is
// drawn once and closed, never retained at the expense of other pages.
const cache=new Map(),pendingImages=new Map();
let cacheBytes=0;
function evict(key){
  const img=cache.get(key);
  cacheBytes-=img.width*img.height*4;
  cache.delete(key);img.close()
}
function paintPage(p,side,paint){
  const key=[p.sourceId,p.index,side].join('|');
  if(cache.has(key)){
    const img=cache.get(key);cache.delete(key);cache.set(key,img);
    paint(img);return
  }
  // Consumers draw synchronously, so there is no bitmap in use during eviction.
  const pending=pendingImages.get(key);
  if(pending){pending.paints.push(paint);return pending.task}
  const work={paints:[paint]};
  pendingImages.set(key,work);
  work.task=renderBitmap(p.sourceId,p.index,side).then(img=>{
    try{
      if(!sourceInfo.has(p.sourceId))return;
      const cost=img.width*img.height*4, budget=(isMobile()?16:36)*1048576;
      if(cost<=budget){
        while(cacheBytes+cost>budget&&cache.size)evict(cache.keys().next().value);
        cache.set(key,img);cacheBytes+=cost
      }
      for(const fn of work.paints)fn(img)
    }finally{if(!cache.has(key))img.close()}
  }).finally(()=>pendingImages.delete(key));
  return work.task
}
let thumbQueue=new Set(),rendering=false;
function clearThumb(node){
  thumbQueue.delete(node);
  if(!node.dataset.ready)return;
  delete node.dataset.ready;
  const c=node.querySelector('canvas');
  c.width=c.height=1
}
const observer=new IntersectionObserver(entries=>{
  for(const {target:node,isIntersecting} of entries){
    if(isIntersecting&&node.isConnected){
      node.dataset.near='1';
      if(!node.dataset.ready)thumbQueue.add(node)
    }else{
      delete node.dataset.near;
      clearThumb(node)
    }
  }
  void drain()
},{root:$('thumbs'),rootMargin:'180px'});
async function drain(){
  if(rendering)return;rendering=true;
  try{
    while(thumbQueue.size){
      const node=thumbQueue.values().next().value;thumbQueue.delete(node);
      if(!node.isConnected||!node.dataset.near||node.dataset.ready)continue;
      const p=pages[Number(node.dataset.idx)];
      try{
        await paintPage(p,220,bitmap=>{
          if(!node.isConnected||!node.dataset.near)return;
          draw(node.querySelector('canvas'),bitmap,p,preserve,180);node.dataset.ready='1'
        })
      }catch{node.title='无法生成缩略图，可选择此页重试'}
    }
  }finally{rendering=false}
}
function refresh(){
  releaseUnused();const visible=pages.length>0||undo.length>0;
  if(!pages.length)document.body.classList.remove('expanded');
  $('home').hidden=visible;$('desk').hidden=!visible;document.body.classList.toggle('editing',visible);
  document.title=visible&&pages.length?pages[0].name+' · 轻页':'轻页 PaperDesk · PDF 整理与压缩';
  const t=$('thumbs');const top=t.scrollTop,left=t.scrollLeft;
  // Keep nodes at unchanged positions. A single page edit should not recreate
  // an entire long document or repaint all visible thumbnails.
  function retire(n){observer.unobserve(n);clearThumb(n);n.remove()}
  while(t.children.length>pages.length)retire(t.lastElementChild);
  const frag=document.createDocumentFragment();
  pages.forEach((p,i)=>{
    const old=t.children[i];
    if(old&&old.page===p&&old.preserve===preserve)return;
    const n=document.createElement('div');n.page=p;n.preserve=preserve;n.className='thumb';n.dataset.idx=i;n.draggable=true;n.tabIndex=0;n.setAttribute('role','option');
    n.title=p.name+' · 原第 '+(p.index+1)+' 页';
    n.innerHTML=`<canvas width="1" height="1"></canvas><div><b>第 ${i+1} 页</b><small>${esc(p.name)}</small><small>${paper(p,preserve).label}</small></div><input type="checkbox" aria-label="选择第 ${i+1} 页">`;
    n.onclick=e=>choose(i,e.shiftKey,e.ctrlKey||e.metaKey||e.target.tagName==='INPUT');
    n.onkeydown=e=>{if(e.key==='Enter'){e.preventDefault();choose(i,e.shiftKey,e.ctrlKey||e.metaKey)}};
    n.oncontextmenu=e=>{e.preventDefault();if(!selected.has(p.id))choose(i);more()};
    n.ondragstart=e=>{if(!selected.has(p.id))choose(i);e.dataTransfer.setData('text/x-paperdesk','move');e.dataTransfer.effectAllowed='move'};
    n.ondragover=e=>{
      if(!e.dataTransfer.types.includes('text/x-paperdesk'))return;
      e.preventDefault();let b=n.getBoundingClientRect();dropAt=i+Number(isMobile()?e.clientX>b.left+b.width/2:e.clientY>b.top+b.height/2);
      n.classList.add('target')
    };
    n.ondragleave=()=>n.classList.remove('target');
    n.ondrop=e=>{if(e.dataTransfer.types.includes('text/x-paperdesk')){e.preventDefault();n.classList.remove('target');reorder(dropAt)}};
    n.ondragend=()=>document.querySelectorAll('.target').forEach(x=>x.classList.remove('target'));
    if(old){old.before(n);retire(old)}else frag.append(n);
    observer.observe(n)
  });
  t.append(frag);t.scrollTop=top;t.scrollLeft=left;
  sync();preview();t.children[current]?.scrollIntoView({block:'nearest',inline:'nearest'});
}
function sync(){
  const n=pages.length;
  $('docTitle').textContent=n?pages[0].name+(new Set(pages.map(p=>p.sourceId)).size>1?' 等文件':''):'请添加文件或撤销';
  $('pageCount').textContent=n+' 页';$('count').textContent='已选 '+selected.size+' 页';
  $('pageNo').value=n?current+1:0;$('total').textContent=' / '+n;
  for(const [i,x] of [...$('thumbs').children].entries()){
    const sel=selected.has(pages[i].id);x.classList.toggle('selected',sel);x.classList.toggle('current',i===current);
    if(x.getAttribute('aria-selected')!==String(sel))x.setAttribute('aria-selected',sel);
    if(x.lastElementChild.checked!==sel)x.lastElementChild.checked=sel
  }
  for(const a of ['export','compress','left','right','crop','copy','delete','paper','full','zoomOut','zoomIn','zoom','all'])getAct(a).disabled=!n;
  for(const a of ['first','prev'])getAct(a).disabled=!current;
  for(const a of ['last','next'])getAct(a).disabled=!n||current===n-1;
  getAct('undo').disabled=!undo.length;getAct('redo').disabled=!redo.length;
  getAct('all').textContent=selected.size===n&&n>1?'单选':'全选'
}
let viewScale=1,nextPreview,previewing=false;
async function flushPreview(){
  if(previewing)return;
  previewing=true;
  try{
    while(nextPreview){
      const {p,token,side}=nextPreview;nextPreview=null;
      const sourceSide=side>1600?Math.min(3200,Math.max(2000,side)):1450;
      try{
        await paintPage(p,sourceSide,bitmap=>{
          if(token===previewSeq)draw(sheet,bitmap,p,preserve,side)
        })
      }catch(e){
        if(token===previewSeq){sheet.hidden=true;$('sheetCaption').textContent='预览失败 · '+e.message}
      }
    }
  }finally{previewing=false}
}
function preview(){
  const p=pages[current],token=++previewSeq;
  if(!p){nextPreview=null;sheet.width=sheet.height=1;delete sheet.dataset.page;sheet.hidden=true;$('sheetCaption').textContent='暂无页面';return}
  sheet.hidden=false;
  const {pw,ph,label,orig}=paper(p,preserve),pad=isMobile()?24:40;
  const fw=(surface.clientWidth-pad)/pw,fh=(surface.clientHeight-pad)/ph;
  const scale=Math.max(.01,zoom==='fit'?Math.min(fw,fh):zoom==='width'?fw:zoom);
  viewScale=scale;
  const width=Math.max(1,Math.round(pw*scale)),height=Math.max(1,Math.round(ph*scale));
  sheet.style.width=width+'px';sheet.style.height=height+'px';
  $('zoom').textContent=zoom==='fit'?'适合窗口':zoom==='width'?'适合宽度':Math.round(scale*100)+'%';
  $('sheetCaption').textContent=label+(orig?'':p.orientation==='auto'?' · 自动':' · 固定')+(p.margin?' · 边距 '+p.margin+' mm':'')+(p.crop?' · 已裁剪':'');
  const side=Math.min(3200,Math.ceil(Math.max(width,height)*Math.min(devicePixelRatio,2)));
  if(sheet.dataset.page!==String(p.id)){sheet.width=1;sheet.dataset.page=p.id;surface.scrollTo(0,0)}
  // While the worker is busy, replace superseded page/zoom requests.
  nextPreview={p,token,side};void flushPreview()
}
let resizing;new ResizeObserver(()=>{clearTimeout(resizing);resizing=setTimeout(()=>preview(),80)}).observe(surface);
function magnify(d){zoom=clamp(viewScale*d,.15,4);preview()}
surface.onwheel=e=>{if(e.ctrlKey||e.metaKey){e.preventDefault();magnify(e.deltaY<0?1.16:1/1.16)}};
let pan;surface.onpointerdown=e=>{
  if(e.pointerType!=='mouse'||e.button!==0||zoom==='fit')return;
  pan=[e.clientX+surface.scrollLeft,e.clientY+surface.scrollTop];surface.setPointerCapture(e.pointerId);surface.style.cursor='grabbing'
};
surface.onpointermove=e=>{if(pan)surface.scrollTo(pan[0]-e.clientX,pan[1]-e.clientY)};
surface.onlostpointercapture=()=>{pan=null;surface.style.cursor=''};
surface.ondblclick=()=>expand();
let gesture=null;
surface.addEventListener('touchstart',e=>{
  if(e.touches.length===2&&pages.length){
    const [a,b]=e.touches;
    gesture={distance:Math.max(10,Math.hypot(b.clientX-a.clientX,b.clientY-a.clientY)),scale:viewScale};
    e.preventDefault()
  }
},{passive:false});
surface.addEventListener('touchmove',e=>{
  if(!gesture||e.touches.length!==2||!pages.length)return;
  e.preventDefault();
  const [a,b]=e.touches;
  const scale=clamp(gesture.scale*Math.hypot(b.clientX-a.clientX,b.clientY-a.clientY)/gesture.distance,.15,4);
  const ratio=scale/viewScale,r=surface.getBoundingClientRect();
  const x=(a.clientX+b.clientX)/2-r.left,y=(a.clientY+b.clientY)/2-r.top;
  const u=(surface.scrollLeft+x)*ratio-x,v=(surface.scrollTop+y)*ratio-y;
  zoom=viewScale=scale;
  const {pw,ph}=paper(pages[current],preserve);
  sheet.style.width=Math.round(pw*scale)+'px';sheet.style.height=Math.round(ph*scale)+'px';
  $('zoom').textContent=Math.round(scale*100)+'%';surface.scrollTo(u,v)
},{passive:false});
function endPinch(){if(gesture){gesture=null;preview()}}
surface.addEventListener('touchend',endPinch);surface.addEventListener('touchcancel',endPinch);
function expand(){document.body.classList.toggle('expanded');getAct('full').innerHTML=icons[document.body.classList.contains('expanded')?'Minimize2':'Maximize'];requestAnimationFrame(preview)}
