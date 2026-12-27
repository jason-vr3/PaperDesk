async function add(files,custom=false){
  files=Array.from(files);if(!files.length||controller)return;
  const wasEmpty=!pages.length,quick=wasEmpty&&compressMode;
  let pos=custom?current+1:pages.length;
  const added=[],failed=[],newIds=[];
  const task=waitStart('正在添加文件');
  try{
    for(const [i,file] of files.entries()){
      if(task.signal.aborted)break;
      progress(i/files.length,`${i+1} / ${files.length} · ${file.name}`);
      try{
        let data,password='';
        while(!data){
          try{data=await addSource(file,password,task.signal)}
          catch(e){
            if(task.signal.aborted)break;
            if(e.code!=='PASSWORD')throw e;
            const pwd=await promptBox('打开加密 PDF',`<p>${esc(file.name)}</p><p>${esc(e.message)}</p><label class="block">文档密码<input type="password" id="pwd" autocomplete="off"></label>`,'打开',()=>$('pwd').value);
            if(pwd===null)break;password=pwd
          }
        }
        if(!data)continue;
        newIds.push(data.id);sourceInfo.set(data.id,{file,count:data.pages.length,locked:!!password});
        const items=data.pages.map((p,index)=>({id:++seq,index,sourceId:data.id,name:file.name,isImage:data.isImage,
          width:p.width,height:p.height,orientation:'auto',crop:null,margin:0,rotation:0}));
        if(custom&&files.length===1){
          const config=await promptBox('插入页面',`<p>${esc(file.name)} · 共 ${items.length} 页</p>
            <label class="block">来源页码<input id="rng" placeholder="留空添加全部，如 1,3-5"></label>
            <label class="block">插入位置<select id="where"><option value="${Math.min(pages.length,current+1)}">当前页之后</option><option value="${current}">当前页之前</option><option value="${pages.length}">文档末尾</option></select></label>`,
            '插入',()=>({indices:parseRange($('rng').value,items.length),at:Number($('where').value)}));
          if(!config)continue;pos=config.at;added.push(...config.indices.map(k=>items[k]))
        }else added.push(...items)
      }catch(e){if(task.signal.aborted)break;failed.push(file.name+' · '+e.message)}
    }
  }finally{waitEnd(task.id)}
  if(task.signal.aborted||!added.length){
    for(const id of newIds){removeSource(id);sourceInfo.delete(id)}
    if(task.signal.aborted)return flash('已取消添加')
  }else{
    history();zoom='fit';if(quick)preserve=true;setPages([...pages.slice(0,pos),...added,...pages.slice(pos)],pos);
    if(quick)output(true)
    else if(!wasEmpty)flash('已添加 '+added.length+' 页')
  }
  if(failed.length)dialog('有文件未能添加',failed.map(m=>`<p>${esc(m)}</p>`).join('')+`<div class="dfoot">${button('close','知道了','','primary')}</div>`)
}
function pick(custom=false){
  close();askInsert=custom;
  const input=$('picker');input.multiple=!custom;input.value='';
  input.accept=compressMode&&!pages.length?'.pdf,application/pdf':'.pdf,.png,.jpg,.jpeg,.webp,.bmp,.tif,.tiff,application/pdf,image/*';
  input.click()
}
$('picker').onchange=safe(e=>{
  const insert=askInsert;askInsert=false;
  const files=Array.from(e.target.files);e.target.value='';
  return add(files,insert)
});
$('picker').oncancel=()=>{askInsert=false};
$('camera').onchange=safe(e=>add(e.target.files));
function clipboardBlocked(e){
  return e.defaultPrevented||controller||pop.open||
    e.target.closest?.('input:not([type=checkbox]),select,textarea,[contenteditable]')
}
// Native copy/paste events work without async clipboard permission. Only an opaque
// text marker leaves this tab. Never put source bytes, names or hidden PDF areas
// on the system clipboard. A new external copy must win over a previous page copy.
window.addEventListener('copy',safe(e=>{
  if(clipboardBlocked(e)||!pages.length||!e.clipboardData||window.getSelection()?.isCollapsed===false)return;
  const items=selection().map(clonePage);
  if(!items.length)return;
  const marker='PaperDesk · 仅可在原标签页粘贴 · '+Array.from(crypto.getRandomValues(new Uint32Array(4)),v=>v.toString(16).padStart(8,'0')).join('');
  e.clipboardData.setData('text/plain',marker);
  e.preventDefault();
  pageClip={marker,pages:items};releaseUnused();
  flash('已复制 '+items.length+' 页，按 Ctrl+V 粘贴')
}));
function pastePages(text){
  if(!pageClip)return false;
  if(text===pageClip.marker){
    duplicate(pageClip.pages);
    flash('已粘贴 '+pageClip.pages.length+' 页');
    return true
  }
  pageClip=null;releaseUnused();
  return false
}
async function paste(){
  let files=[],marker='';
  try{
    for(const item of await navigator.clipboard.read()){
      const type=item.types.find(t=>t.startsWith('image/')||t==='application/pdf');
      if(type){
        const name=type==='application/pdf'?'粘贴文档.pdf':'粘贴图片.'+type.split('/')[1];
        files.push(new File([await item.getType(type)],name,{type}))
      }else if(pageClip&&item.types.includes('text/plain')){
        const text=await item.getType('text/plain');
        if(text.size<256)marker=await text.text()
      }
    }
  }catch{return flash('浏览器无法直接读取剪贴板，请按 Ctrl+V 粘贴。')}
  if(controller||pop.open)return;
  if(pastePages(files.length?'':marker))return;
  if(files.length)return add(files);
  flash('请先复制图片或在当前标签页复制页面，再按 Ctrl+V 粘贴。')
}
window.addEventListener('paste',safe(async e=>{
  if(clipboardBlocked(e)||!e.clipboardData)return;
  const data=e.clipboardData;
  const files=[...data.files].filter(f=>/^(image\/|application\/pdf)/.test(f.type));
  if(pastePages(!files.length&&pageClip?data.getData('text/plain'):'')){e.preventDefault();return}
  if(files.length){e.preventDefault();await add(files)}
}));
let depth=0;
window.addEventListener('dragenter',e=>{if(e.dataTransfer.types.includes('Files')){depth++;if(!pop.open&&!controller)$('overlay').hidden=false}});
window.addEventListener('dragleave',e=>{if(--depth<=0){depth=0;$('overlay').hidden=true}});
window.addEventListener('dragover',e=>{if(e.dataTransfer.types.includes('Files'))e.preventDefault()});
window.addEventListener('drop',safe(async e=>{
  depth=0;$('overlay').hidden=true;
  if(!e.dataTransfer.files.length)return;e.preventDefault();
  if(!pop.open&&!controller)await add(e.dataTransfer.files)
}));
function more(){
  dialog('页面操作',`<p>共 ${pages.length} 页，已选 ${selected.size} 页</p>
    <div class="menu">${button('insert','插入指定页','FilePlus2')}${button('photo','拍照添加','Camera')}
    ${pages.length?button('up','前移','ArrowUp')+button('down','后移','ArrowDown')+button('extract','提取所选页','FileOutput')+button('sort','移动到…','ListOrdered')+button('all','切换全选','ListChecks')+button('copy','复制页面','Copy')+button('crop','裁剪当前页','Crop')+button('delete','删除所选页','Trash2','danger'):''}
    ${button('new','新建文档','FilePlus2')}${button('help','使用帮助','CircleHelp')}</div>`)
}
function paperDialog(){
  const sel=selection(),mode=new Set(sel.map(p=>p.orientation)),margins=new Set(sel.map(p=>p.margin));
  const same=mode.size===1?sel[0].orientation:'keep';
  dialog('纸张与排版',`<p>方向和边距应用于所选的 ${sel.length} 页</p>
   <h3>A4 纸张方向</h3>
   <div id="directions" class="segments">${[['auto','自动'],['portrait','纵向'],['landscape','横向']].map(([key,v])=>`<button data-value="${key}">${v}</button>`).join('')}</div>
   <p id="paperNote"></p>
   <div class="row"><label for="margin">四周边距</label><select id="margin"><option value="keep">保持各页设置</option><option value="0">无边距</option><option value="5">窄 · 5 mm</option><option value="10">标准 · 10 mm</option><option value="other">自定义</option></select></div>
   <div class="row" id="mmrow" hidden><label for="mm">边距（mm）</label><input id="mm" min="0" max="60" step="0.5" type="number" value="${sel[0].margin}"></div>
   <label class="check"><input type="checkbox" id="pres" ${preserve?'checked':''}>保留整份文档中所有 PDF 的原页面尺寸</label>
   <div class="dfoot">${button('close','取消')}<button id="apply" class="primary">应用设置</button></div>`);
  let orient=same;
  const repaint=()=>{
    const eligible=sel.filter(p=>!$('pres').checked||p.isImage);
    for(const b of $('directions').children){
      b.disabled=!eligible.length;b.classList.toggle('active',!b.disabled&&b.dataset.value===orient);
      b.onclick=()=>{orient=b.dataset.value;repaint()}
    }
    $('paperNote').textContent=!eligible.length?'已保留 PDF 原尺寸。取消下方勾选即可更改方向。':eligible.length<sel.length?'保留原尺寸的 PDF 会跳过方向设置，仅调整图片方向。':orient==='keep'?'所选页设置不同，未选择时保持各页方向。':'自动模式跟随内容旋转。指定方向只改变纸张。'
  };
  $('pres').onchange=repaint;repaint();
  const m=sel[0].margin;
  $('margin').value=margins.size!==1?'keep':[0,5,10].includes(m)?String(m):'other';
  $('margin').onchange=()=>$('mmrow').hidden=$('margin').value!=='other';$('margin').onchange();
  $('apply').onclick=safe(()=>{
    const margin=$('margin').value==='other'?$('mm').value:$('margin').value;
    if(margin!=='keep'&&(!margin||!Number.isFinite(+margin)||+margin<0||+margin>60))throw Error('边距范围为 0 到 60 mm。');
    const orig=$('pres').checked;close();history();preserve=orig;
    const list=pages.map(p=>!selected.has(p.id)?p:{...p,margin:margin==='keep'?p.margin:+margin,orientation:orient==='keep'||(preserve&&!p.isImage)?p.orientation:orient});
    setPages(list,current,list.filter(p=>selected.has(p.id)))
  })
}
async function crop(){
  const p=pages[current];if(!p)return;
  const task=waitStart('正在打开裁剪视图',false);let img;
  try{img=await renderBitmap(p.sourceId,p.index,1750)}finally{waitEnd(task.id)}
  dialog('裁剪第 '+(current+1)+' 页',`<canvas id="cropCanvas" aria-label="拖动四角或移动裁剪区域"></canvas>
  <div class="row"><select id="ratio" aria-label="裁剪比例"><option value="0">自由比例</option><option value="${210/297}">A4 纵向</option><option value="${297/210}">A4 横向</option><option value="1">1 : 1</option><option value="${4/3}">4 : 3</option><option value="${16/9}">16 : 9</option></select><button id="resetCrop">恢复原图</button></div>
  <p>拖动四角或移动选框。${p.rotation?'按当前旋转方向裁剪。':''}${!p.isImage?'PDF 裁剪仅改变显示区域，不能用来永久删除敏感内容。':''}</p>
  <div class="dfoot">${button('close','取消')}<button id="cropOK" class="primary">应用裁剪</button></div>`,'cropping');
  let editor;
  try{editor=cropEditor($('cropCanvas'),img,p,$('ratio'))}
  catch(e){img.close();throw e}
  disposeCrop=editor.dispose;
  $('resetCrop').onclick=editor.reset;
  $('cropOK').onclick=()=>{
    let c=editor.value();close();history();
    const next=pages.slice();next[current]={...p,crop:c.w===1&&c.h===1?null:c};
    setPages(next,current)
  }
}
function output(compression=false,only=false){
  const allSources=[...new Set(pages.map(p=>p.sourceId))];
  const bytes=allSources.reduce((n,k)=>n+sourceInfo.get(k).file.size,0);
  const stem=allSources.length===1?pages[0].name.replace(/\.[^.]+$/,''):'合并文档';
  dialog(compression?'压缩 PDF':'导出 PDF',`<p>${pages.length} 页 · 源文件共 ${size(bytes)}</p>
   <label class="block">保存名称<input id="outName" value="${esc(stem)}${only?'_提取':compression?'_压缩':'_整理'}.pdf" maxlength="150"></label>
   <label class="row">导出范围<select id="scope"><option value="all">全部页面</option><option value="sel" ${only?'selected':''}>已选择的 ${selected.size} 页</option><option value="range">指定页码</option></select></label>
   <label class="block" id="rangeRow" hidden>页码范围<input id="outRange" placeholder="例如 1,3-5"></label>
   <label class="row">压缩方式<select id="quality"><option value="lossless">无损优化</option><option value="office" ${compression?'selected':''}>办公质量</option><option value="small">小文件</option><option value="target">目标大小</option><option value="custom">自定义</option></select></label>
   <div id="targetRow" hidden><div class="segments">${[1,2,5,10].map(n=>`<button data-mb="${n}">${n} MB</button>`).join('')}</div>
    <label class="row">目标大小（MB）<input type="number" id="mb" min=".1" step=".1" value="5"></label></div>
   <div id="customRow" hidden><label class="row">分辨率（DPI）<input type="number" id="dpi" value="150" min="72" max="300"></label>
    <label class="row">图片质量 <output id="qnum">85%</output><input type="range" id="jq" value="85" min="30" max="95"></label></div>
   <label class="check"><input type="checkbox" id="outPres" ${preserve?'checked':''}>保留原 PDF 页面尺寸</label>
   <p id="hint"></p>
   <details><summary>导出说明</summary><p>导出为新文件。批注、表单转为可见外观，不保留密码、数字签名、附件与交互功能。PDF 裁剪仅改变可见范围。</p></details>
   ${allSources.some(id=>sourceInfo.get(id).locked)?'<p class="danger">包含加密源文件，导出结果不带密码。</p>':''}
   <div class="dfoot">${button('close','取消')}<button id="go" class="primary">${compression?'开始压缩':'生成 PDF'}</button></div>`);
  $('scope').onchange=()=>$('rangeRow').hidden=$('scope').value!=='range';
  $('quality').onchange=()=>{
    const q=$('quality').value;
    $('targetRow').hidden=q!=='target';$('customRow').hidden=q!=='custom';
    $('hint').textContent=({lossless:'尽量保持原有清晰度，不保证文件变小。',office:'日常阅读和打印，图片约 150 DPI、质量 80。纯文字或已压缩文件变化可能很小。',small:'适合发送扫描件，图片约 80 DPI、质量 50。请检查小字和印章。',target:'尝试多档压缩，优先保留文字。达不到目标时会提示实际结果。',custom:'降低分辨率或质量可减小图片体积。'})[q]
  };$('quality').onchange();
  $('jq').oninput=()=>$('qnum').value=$('jq').value+'%';
  for(const b of pop.querySelectorAll('[data-mb]'))b.onclick=()=>{$('mb').value=b.dataset.mb};
  $('go').onclick=safe(async()=>{
    const scope=$('scope').value,q=$('quality').value;
    if(scope==='range'&&!$('outRange').value.trim())throw Error('请填写导出页码。');
    const chosen=scope==='all'?pages:scope==='sel'?selection():parseRange($('outRange').value,pages.length).map(i=>pages[i]);
    const dpi=+$('dpi').value,jpeg=+$('jq').value,targetBytes=Math.round(+$('mb').value*1048576);
    if(q==='target'&&(!Number.isSafeInteger(targetBytes)||targetBytes<104857))throw Error('目标大小至少为 0.1 MB。');
    if(q==='custom'&&(!Number.isInteger(dpi)||dpi<72||dpi>300))throw Error('分辨率应为 72 至 300 的整数。');
    const name=($('outName').value.trim().replace(/[\\/:*?"<>|]/g,'_').replace(/\.pdf$/i,'')||'轻页文档')+'.pdf';
    const opts={preserve:$('outPres').checked,quality:q,dpi,jpeg,targetBytes};
    close();discardOutput();const task=waitStart(q==='lossless'?'正在生成 PDF':'正在压缩 PDF');
    let blob;try{blob=await exportPDF(chosen,opts,progress,task.signal)}finally{waitEnd(task.id)}
    if(!blob?.size)throw Error('没有生成有效的文档。');
    lastResult=URL.createObjectURL(blob);
    const full=scope==='all'&&opts.preserve===preserve;
    const complete=chosen.length===pages.length&&allSources.every(id=>sourceInfo.get(id).count===new Set(chosen.filter(p=>p.sourceId===id).map(p=>p.index)).size&&sourceInfo.get(id).count===chosen.filter(p=>p.sourceId===id).length);
    const smaller=blob.size<bytes;
    const diff=complete?(smaller?'比源文件减少 '+((1-blob.size/bytes)*100).toFixed(1)+'%':'本次结果没有比源文件更小，原文件仍保留。'):'仅比较此次实际输出大小。';
    dialog('文件已生成',`<p>${esc(name)}</p><h2>${size(blob.size)} · ${chosen.length} 页</h2>
     <p>${diff}</p>${q==='target'&&blob.size>targetBytes?'<div class="tip">未达到 '+size(targetBytes)+' 的目标。已保留本次尝试中最小的结果。</div>':''}
     <p>点击下载保存到设备。手机上也可以打开预览后，选择分享或存储到文件。</p>
     <div class="dfoot"><a class="btn" target="_blank" rel="noopener" href="${lastResult}">预览 PDF</a><a class="btn primary" id="download" href="${lastResult}" download="${esc(name)}">${icons.Download}下载 PDF</a></div>`);
    $('download').onclick=()=>{if(full)dirty=false}
  })
}
function discardOutput(){if(lastResult)URL.revokeObjectURL(lastResult);lastResult=null}
