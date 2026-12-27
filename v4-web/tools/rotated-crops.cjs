// Run after tools/fixtures.py with tools/serve.cjs listening on the given loopback URL.
const {chromium}=require('playwright'),assert=require('node:assert/strict');
const base=process.argv[2]||'http://127.0.0.1:48632/';
const colors=[[240,15,15],[15,15,235],[230,212,12],[15,220,15]];
const dimensions=canvas=>[canvas.width,canvas.height];
function sample(canvas){
  return Array.from(canvas.getContext('2d').getImageData(canvas.width*.18,canvas.height*.18,1,1).data).slice(0,3)
}
(async()=>{
  const browser=await chromium.launch({channel:'chrome',headless:true});
  try{
    for(const phone of [false,true]){
      const mode=phone?'phone':'desktop';
      const page=await browser.newPage({viewport:phone?{width:390,height:844}:{width:1350,height:860},hasTouch:phone,isMobile:phone});
      const errors=[];
      page.on('pageerror',e=>errors.push(e.message));
      const act=a=>page.locator('[data-act="'+a+'"]:visible').last().click();
      const save=async name=>{
        await page.click('#go');
        await page.waitForSelector('#download');
        const download=page.waitForEvent('download');
        await page.click('#download');
        await (await download).saveAs('qa/'+name+'.pdf');
        await page.locator('#pop .dhead button').click()
      };
      try{
        await page.goto(base);
        const files=['qa/corners.png','qa/corners.pdf'];
        await page.setInputFiles('#picker',Array.from({length:4},()=>files).flat());
        await page.waitForFunction(()=>document.querySelectorAll('.thumb').length===12);
        // Export the four copies of each source page together for independent pixel checks.
        const indices=[0,3,6,9,1,4,7,10,2,5,8,11];
        for(let i=0;i<12;i++){
          const turn=(i%4+Number(i>=8))%4;
          await page.locator('.thumb').nth(indices[i]).click();
          if(i%4===3)await act('left');
          else for(let k=0;k<i%4;k++)await act('right');
          await act('crop');
          const canvas=page.locator('#cropCanvas');
          await canvas.waitFor();
          // Use positions after the dialog's entry animation, especially on mobile.
          await page.locator('#pop').evaluate(el=>Promise.all(el.getAnimations().map(a=>a.finished)));
          const [w,h]=await canvas.evaluate(dimensions);
          assert.ok(Math.abs(w/h-(turn%2?5/8:8/5))<.004,[mode,i,w,h].join(':'));
          const rgb=await canvas.evaluate(sample);
          assert.ok(rgb.every((v,k)=>Math.abs(v-colors[turn][k])<6),[mode,i,rgb].join(':'));
          const r=await canvas.boundingBox();
          await page.mouse.move(r.x+r.width-3,r.y+r.height-3);
          await page.mouse.down();
          await page.mouse.move(r.x+r.width*.4,r.y+r.height*.4,{steps:4});
          await page.mouse.up();
          await page.click('#cropOK');
          if(i===1){
            await act('undo');await act('redo');
            await act('crop');await page.waitForSelector('#cropCanvas');
            const outside=c=>c.getContext('2d').getImageData(c.width*.77,c.height*.77,1,1).data[1];
            const masked=await canvas.evaluate(outside);
            await page.click('#resetCrop');
            assert.ok((await canvas.evaluate(outside))>masked+50,'Reset did not remove prior rotated crop');
            await page.selectOption('#ratio','1');await page.keyboard.press('Escape');
            assert.equal(await canvas.count(),0);
          }
        }
        await act('export');
        await page.check('#outPres');await page.selectOption('#scope','range');
        await page.fill('#outRange',indices.map(i=>i+1).join(','));
        await save('rotated-crops-'+mode);
        if(!phone){
          await act('new');if(await page.locator('#submit:visible').count())await page.click('#submit');
          await page.setInputFiles('#picker','qa/gray.pdf');
          await page.waitForSelector('.thumb');
          await act('compress');await page.check('#outPres');
          await page.selectOption('#quality','small');await save('gray-small')
        }
        assert.deepEqual(errors,[]);
        console.log(mode,'rotated image, PDF, pre-rotated PDF, crop reopen, reset, undo, redo passed')
      }finally{await page.close()}
    }
  }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
