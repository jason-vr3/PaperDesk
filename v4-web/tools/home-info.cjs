// Test the built UI and same-origin Cloudflare trace without contacting the network.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),fs=require('node:fs');
const host='https://paperdesk.example',trace=host+'/cdn-cgi/trace';
(async()=>{
  const browser=await chromium.launch({channel:'chrome',headless:true});
  try{
    const ctx=await browser.newContext({serviceWorkers:'block'});
    const page=await ctx.newPage(),requests=[],errors=[];
    page.setDefaultTimeout(10000);page.on('pageerror',e=>errors.push(e.message));
    const ip4='203.0.113.18',ip6='2001:0db8:abcd:ab12:abcd:1234:5678:abcd';
    let reply=ip4;
    await ctx.addCookies([{url:host,name:'test',value:'must-not-send'}]);
    await ctx.route('**/*',async route=>{
      const req=route.request(),url=new URL(req.url());
      if(req.url()===trace){
        requests.push(await req.allHeaders());
        return route.fulfill({contentType:'text/plain; charset=UTF-8',body:'fl=test\nip='+reply+'\ncolo=TEST\n'})
      }
      assert.equal(url.origin,host);
      return route.fulfill({path:'dist'+(url.pathname==='/'?'/index.html':url.pathname)})
    });
    fs.mkdirSync('qa',{recursive:true});
    await page.addInitScript(()=>{
      const fetch0=window.fetch;
      window.fetch=(url,init)=>{
        if(url==='/cdn-cgi/trace')window.traceCache=init.cache;
        return fetch0(url,init)
      }
    });
    await page.goto(host);
    const ip=page.locator('#accessIP'),version=await page.locator('#version').textContent();
    assert.match(version,/^v4[.]/);
    await ip.waitFor();
    assert.equal(await ip.textContent(),'IP '+ip4);
    assert.equal(requests.length,1);
    assert.ok(!requests[0].cookie&&!requests[0].referer);
    assert.equal(await page.evaluate(()=>window.traceCache),'no-store');
    for(const address of [ip4,ip6]){
      if(address===ip6){reply=ip6;await page.reload();await ip.waitFor()}
      assert.equal(await ip.textContent(),'IP '+address);
      for(const width of [320,360,390,500,501,740,741,768,1020,1021,1140,1440]){
        await page.setViewportSize({width,height:width===320?568:width<700?844:850});
        const fits=await page.evaluate(()=>{
          const rect=sel=>document.querySelector(sel).getBoundingClientRect();
          const boxes=['.brand','#accessIP','.local','header [data-act=theme]','header [data-act=help]'].map(rect);
          return boxes.every((a,i)=>a.width>0&&a.left>=0&&a.right<=innerWidth+1&&
            boxes.slice(i+1).every(b=>a.right<=b.left||b.right<=a.left||a.bottom<=b.top||b.bottom<=a.top))&&
            rect('#version').width>0&&rect('#version').right<=rect('.brand').right+1
        });
        assert.ok(fits,'check header '+width+' '+address);
        if([320,390,1440].includes(width))await page.screenshot({path:'qa/ip-'+(address===ip6?'6':'4')+'-'+width+'.png'})
      }
    }
    await page.click('[data-act=help]');
    assert.ok((await page.locator('#pop p').first().textContent()).startsWith(version+' '));
    await page.keyboard.press('Escape');
    await page.click('[data-act=sample]');await page.waitForSelector('.thumb');
    assert.equal(await ip.isVisible(),false);
    await ctx.setOffline(true);await ip.waitFor({state:'hidden'});
    await page.waitForFunction(()=>!document.getElementById('accessIP').textContent);
    reply='999.88.22.11';
    const next=page.waitForResponse(trace);
    await ctx.setOffline(false);await next;
    await page.waitForTimeout(80);
    assert.equal(await ip.textContent(),'');
    assert.deepEqual(errors,[]);
    console.log('Home version and trace passed, IPv4/IPv6 across 12 widths, no cookies, editor hidden, offline and invalid IP cleared.')
  }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
