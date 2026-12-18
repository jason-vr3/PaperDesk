const { chromium } = require('playwright');
const fs=require('fs');
(async()=>{
  const browser=await chromium.launch({channel:'chrome',headless:true});
  try{
    const page=await browser.newPage();
    for(const s of [192,512]){
      await page.setViewportSize({width:s,height:s});
      await page.setContent('<body style="margin:0">'+fs.readFileSync('mark.svg','utf8')+'</body>');
      await page.screenshot({path:'icon-'+s+'.png',omitBackground:true})
    }
  }finally{await browser.close()}
})()
