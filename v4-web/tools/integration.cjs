const {chromium}=require('playwright'),assert=require('node:assert/strict'),fs=require('fs');
const base=process.argv[2]||'http://127.0.0.1:48632/';
(async()=>{
 const br=await chromium.launch({channel:'chrome',headless:true});
 const ctx=await br.newContext({viewport:{width:1366,height:820},acceptDownloads:true});
 const page=await ctx.newPage(),logs=[],calls=[];
 page.on('request',r=>{if(r.url().startsWith('http'))calls.push([r.method(),r.url()])});
 page.on('pageerror',e=>logs.push(e.message));
 page.on('dialog',d=>d.accept());
 const click=a=>page.locator('[data-act="'+a+'"]:visible').last().click();
 const pick=(v)=>page.setInputFiles('#picker',v);
 const selectFile=async(a,v)=>{
   const chosen=page.waitForEvent('filechooser');
   await click(a);await (await chosen).setFiles(v)
 };
 const close=()=>page.click('#pop .dhead button');
 const count=n=>page.waitForFunction(n=>document.querySelectorAll('.thumb').length===n,n);
 const save=async name=>{
   await page.waitForSelector('#download');
   const dl=page.waitForEvent('download');await page.click('#download');await (await dl).saveAs('qa/'+name+'.pdf');await close()
 };
 page.setDefaultTimeout(40000);
 try {
   await page.goto(base);await page.waitForSelector('[data-act=sample]');
   await pick(['qa/36.pdf','qa/test.jpg']);await count(37);
   await click('more');await selectFile('insert','qa/pass.pdf');
   await page.fill('#pwd','bad');await page.click('#submit');
   await page.waitForFunction(()=>document.querySelector('#pop[open] #pwd')?.value==='');
   await page.fill('#pwd','test');await page.click('#submit');await page.fill('#rng','36,3');await page.click('#submit');await count(39);
   await page.locator('.thumb').nth(3).click();await click('right');
   await click('last');await page.waitForFunction(()=>document.querySelector('#sheet').width>100);
   await click('crop');await page.selectOption('#ratio','1');await page.click('#cropOK');
   await click('paper');await page.click('[data-value=landscape]');await page.selectOption('#margin','10');await page.click('#apply');
   await page.waitForFunction(()=>document.getElementById('sheet').width>document.getElementById('sheet').height);
   await page.waitForTimeout(300);
   fs.writeFileSync('qa/preview.png',Buffer.from(await page.locator('#sheet').evaluate(c=>c.toDataURL().split(',')[1]),'base64'));
   await click('export');await page.selectOption('#scope','range');await page.fill('#outRange','0,1');await page.click('#go');await page.waitForSelector('#warning:visible');
   await page.fill('#outRange','1-4，39');await page.click('#go');await save('assembled');
   console.log('Mixed files, wrong then correct password, selected insertion, crop, rotate, margin, invalid/valid range passed');
   await click('new');if(await page.locator('#submit').count())await page.click('#submit');
   await click('compressMode');await selectFile('open','qa/36.pdf');await page.waitForSelector('#go');
   assert.ok(await page.isChecked('#outPres'));assert.equal(await page.inputValue('#quality'),'office');await page.click('#go');await save('quick');
   await click('new');await click('sample');await count(3);await page.keyboard.press('Control+a');await click('delete');await count(0);await click('undo');await count(3);
   await page.locator('.thumb').first().click();await click('more');await click('sort');await page.fill('#at','2');await page.click('#submit');await page.waitForSelector('#pop',{state:'hidden'});
   await page.waitForFunction(()=>document.querySelector('#sheet').width>100);
   await page.evaluate(async()=>{
     const data=new DataTransfer(),img=document.querySelector('#sheet');
     const blob=await new Promise(r=>img.toBlob(r)); data.items.add(new File([blob],'snip.png',{type:'image/png'}));
     document.body.dispatchEvent(new ClipboardEvent('paste',{clipboardData:data,bubbles:true}))
   });
   await count(4);await pick({name:'malformed.pdf',mimeType:'application/pdf',buffer:Buffer.from('broken')});
   await page.getByText('有文件未能添加').waitFor();await close();await count(4);
   assert.deepEqual(logs,[]);assert.ok(calls.every(([method,url])=>method==='GET'&&url.startsWith(base)));
   console.log('Quick compress, multiple selection, undo, move, synthetic paste, malformed file recovery and local requests passed')
 }catch(e){
   console.error(e.stack,logs, (await page.locator('body').innerText()).slice(-600));await page.screenshot({path:'qa/integration-failure.png'});process.exitCode=1
 }finally{await br.close()}
})()

