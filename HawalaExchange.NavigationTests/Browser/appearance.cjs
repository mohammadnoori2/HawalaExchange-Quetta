const {chromium}=require('playwright'),fs=require('fs'),path=require('path'),assert=require('node:assert/strict');
const root=path.resolve(__dirname,'../../HawalaExchange.Web/wwwroot'),qa=path.resolve(root,'../obj/tenant-reference-qa');
(async()=>{const browser=await chromium.launch({channel:'msedge',headless:true});try{let user='A',failSave=false;const saved={A:{font:'vazirmatn',size:'normal'},B:{font:'arial',size:'large'}},writes=[];
const page=await browser.newPage({viewport:{width:1366,height:768}}),errors=[];page.on('pageerror',e=>errors.push(e.message));
await page.route('**/*',r=>{const u=new URL(r.request().url());if(u.hostname!=='appearance.test')return r.abort();if(u.pathname==='/api/appearance'){if(r.request().method()==='POST'){assert.equal(r.request().headers()['x-csrf'],'test-token');const value=r.request().postDataJSON();assert.deepEqual(Object.keys(value).sort(),['font','size']);writes.push(value);if(failSave)return r.fulfill({status:500});saved[user]=value;return r.fulfill({status:200});}return r.fulfill({json:{...saved[user],headerName:'X-CSRF',requestToken:'test-token'}});}if(u.pathname==='/qa/chart.js')return r.fulfill({path:path.resolve(root,'../obj/chart-4.4.7-qa.js'),contentType:'application/javascript'});if(!path.extname(u.pathname)){const name=u.pathname==='/correspondents'?'correspondents':u.pathname==='/pending'?'pending':u.pathname==='/deposit'?'deposit':u.pathname==='/create'?'create':'appearance';const file=name==='create'?path.resolve(root,'../obj/compact-finance-qa/HawalaReceive-Pending.html'):path.join(qa,name+'.html');return r.fulfill({contentType:'text/html',body:`<!doctype html><html dir="rtl" lang="fa"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><link rel="stylesheet" href="/lib/bootstrap/dist/css/bootstrap.rtl.min.css"><link rel="stylesheet" href="/lib/bootstrap-icons/font/bootstrap-icons.min.css"><link rel="stylesheet" href="/styles/app.css"><link rel="stylesheet" href="/styles/foundation/themes.css"><link rel="stylesheet" href="/styles/foundation/appearance.css"><script src="/js/app-theme.js"></script><script src="/qa/chart.js"></script><script src="/js/dashboard.js"></script></head><body><div class="app-shell"><aside class="sidebar" aria-label="قائمة"></aside><main class="app-main">${fs.readFileSync(file,'utf8')}<article class="hawala-receipt" style="font-family:Tahoma;font-size:11px;width:72mm"><span id="receipt-text">رسید 1,000 AFN</span></article><div data-no-appearance style="font-family:Arial;font-size:10px"><span id="pdf-text">PDF</span></div><i class="bi bi-send" id="test-icon"></i><div style="height:180px"><canvas id="dailyChart"></canvas></div></main></div><script src="/js/app-appearance.js"></script></body></html>`});}const f=path.resolve(root,'.'+u.pathname);return f.startsWith(root+path.sep)&&fs.existsSync(f)?r.fulfill({path:f,contentType:f.endsWith('.js')?'application/javascript':f.endsWith('.css')?'text/css':undefined}):r.abort();});
await page.goto('http://appearance.test/');await page.locator('select[data-appearance-font]').waitFor();await page.waitForFunction(()=>!document.querySelector('select[data-appearance-font]').disabled);await page.evaluate(()=>document.fonts.ready);
const receipt=await page.locator('#receipt-text').evaluate(e=>({font:getComputedStyle(e).fontFamily,size:getComputedStyle(e).fontSize}));const original=await page.locator('.appearance-preview p').first().evaluate(e=>parseFloat(getComputedStyle(e).fontSize));
for(const font of ['vazirmatn','tahoma','arial'])for(const size of ['small','normal','large','xlarge']){await page.selectOption('select[data-appearance-font]',font);await page.selectOption('select[data-appearance-size]',size);const factor={small:.9,normal:1,large:1.15,xlarge:1.3}[size];const actual=await page.locator('.appearance-preview p').first().evaluate(e=>parseFloat(getComputedStyle(e).fontSize));assert.ok(Math.abs(actual-original*factor)<.1,`${font} ${size} ${actual}`);assert.deepEqual(await page.locator('#receipt-text').evaluate(e=>({font:getComputedStyle(e).fontFamily,size:getComputedStyle(e).fontSize})),receipt);assert.equal(await page.locator('#pdf-text').evaluate(e=>getComputedStyle(e).fontSize),'10px');assert.ok((await page.locator('#test-icon').evaluate(e=>getComputedStyle(e,'::before').fontFamily)).includes('bootstrap-icons'));}
await page.evaluate(()=>renderDailyChart('dailyChart',['روز 1','روز 2'],[1,2]));assert.ok((await page.evaluate(()=>Chart.getChart('dailyChart').options.scales.x.ticks.font.family)).includes('Arial'));
await page.click('[data-appearance-save]');await page.waitForFunction(()=>document.querySelector('[data-appearance-status]').textContent.includes('ذخیره شد'));assert.deepEqual(saved.A,{font:'arial',size:'xlarge'});await page.reload();await page.waitForFunction(()=>document.body.dataset.appearanceSize==='xlarge');assert.equal(await page.inputValue('select[data-appearance-font]'),'arial');
await page.setViewportSize({width:375,height:812});assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));await page.screenshot({path:path.join(qa,'appearance-mobile.png'),fullPage:true,animations:'disabled'});await page.setViewportSize({width:1366,height:768});await page.screenshot({path:path.join(qa,'appearance-large.png'),fullPage:true,animations:'disabled'});
await page.evaluate(()=>{const node=document.createElement('p');node.className='dynamic-check';node.textContent='ردیف تازه';document.querySelector('.appearance-preview').append(node);});await page.waitForFunction(()=>document.querySelector('.dynamic-check').style.fontSize);assert.ok(Math.abs(await page.locator('.dynamic-check').evaluate(e=>parseFloat(getComputedStyle(e).fontSize))-original*1.3)<.1);
await page.evaluate(()=>window.dispatchEvent(new Event('beforeprint')));assert.ok(Math.abs(await page.locator('.appearance-preview p').first().evaluate(e=>parseFloat(getComputedStyle(e).fontSize))-original)<.1);await page.evaluate(()=>window.dispatchEvent(new Event('afterprint')));
await page.click('[data-appearance-reset]');assert.equal(await page.inputValue('select[data-appearance-font]'),'vazirmatn');await page.click('[data-appearance-save]');await page.waitForFunction(()=>document.querySelector('[data-appearance-status]').textContent.includes('ذخیره شد'));
failSave=true;await page.selectOption('select[data-appearance-size]','large');await page.click('[data-appearance-save]');await page.waitForFunction(()=>document.querySelector('[data-appearance-status]').textContent.includes('ناموفق'));assert.equal(saved.A.size,'normal');failSave=false;
user='B';await page.reload();await page.waitForFunction(()=>document.body.dataset.appearanceSize==='large');assert.equal(await page.inputValue('select[data-appearance-font]'),'arial');assert.deepEqual(saved.A,{font:'vazirmatn',size:'normal'});
for(const route of ['deposit','create']){saved.B={font:'tahoma',size:'xlarge'};await page.goto('http://appearance.test/'+route);await page.waitForFunction(()=>document.body.dataset.appearanceSize==='xlarge');await page.screenshot({path:path.join(qa,'appearance-'+route+'.png'),fullPage:true,animations:'disabled'});const box=await page.locator('.modal-content').first().boundingBox();assert.ok(box.y>=0&&box.y+box.height<=769,route+' modal clipped');assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));}
for (const route of ['correspondents','pending']) {
 saved.B={font:'tahoma',size:'xlarge'};
 await page.setViewportSize({width:1100,height:768});
 await page.goto('http://appearance.test/'+route);
 await page.waitForFunction(()=>document.body.dataset.appearanceSize==='xlarge');
 const viewport=page.locator('[data-appearance-scroll]').first();
 await viewport.waitFor();
 assert.equal(await viewport.getAttribute('tabindex'),'0');
 assert.equal(await page.locator('.table-horizontal-scrollbar').count(),0);
 assert.ok(await viewport.evaluate(e=>e.scrollWidth>e.clientWidth),route+' must keep its wide table accessible');
 assert.ok(['auto','scroll'].includes(await viewport.evaluate(e=>getComputedStyle(e).overflowX)));
 const before=await viewport.evaluate(e=>e.scrollLeft);
 await viewport.focus(); await page.keyboard.press('ArrowLeft');
 await page.waitForFunction(()=>document.querySelector('[data-appearance-scroll]').scrollLeft!==0);
 assert.notEqual(await viewport.evaluate(e=>e.scrollLeft),before);
 await viewport.evaluate(e=>e.scrollLeft=-e.scrollWidth);
 const reachable=await viewport.evaluate(e=>{const cell=e.querySelector('tbody tr:last-child td:last-child');const c=cell.getBoundingClientRect(),v=e.getBoundingClientRect();return c.left>=v.left-1&&c.right<=v.right+1;});
 assert.ok(reachable,route+' last operation column must be reachable');
 assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),route+' page overflow');
 await page.screenshot({path:path.join(qa,'appearance-scroll-'+route+'.png'),fullPage:true,animations:'disabled'});
}
// Real selection module plus real hawala markup: repeated summary DOM updates must
// never turn the previous enlarged font into the next measurement baseline.
for (const size of ['large','xlarge']) {
 saved.B={font:'tahoma',size};
 await page.setViewportSize({width:1366,height:768});
 await page.goto('http://appearance.test/pending');
 await page.waitForFunction(size=>document.body.dataset.appearanceSize===size,size);
 await page.evaluate(async()=>{
   const table=document.querySelector('table');table.id='font-stability-records';
   const ids=[...table.querySelectorAll('[data-record-id]')].map(e=>Number(e.dataset.recordId));
   const summary=document.createElement('div');summary.id=table.id+'-amount-status';summary.className='record-amount-status';table.parentElement.append(summary);
   window.testSelection=await import('/js/record-selection.js');
   testSelection.mount(table.id,{invokeMethodAsync:()=>Promise.resolve([])},[],ids,'font-stability',ids.map(id=>({id,currency:'AFN',original:'1000',settlementCurrency:'USD',converted:'15',correspondentId:1,correspondent:'Agent',cancelled:false})),'v1');
 });
 await page.waitForTimeout(350);
 const sample=page.locator('tbody tr:first-child span,tbody tr:first-child a,tbody tr:first-child button');
 const baseline=await sample.evaluateAll(nodes=>nodes.map(e=>parseFloat(getComputedStyle(e).fontSize)));
 for(let index=0;index<6;index++) {
   const cell=page.locator('.record-selection-cell').nth(index);
   await cell.scrollIntoViewIfNeeded();const box=await cell.boundingBox();
   await page.mouse.move(box.x+box.width/2,box.y+box.height/2);await page.mouse.down();
   await page.mouse.move(2,box.y+box.height/2,{steps:12});await page.mouse.up();
   // Double-click an actual visible row cell, retaining the user's native event sequence.
   const text=page.locator('tbody tr').nth(index).locator('td').nth(3);
   await text.scrollIntoViewIfNeeded();await text.dblclick();
   await page.waitForTimeout(350);
   const after=await sample.evaluateAll(nodes=>nodes.map(e=>parseFloat(getComputedStyle(e).fontSize)));
   assert.equal(after.length,baseline.length);
   after.forEach((font,i)=>assert.ok(Math.abs(font-baseline[i])<.15,`${size} selection ${index}: font ${i} grew from ${baseline[i]} to ${font}`));
 }
 await page.evaluate(()=>testSelection.unmount('font-stability-records'));
 console.log('PASS: stable '+size+' font after six real drag selections and double-clicks.');
}
assert.deepEqual(errors,[]);console.log('PASS: 12 font/size combinations, per-account reload, reset, failed save, CSRF header, receipt/PDF/icon isolation, print restoration, responsive forms.');}finally{await browser.close();}})().catch(e=>{console.error(e);process.exitCode=1});
