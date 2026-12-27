// Compare identical input on two independent local servers. The counters
// measure actual rendering jobs and canvas pixels, not browser process RSS.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const crypto=require('node:crypto');
async function measure(browser,base,mobile){
  const page=await browser.newPage({viewport:mobile?{width:390,height:844}:{width:1366,height:820},isMobile:mobile,hasTouch:mobile});
  try{
    await page.addInitScript(()=>{
      const send=Worker.prototype.postMessage;
      window.stats={previews:0,received:0,thumbs:0,created:0};
      const seen=new WeakSet();
      Worker.prototype.postMessage=function(data,...rest){
        if(!seen.has(this)){
          seen.add(this);
          this.addEventListener('message',({data})=>{
            if(data.result instanceof Blob||data.result instanceof ImageBitmap)stats.received++
          })
        }
        if(data?.action==='preview'){
          if(data.args.maxSide===220)stats.thumbs++;
          else stats.previews++;
        }
        return send.call(this,data,...rest)
      };
      const create=Document.prototype.createElement;
      Document.prototype.createElement=function(tag,...rest){
        if(tag==='div')stats.created++;
        return create.call(this,tag,...rest)
      }
    });
    await page.goto(base);
    await page.setInputFiles('#picker','qa/36.pdf');
    const wait=async()=>{
      await page.waitForFunction(()=>stats.received===stats.thumbs+stats.previews&&document.querySelector('#sheet').width>1);
      await page.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r))));
    };
    await page.waitForFunction(()=>document.querySelectorAll('.thumb').length===36&&document.querySelectorAll('.thumb[data-ready]').length>=3);
    await wait();
    const first=await page.locator('#sheet').evaluate(c=>c.toDataURL());
    const photoHash=crypto.createHash('sha256').update(first).digest('hex');
    const start=await page.evaluate(()=>({...stats}));
    await page.evaluate(()=>{
      for(let i=0;i<22;i++)document.body.dispatchEvent(new KeyboardEvent('keydown',{key:'PageDown',bubbles:true}));
    });
    await wait();
    assert.equal(await page.inputValue('#pageNo'),'23','Navigation did not run');
    const count=await page.evaluate(()=>stats.previews);
    assert.ok(count>start.previews,'No preview requests observed');
    for(const i of [0,4,8,12,16,20,24,28,32,35]){
      await page.locator('.thumb').nth(i).evaluate(n=>n.scrollIntoView({block:'nearest',inline:'nearest'}));
      await page.waitForFunction(i=>document.querySelectorAll('.thumb')[i].dataset.ready==='1',i);
      await wait()
    }
    await page.waitForTimeout(240);
    const info=await page.evaluate(()=>{
      const thumbs=[...document.querySelectorAll('.thumb[data-ready] canvas')];
      const divs=stats.created;
      document.querySelector('[data-act=right]').click();
      return {retainedCanvases:thumbs.length,canvasPixels:thumbs.reduce((a,c)=>a+c.width*c.height,0),divsForOneEdit:stats.created-divs}
    });
    await wait();
    return {...info,rapidFlipRenders:count-start.previews,photoHash}
  }finally{await page.close()}
}
(async()=>{
  const br=await chromium.launch({channel:'chrome',headless:true});
  try{
    const urls=process.argv.slice(2);
    if(!urls.length)urls.push('http://127.0.0.1:48632/');
    for(const mobile of [false,true]){
      const results=[];
      for(const url of urls){
        const data=await measure(br,url,mobile);
        results.push(data);
        console.log(mobile?'mobile':'desktop',url,data)
      }
      const last=results.at(-1);
      assert.ok(last.rapidFlipRenders<=2&&last.retainedCanvases<16&&last.divsForOneEdit===1);
      if(results.length>1)assert.equal(last.photoHash,results[0].photoHash,'Initial preview pixels changed')
    }
  }finally{await br.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
