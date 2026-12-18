const {chromium}=require('playwright'),assert=require('node:assert/strict');
const base=process.argv[2]||'http://127.0.0.1:48632/';
(async()=>{
  const browser=await chromium.launch({channel:'chrome',headless:true});
  try{
    const ctx=await browser.newContext({hasTouch:true,isMobile:true,deviceScaleFactor:1});
    const page=await ctx.newPage();page.setDefaultTimeout(30000);
    const sets=[[320,568],[360,640],[375,667],[390,844],[430,932],[768,1024],[844,390],[1024,768],[1366,768]];
    await page.goto(base);await page.getByText('已可离线使用').waitFor();
    for(const phase of ['home','edit','export']){
      if(phase==='edit'){
        await page.getByText('用示例体验').tap();await page.waitForFunction(()=>document.querySelector('#sheet').width>100);
        await page.locator('.thumb').nth(1).tap();await page.locator('.thumb input').nth(2).tap();
        await page.locator('[data-act="right"]').tap();await page.locator('[data-act="undo"]').tap();
        assert.equal(await page.locator('.thumb.selected').count(),2);
        await page.setViewportSize({width:390,height:844});await page.waitForTimeout(230);
        const client=await ctx.newCDPSession(page);
        const pinch=async(type,r)=>client.send('Input.dispatchTouchEvent',{type,touchPoints:r?[{x:195-r,y:350,id:1},{x:195+r,y:350,id:2}]:[]});
        const size=async()=>page.locator('#sheet').evaluate(c=>c.clientWidth);
        const initial=await size();await pinch('touchStart',40);await pinch('touchMove',70);await pinch('touchEnd',0);
        assert.ok(await size()>initial*1.3);await page.tap('[data-act=zoom]');await page.tap('[data-act=fit]');
      }
      if(phase==='export'){await page.locator('[data-act="export"]').tap();await page.selectOption('#quality','target')}
      for(const [width,height] of sets){
        await page.setViewportSize({width,height});await page.waitForTimeout(115);
        const problem=await page.evaluate((phase)=>{
          const items=phase==='export'?'dialog[open] button,dialog[open] select,dialog[open] input':phase==='edit'?'.rail button,.viewer input':'#home button, header button';
          return Array.from(document.querySelectorAll(items)).filter(el=>{
            const r=el.getBoundingClientRect();
            if(!r.width||!r.height)return false;
            return r.left< -1||r.right>innerWidth+1||(phase==='edit'&&(r.top<0||r.bottom>innerHeight+1))
          }).map(el=>el.title||el.innerText||el.id||el.dataset.act);
        },phase);
        if(problem.length){console.error(width,height,phase,problem);process.exitCode=1}
        if(width===320||width===768||width===844)await page.screenshot({path:'qa/size-'+width+'-'+phase+'.png'})
      }
    }
    if(!process.exitCode)console.log('Responsive checks passed',sets.length,'sizes, three states and touch selection, rotation and undo');
  }finally{await browser.close()}
})()
