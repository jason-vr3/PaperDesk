const {chromium}=require('playwright'),assert=require('node:assert/strict'),fs=require('fs');
const base=process.argv[2]||'http://127.0.0.1:48632/';
const out='qa';fs.mkdirSync(out,{recursive:true});
(async()=>{
const browser=await chromium.launch({channel:'chrome',headless:true});
try{
for(const mobile of [false,true]){
const ctx=await browser.newContext({viewport:mobile?{width:390,height:844}:{width:1440,height:900},acceptDownloads:true,hasTouch:mobile,isMobile:mobile,deviceScaleFactor:1});
const page=await ctx.newPage(),logs=[],calls=[];
page.setDefaultTimeout(40000);
const id=mobile?'phone':'desktop',shot=async n=>page.screenshot({path:out+'/'+id+'-'+n+'.png'});
const click=async a=>page.locator('[data-act="'+a+'"]:visible').last().click();
page.on('pageerror',e=>logs.push(e.message));page.on('console',m=>{if(m.type()==='error')logs.push(m.text())});page.on('request',req=>{if(req.url().startsWith('http'))calls.push([req.method(),req.url()])});
page.on('dialog',d=>d.accept());
try{
await page.goto(base);await page.waitForFunction(()=>document.querySelector('#offline span').textContent.includes('已可离线'));
await shot('home');await click('sample');await page.waitForFunction(()=>document.querySelectorAll('.thumb').length===3&&document.querySelector('#sheet').width>100);
await page.waitForTimeout(330);await shot('edit');
const thumb=i=>page.locator('.thumb').nth(i);
await thumb(1).click();await page.waitForFunction(()=>document.querySelector('#sheet').width>document.querySelector('#sheet').height);
await click('paper');await page.locator('[data-value=portrait]').click();await page.selectOption('#margin','10');await page.click('#apply');
await page.waitForFunction(()=>document.querySelector('#sheet').width<document.querySelector('#sheet').height);
await click('crop');await page.selectOption('#ratio','1');await shot('crop');await page.click('#cropOK');
await click('right');await click('copy');assert.equal(await page.locator('.thumb').count(),4);
await click('delete');await click('undo');assert.equal(await page.locator('.thumb').count(),4);await click('redo');
await click('export');await page.selectOption('#scope','range');await page.fill('#outRange','1,3');await page.click('#go');await page.waitForSelector('#download');
const dl=page.waitForEvent('download');await page.click('#download');await (await dl).saveAs(out+'/'+id+'-extract.pdf');await click('close');
await click('compress');await page.selectOption('#quality','target');await page.fill('#mb','1');await shot('compress');await page.click('#go');
await page.waitForSelector('#download');const dl2=page.waitForEvent('download');await page.click('#download');await (await dl2).saveAs(out+'/'+id+'-compress.pdf');await click('close');
await click('theme');await page.locator('[data-t=dark]').click();await popClose();await page.waitForTimeout(230);await shot('dark');
await ctx.setOffline(true);await page.reload();await click('sample');await page.waitForFunction(()=>document.querySelectorAll('.thumb').length===3&&document.querySelector('#sheet').width>100);
await click('export');await page.click('#go');await page.waitForSelector('#download');await popClose();
assert.ok(calls.every(([m,u])=>m==='GET'&&u.startsWith(base)));
assert.deepEqual(logs,[]);console.log(id,'passed, offline export OK, all requests local GET',calls.length);
async function popClose(){await page.locator('#pop .dhead button').click()}
}catch(e){await shot('FAIL');console.error(id,e.message,logs,await page.locator('body').innerText());process.exitCode=1}
await ctx.close()
}
}finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})


