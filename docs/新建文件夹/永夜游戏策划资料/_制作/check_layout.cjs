const fs=require('fs');
const path=require('path');
const {pathToFileURL}=require('url');
const {chromium}=require('C:/Users/wuyu/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
const root=path.resolve(__dirname,'..');
const out=path.join(__dirname,'版式检查');fs.mkdirSync(out,{recursive:true});
(async()=>{
 const browser=await chromium.launch({executablePath:'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',headless:true});
 const page=await browser.newPage({viewport:{width:1440,height:1100},deviceScaleFactor:1});
 const reports=[];
 const files=fs.readdirSync(root).filter(x=>x.endsWith('.html')).sort();
 for(let i=0;i<files.length;i++){
  await page.goto(pathToFileURL(path.join(root,files[i])).href);await page.evaluate(()=>document.fonts.ready);
  const result=await page.evaluate(()=>({title:document.title,sections:document.querySelectorAll('main h2,main h3').length,bodyHeight:document.body.scrollHeight,viewportWidth:innerWidth,documentWidth:document.documentElement.scrollWidth,tables:[...document.querySelectorAll('table')].map(t=>({width:t.getBoundingClientRect().width,available:t.parentElement.clientWidth,rows:t.rows.length})),links:[...document.querySelectorAll('a')].map(a=>a.getAttribute('href')),missingAnchors:[...document.querySelectorAll('a[href^="#"]')].filter(a=>!document.getElementById(a.getAttribute('href').slice(1))).map(a=>a.getAttribute('href'))}));
  result.missingFiles=result.links.filter(x=>!x.startsWith('#')).filter(x=>!fs.existsSync(path.resolve(root,decodeURIComponent(x))));
  await page.screenshot({path:path.join(out,`${i}_top.png`)});
  if(i>0){
   await page.locator('main h2').nth(4).scrollIntoViewIfNeeded();await page.screenshot({path:path.join(out,`${i}_middle.png`)});
   await page.locator('main h2').last().scrollIntoViewIfNeeded();await page.screenshot({path:path.join(out,`${i}_end.png`)});
   await page.pdf({path:path.join(out,`${i}_print.pdf`),printBackground:true,preferCSSPageSize:true});
  }
  await page.setViewportSize({width:430,height:932});await page.evaluate(()=>scrollTo(0,0));
  result.mobile=await page.evaluate(()=>({documentWidth:document.documentElement.scrollWidth,viewportWidth:innerWidth,tableScrollers:[...document.querySelectorAll('.table-wrap')].filter(t=>t.scrollWidth>t.clientWidth).length}));
  if(i===1)await page.screenshot({path:path.join(out,'mobile.png')});
  await page.setViewportSize({width:1440,height:1100});
  reports.push({file:files[i],...result});
 }
 fs.writeFileSync(path.join(__dirname,'版式核对.json'),JSON.stringify(reports,null,2),'utf8');
 console.log(JSON.stringify(reports.map(({file,title,sections,bodyHeight,documentWidth,viewportWidth,missingAnchors,missingFiles,mobile,tables})=>({file,title,sections,bodyHeight,documentWidth,viewportWidth,missingAnchors,missingFiles,mobile,overflowTables:tables.filter(t=>t.width>t.available+2)})),null,2));
 await browser.close();
})().catch(e=>{console.error(e);process.exitCode=1});
