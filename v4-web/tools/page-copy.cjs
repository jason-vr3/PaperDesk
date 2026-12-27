// Use synthetic clipboard events and an isolated fake async API only.
// Run after tools/fixtures.py and tools/build.cjs, with tools/serve.cjs running.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),fs=require('node:fs');
const base=new URL(process.argv[2]||'http://127.0.0.1:48632/');
assert(['localhost','127.0.0.1'].includes(base.hostname));

async function verify(file){
  const mu=await import('../engine/vendor/mupdf.js');
  const doc=new mu.PDFDocument(fs.readFileSync(file));
  try{
    assert.equal(doc.countPages(),6);
    for(const i of [2,4,5]){
      const p=doc.loadPage(i),text=p.toStructuredText();
      assert.match(text.asText(),/Searchable grayscale/);
      text.destroy();p.destroy();
    }
    // Square crop on landscape A4. Original was turned back after copy.
    for(const i of [0,1,3]){
      const p=doc.loadPage(i),pix=p.toPixmap(mu.Matrix.identity,mu.ColorSpace.DeviceRGB,false);
      const w=pix.getWidth(),h=pix.getHeight(),pixels=pix.getPixels();
      assert.equal(w,842);assert.equal(h,596);
      const sample=(x,y)=>{
        const k=(Math.floor(y*h)*w+Math.floor(x*w))*3;
        return [...pixels.slice(k,k+3)];
      };
      const white=[255,255,255],red=[240,15,15],blue=[15,15,235];
      assert.deepEqual(sample(.4,.03),white); // 10 mm margin
      assert.deepEqual(sample(.4,.06),i?blue:red);
      assert.deepEqual(sample(.15,.25),white); // centered square
      assert.deepEqual(sample(.20,.25),i?blue:red);
      assert.deepEqual(sample(.6,.25),i?red:[15,220,15]);
      pix.destroy();p.destroy();
    }
  }finally{doc.destroy()}
}

(async()=>{
  const browser=await chromium.launch({channel:'chrome',headless:true});
  try{
    const ctx=await browser.newContext({serviceWorkers:'block',viewport:{width:1366,height:840}});
    const page=await ctx.newPage(),errors=[];
    page.on('pageerror',e=>errors.push(e.message));
    await ctx.route('**/*',route=>new URL(route.request().url()).origin===base.origin?route.continue():route.abort());
    await page.addInitScript(()=>{
      Object.defineProperty(navigator,'clipboard',{value:{
        read:async()=>[{types:['text/plain'],getType:async()=>new Blob([window.testMarker])}]
      }});
    });
    const event=(type,text='',selector='#desk',image=false)=>page.evaluate(async args=>{
      const [type,text,selector,image]=args,data=new DataTransfer();
      if(text)data.setData('text/plain',text);
      if(image){
        const png=await new Promise(resolve=>document.createElement('canvas').toBlob(resolve));
        data.items.add(new File([png],'external.png',{type:'image/png'}));
      }
      const e=new ClipboardEvent(type,{clipboardData:data,bubbles:true,cancelable:true});
      document.querySelector(selector).dispatchEvent(e);
      return {handled:e.defaultPrevented,text:data.getData('text/plain'),types:data.types};
    },[type,text,selector,image]);
    const copy=async()=>{
      const r=await event('copy');
      assert(r.handled);assert.deepEqual(r.types,['text/plain']);
      assert(r.text && !/corners|gray|\.pdf|\.png/i.test(r.text));
      return r.text;
    };
    const click=act=>page.locator('[data-act="'+act+'"]:visible').last().click();
    const thumb=i=>page.locator('.thumb').nth(i-1);
    const count=n=>page.waitForFunction(n=>document.querySelectorAll('.thumb').length===n,n);
    const selected=()=>page.locator('.thumb.selected').evaluateAll(nodes=>nodes.map(n=>Number(n.dataset.idx)+1));
    await page.goto(base.href);
    await page.setInputFiles('#picker',['qa/corners.png','qa/corners.pdf','qa/gray.pdf']);
    await count(4);
    await click('right');await click('crop');await page.selectOption('#ratio','1');await page.click('#cropOK');
    await click('paper');await page.click('[data-value=landscape]');await page.selectOption('#margin','10');await page.click('#apply');
    await thumb(4).click({modifiers:['Control']});assert.deepEqual(await selected(),[1,4]);
    const marker=await copy();
    assert.equal((await event('copy','','#pageNo')).handled,false);
    assert.equal((await event('paste',marker,'#pageNo')).handled,false);
    await thumb(1).click();await click('left');await thumb(2).click();
    assert((await event('paste',marker)).handled);
    await count(6);assert.deepEqual(await selected(),[3,4]);
    assert.match(await page.textContent('#sheetCaption'),/横向.*10 mm.*已裁剪/);
    await page.evaluate(m=>window.testMarker=m,marker);await click('paste');
    await count(8);assert.deepEqual(await selected(),[5,6]);
    await click('undo');await count(6);assert.deepEqual(await selected(),[3,4]);
    await click('redo');await count(8);assert.deepEqual(await selected(),[5,6]);
    await click('export');
    assert.equal((await event('paste',marker,'#outName')).handled,false);
    await page.selectOption('#scope','range');await page.fill('#outRange','1,3-6,8');await page.click('#go');
    const download=page.waitForEvent('download');await page.click('#download');
    const file='qa/page-copy.pdf';await (await download).saveAs(file);await click('close');
    await verify(file);
    await thumb(3).click();await click('crop');await page.click('#resetCrop');await page.click('#cropOK');
    assert.doesNotMatch(await page.textContent('#sheetCaption'),/已裁剪/);
    await thumb(5).click();assert.match(await page.textContent('#sheetCaption'),/已裁剪/);
    assert.equal((await event('paste','external text')).handled,false);
    assert.equal((await event('paste',marker)).handled,false);
    const imageMarker=await copy();
    assert((await event('paste',imageMarker,'#desk',true)).handled);
    await count(9);assert.match(await thumb(9).getAttribute('title'),/external.png/);
    assert.equal((await event('paste',imageMarker)).handled,false);
    const last=await copy();await click('all');await click('delete');await count(0);
    // Evict the deletion from the 50-step undo list. Only the page clipboard
    // keeps the source alive while a different document page is being edited.
    await page.setInputFiles('#picker','qa/gray.pdf');await count(1);
    await page.evaluate(()=>{
      for(let i=0;i<51;i++)document.querySelector('[data-act="right"]').click();
    });
    await click('delete');await count(0);
    assert((await event('paste',last)).handled);await count(1);
    assert.match(await thumb(1).getAttribute('title'),/external.png/);
    await page.waitForFunction(()=>document.querySelector('#sheet').width>1&&!document.querySelector('#sheet').hidden);
    await click('new');await page.click('#submit');await page.waitForSelector('#home');
    assert.equal((await event('paste',last,'#home')).handled,false);
    assert.equal(await page.locator('.thumb').count(),0);
    assert.deepEqual(errors,[]);
    console.log('Page copy passed: selection, snapshots, rotated crop, margins, searchable PDF, undo/redo, external data, clipboard lifetime, reset');
  }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
