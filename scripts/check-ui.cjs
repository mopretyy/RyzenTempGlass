// Optional headless layout/bridge check: NODE_PATH=<playwright node_modules> node scripts/check-ui.cjs
// Not a replacement for the real Windows/WebView2/desktop-layer capture.
const {chromium}=require('playwright');
const baseAssert=require('node:assert/strict');
const path=require('node:path');
const fs=require('node:fs');
const {pathToFileURL}=require('node:url');
let checks=0;
const count=fn=>(...args)=>{checks++;return fn(...args)};
const assert=Object.assign(count(baseAssert),{equal:count(baseAssert.equal),deepEqual:count(baseAssert.deepEqual),match:count(baseAssert.match),notEqual:count(baseAssert.notEqual),ok:count(baseAssert.ok)});
(async()=>{
 const out=process.env.UI_PROOF_DIR||'/tmp/rtg-ui-proof';fs.mkdirSync(out,{recursive:true});
 const browser=await chromium.launch({headless:true,args:['--no-sandbox']});
 const page=await browser.newPage({viewport:{width:380,height:760},deviceScaleFactor:2});
 const errors=[];page.on('pageerror',e=>errors.push(e.message));
 await page.addInitScript(()=>{window.messages=[];window.chrome={webview:{postMessage:m=>window.messages.push(JSON.parse(m))}}});
 await page.goto(pathToFileURL(path.join(__dirname,'../ui/index.html')).href);
 const host=data=>page.evaluate(m=>__host({type:'state',...m}),data);
 const take=()=>page.evaluate(()=>messages.splice(0));
 const background=selector=>page.locator(selector).evaluate(el=>getComputedStyle(el).backgroundColor);
 const center=async sel=>{const b=await page.locator(sel).boundingBox();return{x:b.x+b.width/2,y:b.y+b.height/2}};
 const settle=ms=>page.waitForTimeout(ms??220);
 const opaque=bg=>{const m=/^rgba?\(([^)]+)\)$/.exec(bg);if(!m)return false;const p=m[1].split(',').map(s=>parseFloat(s));return p.length===3||p[3]===1};
 const errorDetail='Не найден скрипт: D:\\App\\RyzenAdj\\Ryzen Control Classic\\Ryzen Temp Menu.ps1. Укажите папку RyzenAdj в настройках.';
 const fail=()=>page.evaluate(detail=>__host({type:'toast',detail,bad:true,source:'profile'}),errorDetail);
 await host({scriptExists:true,activeKey:'2',wallpaperColors:['#536078','#344258','#848b99','#30343f']});
 await page.locator('#mode-1').click();
 assert.deepEqual(await page.evaluate(()=>messages.at(-1)),{cmd:'applyProfile',key:'1'});
 assert.equal(await page.locator('#mode-1').evaluate(el=>el.classList.contains('wait')),true);
 assert.equal(await page.locator('#mode-1 .circle').evaluate(el=>getComputedStyle(el).animationName),'none');
 await host({busy:false,activeKey:'1'});
 await page.locator('#nav-settings').click();
 assert.deepEqual(await page.evaluate(()=>messages.at(-1)),{cmd:'openSettings'});
 assert.equal(await page.locator('#home-page').isVisible(),true);
 await page.screenshot({path:path.join(out,'html-main.png')});
 await host({previewOnly:true,scriptExists:false});
 assert.equal(await page.locator('#mode-1').isDisabled(),true);
 assert.equal(await page.locator('#preview-note').isVisible(),true);
 await page.screenshot({path:path.join(out,'html-preview.png')});
 await host({previewOnly:false,scriptExists:false});
 assert.equal(await page.locator('#script-warn').isVisible(),true,'#script-warn is visible when scriptExists is false');
 const size=await page.locator('#home-page').evaluate(el=>({client:el.clientHeight,scroll:el.scrollHeight}));
 assert(size.scroll<=size.client,JSON.stringify(size));

 // Live dashboard: renders monitor data, keeps honest placeholders when data is missing.
 await host({monitor:null});
 assert.equal(await page.locator('#m-watts').innerText(),'—');
 assert.equal(await page.locator('#m-batt-time').innerText(),'осталось —');
 assert.match(await page.locator('#proc-list').innerText(),/Мониторинг запускается/);
 const sample={onAc:false,watts:{battery:8.4,apu:3.6,charge:null,total:8.4},battery:{percent:31,remainingWh:12.3,fullWh:40,minutesLeft:92,voltage:11.9,state:'discharging'},cpu:{percent:12.3},gpu:{percent:3.0},memory:{usedGb:6.2,totalGb:15.4},processes:[{pid:1,name:'chrome',cpuPercent:12.3,gpuPercent:4.5,memoryMb:1520},{pid:2,name:'explorer',cpuPercent:3.2,gpuPercent:0,memoryMb:180},{pid:3,name:'Ryzen Temp',cpuPercent:1.1,gpuPercent:0.4,memoryMb:64},{pid:4,name:'Telegram',cpuPercent:0.8,gpuPercent:0.1,memoryMb:220},{pid:5,name:'steam',cpuPercent:0.4,gpuPercent:0,memoryMb:410},{pid:6,name:'extra',cpuPercent:0.1,gpuPercent:0,memoryMb:10}]};
 await host({monitor:sample});
 assert.equal(await page.locator('#m-watts').innerText(),'8,4');
 assert.equal(await page.locator('#m-batt-pct').innerText(),'31');
 assert.match(await page.locator('#m-batt-time').innerText(),/^осталось ~1 ч 32 мин$/);
 assert.match(await page.locator('#m-batt-state').innerText(),/от батареи/);
 assert.equal(await page.locator('#m-apu').innerText(),'3,6');
 assert.equal(await page.locator('#m-cpu').innerText(),'12,3');
 assert.equal(await page.locator('#m-gpu').innerText(),'3');
 assert.match(await page.locator('#m-mem').innerText(),/ОЗУ 6,2 \/ 15,4 ГБ/);
 assert.equal(await page.locator('#proc-list .proc-row').count(),5,'Top 5 processes only');
 assert.equal(await page.locator('#proc-list .proc-row').first().locator('.proc-name').innerText(),'chrome');
 assert.equal(await page.locator('#proc-list .proc-row').first().locator('.proc-mem').innerText(),'1,5 ГБ');
 assert.equal(await page.locator('#proc-list .proc-row').first().locator('.pbar.cpu i').evaluate(el=>el.style.width),'12.3%');
 assert(parseFloat(await page.locator('#m-batt-ring').evaluate(el=>el.style.strokeDashoffset))>0);
 // Kill process from the load list: inline confirm, killProcess message, blocked row, immediate refresh.
 const procRows=page.locator('#proc-list .proc-row');
 await page.evaluate(()=>messages.splice(0));
 assert.equal(await procRows.first().locator('.proc-kill').innerText(),'✕');
 assert.equal(await procRows.first().locator('.proc-kill').getAttribute('title'),'Завершить процесс');
 assert.equal(await procRows.first().locator('.proc-kill').getAttribute('aria-label'),'Завершить процесс');
 assert.equal(await procRows.first().locator('.proc-kill').evaluate(el=>getComputedStyle(el).cursor),'pointer');
 await procRows.first().locator('.proc-kill').click();
 assert.equal(await procRows.first().evaluate(el=>el.classList.contains('confirming')),true);
 assert.equal(await procRows.first().locator('.proc-confirm-text').innerText(),'Завершить chrome?');
 assert.equal(await procRows.first().locator('.proc-yes').innerText(),'Да');
 assert.equal(await procRows.first().locator('.proc-no').innerText(),'Отмена');
 assert.deepEqual(await page.evaluate(()=>messages.splice(0)),[],'Inline confirm sends nothing yet');
 assert.equal(await procRows.first().locator('.proc-name').isVisible(),false,'Normal cells hidden while confirming');
 const confirmBox=await procRows.first().boundingBox();
 assert(confirmBox.height<=30,`Inline confirm stays a compact row: ${confirmBox.height}`);
 assert(await page.evaluate(()=>{const h=document.getElementById('home-page');return h.scrollWidth<=h.clientWidth}));
 await procRows.first().locator('.proc-no').click();
 assert.equal(await procRows.first().evaluate(el=>el.classList.contains('confirming')),false);
 assert.equal(await procRows.first().locator('.proc-name').isVisible(),true);
 assert.equal(await procRows.first().locator('.proc-kill').isVisible(),true);
 await procRows.first().locator('.proc-kill').click();
 await page.keyboard.press('Escape');
 assert.equal(await procRows.first().evaluate(el=>el.classList.contains('confirming')),false,'Escape cancels confirmation');
 await procRows.first().locator('.proc-kill').click();
 await procRows.first().locator('.proc-yes').click();
 assert.deepEqual(await page.evaluate(()=>messages.splice(0)),[{cmd:'killProcess',pid:1}]);
 assert.equal(await procRows.first().evaluate(el=>el.classList.contains('killing')),true);
 assert.equal(await procRows.first().locator('.proc-confirm-text').innerText(),'Завершаю…');
 assert.equal(await procRows.first().locator('.proc-yes').isVisible(),false);
 // A routine 1 s tick while the kill is in flight keeps the row blocked.
 await host({monitor:sample});
 assert.equal(await procRows.first().evaluate(el=>el.classList.contains('killing')),true);
 assert.equal(await procRows.first().locator('.proc-confirm-text').innerText(),'Завершаю…');
 // Host result: toast + immediate refreshed list without the killed process.
 await page.evaluate(s=>{__host({type:'toast',detail:'Процесс завершён',bad:false,source:'kill',pid:1});__host({type:'state',monitor:{...s,processes:s.processes.slice(1)}})},sample);
 assert.equal(await page.locator('#toast').isVisible(),true);
 assert.equal(await page.locator('#toast-text').innerText(),'Процесс завершён');
 assert.equal(await page.locator('#toast').evaluate(el=>el.classList.contains('bad')),false);
 assert.equal(await page.locator('#proc-list .proc-row').count(),5);
 assert.equal(await page.locator('#proc-list .proc-row').first().locator('.proc-name').innerText(),'explorer');
 // Failure: row becomes usable again, error toast stays.
 await procRows.nth(1).locator('.proc-kill').click();
 await procRows.nth(1).locator('.proc-yes').click();
 assert.deepEqual(await page.evaluate(()=>messages.splice(0)),[{cmd:'killProcess',pid:3}]);
 await page.evaluate(s=>{__host({type:'toast',detail:'Не удалось завершить: доступ запрещён',bad:true,source:'kill',pid:3});__host({type:'state',monitor:s})},sample);
 assert.equal(await page.locator('#toast').evaluate(el=>el.classList.contains('bad')),true);
 assert.match(await page.locator('#toast-text').innerText(),/доступ запрещён/);
 assert.equal(await procRows.nth(2).locator('.proc-name').innerText(),'Ryzen Temp');
 assert.equal(await procRows.nth(2).locator('.proc-kill').isVisible(),true,'Row is usable again after a failed kill');
 assert.equal(await procRows.nth(2).evaluate(el=>el.classList.contains('killing')),false);
 await page.locator('#toast-close').click();
 assert.equal(await page.locator('#toast').isVisible(),false);
 await host({monitor:{onAc:true,watts:{battery:null,apu:2.1,charge:25,total:25},battery:{percent:82,minutesLeft:40,state:'charging'},cpu:{percent:5},gpu:{percent:1},memory:{usedGb:4,totalGb:16},processes:[]}});
 assert.match(await page.locator('#m-batt-time').innerText(),/^до полной ~40 мин$/);
 assert.equal(await page.locator('#batt-ring').evaluate(el=>el.classList.contains('charge')),true);
 assert.match(await page.locator('#proc-list').innerText(),/Нет данных о процессах/);
 await host({monitor:null});

 // Mode cards: hover raises the surface to #272727 with no geometry change; the active card keeps the accent icon and accent hairline at rest.
 const modeLook=key=>page.evaluate(k=>{
  const b=document.getElementById('mode-'+k),c=b.querySelector('.circle'),s=getComputedStyle(b),t=getComputedStyle(c);
  return {bg:s.backgroundColor,border:s.borderTopColor,circleBg:t.backgroundColor,circleBorder:t.borderTopColor};
 },key);
 await host({busy:false,busyKey:null,activeKey:'1',previewOnly:false,scriptExists:true});
 await page.mouse.move(2,2);await settle();
 for(const key of ['0','1']){
  const sel='#mode-'+key;
  const before=await modeLook(key),boxBefore=await page.locator(sel).boundingBox();
  if(key==='0'){
   assert.equal(before.bg,'rgb(31, 31, 31)','Inactive mode card uses the card token');
   assert.equal(before.border,'rgba(255, 255, 255, 0.07)','Inactive mode card uses the hairline');
   assert.notEqual(before.circleBg,'rgb(110, 168, 255)','Inactive mode icon is not accent');
  }else{
   assert.equal(before.bg,'rgb(39, 39, 39)','Active mode card sits on card-2');
   assert.equal(before.border,'rgba(110, 168, 255, 0.4)','Active mode card keeps the accent hairline');
   assert.equal(before.circleBg,'rgb(110, 168, 255)','Active mode icon uses the single accent');
  }
  await page.hover(sel);await settle();
  const hovered=await modeLook(key),boxHover=await page.locator(sel).boundingBox();
  assert.equal(hovered.bg,'rgb(39, 39, 39)',`Mode ${key} hover raises the surface to #272727`);
  assert.deepEqual(boxHover,boxBefore,`Mode ${key} hover must not change geometry`);
  if(key==='0'){
   assert.equal(hovered.border,'rgba(255, 255, 255, 0.13)','Inactive hover strengthens the hairline');
   assert.equal(hovered.circleBg,before.circleBg,'Inactive hover keeps the icon surface');
  }else{
   assert.equal(hovered.border,'rgba(110, 168, 255, 0.4)','Active hover keeps the accent hairline');
   assert.equal(hovered.circleBg,'rgb(110, 168, 255)','Active hover keeps the accent icon');
  }
  await page.mouse.move(2,2);await settle();
  const left=await modeLook(key);
  assert.equal(left.bg,before.bg,`Mode ${key} background returns after mouse leave`);
  assert.equal(left.border,before.border,`Mode ${key} border returns after mouse leave`);
  assert.equal(left.circleBg,before.circleBg,`Mode ${key} icon surface returns after mouse leave`);
 }
 // Selected mode icon is a horizontal drag handle; motion uses translate3d only.
 assert.equal(await page.locator('#mode-1 .circle').evaluate(el=>getComputedStyle(el).cursor),'grab');
 assert.equal(await page.locator('#mode-1 .circle').evaluate(el=>getComputedStyle(el).touchAction),'none');
 await page.focus('#home-page');await page.keyboard.press('Tab');
 assert.equal(await page.evaluate(()=>document.activeElement.id),'mode-0');
 assert.notEqual(await page.locator('#mode-0').evaluate(el=>getComputedStyle(el).outlineStyle),'none','focus-visible outline stays for keyboard');
 await page.evaluate(()=>document.activeElement.blur());
 await take();
 const gridBox=await page.locator('#grid').boundingBox();
 const from=await center('#mode-1 .circle'),to=await center('#mode-0 .circle');
 await page.mouse.move(from.x,from.y);await page.mouse.down();
 for(let i=1;i<=6;i++)await page.mouse.move(from.x+(to.x-from.x)*i/6,from.y);
 await page.waitForTimeout(140);
 const held=await page.locator('#mode-1 .circle').evaluate(el=>({transform:el.style.transform,cursor:getComputedStyle(el).cursor}));
 assert.match(held.transform,/^translate3d\(/);
 assert.equal(held.cursor,'grabbing');
 assert.deepEqual(await take(),[],'No apply while the circle is held');
 assert.equal(await page.locator('#mode-1').evaluate(el=>el.classList.contains('on')),true,'Selection does not change while dragging');
 const heldBox=await page.locator('#mode-1 .circle').boundingBox();
 assert(heldBox.x>=gridBox.x-.5&&heldBox.x+heldBox.width<=gridBox.x+gridBox.width+.5,'Dragged circle stays inside the grid');
 await page.mouse.up();
 assert.deepEqual(await take(),[{cmd:'applyProfile',key:'0'}],'Drop selects nearest mode once');
 await page.waitForTimeout(320);
 assert.equal(await page.locator('#mode-0 .circle').evaluate(el=>el.style.transform),'');
 assert.equal(await page.locator('#mode-1 .circle').evaluate(el=>el.style.transform),'');
 assert.equal(await page.locator('#mode-0').evaluate(el=>el.classList.contains('on')),true);
 await host({busy:false,busyKey:null,activeKey:'0'});
 const still=await center('#mode-0 .circle');
 await page.mouse.move(still.x,still.y);await page.mouse.down();await page.mouse.up();
 await page.waitForTimeout(240);
 assert.deepEqual(await take(),[],'Handle click without drag sends nothing');
 assert.equal(await page.locator('#mode-0 .circle').evaluate(el=>el.style.transform),'');
 await page.mouse.move(still.x,still.y);await page.mouse.down();
 await page.mouse.move(still.x+600,still.y,{steps:4});await page.waitForTimeout(180);
 const edge=await page.locator('#mode-0 .circle').boundingBox();
 assert(edge.x+edge.width<=gridBox.x+gridBox.width+.5,'Drag is clamped to the grid edge');
 await page.mouse.up();
 assert.deepEqual(await take(),[{cmd:'applyProfile',key:'1'}]);
 await page.waitForTimeout(320);
 assert.equal(await page.locator('#mode-1 .circle').evaluate(el=>el.style.transform),'');
 await host({busy:false,busyKey:null,activeKey:'1'});
 await page.locator('#mode-3').click({position:{x:70,y:30}});
 assert.deepEqual(await take(),[{cmd:'applyProfile',key:'3'}]);
 assert.match(await page.locator('#mode-3 .circle').evaluate(el=>el.style.transform),/^translate3d\(/,'Switch animates from the old circle');
 await page.waitForTimeout(300);
 assert.equal(await page.locator('#mode-3 .circle').evaluate(el=>el.style.transform),'');
 await host({busy:false,busyKey:null,activeKey:'3'});
 await page.emulateMedia({reducedMotion:'reduce'});
 await page.locator('#mode-2').click({position:{x:70,y:30}});
 assert.deepEqual(await take(),[{cmd:'applyProfile',key:'2'}]);
 assert.equal(await page.locator('#mode-2 .circle').evaluate(el=>el.style.transform),'','Reduced motion switches instantly');
 await page.emulateMedia({reducedMotion:'no-preference'});
 await host({busy:false,busyKey:null,activeKey:'2'});
 await take();
 for(const widgetStyle of ['wallpaper-glass','windows11']){
  await host({widgetStyle,widgetEnabled:true,scriptExists:false});
  assert.equal(await page.locator('body').evaluate(el=>el.classList.contains('windows11')),widgetStyle==='windows11',`body.windows11 tracks widgetStyle ${widgetStyle}`);
  const stylePalette=await page.evaluate(()=>{
   const s=sel=>{const c=getComputedStyle(document.querySelector(sel));return {bg:c.backgroundColor,img:c.backgroundImage,bf:c.backdropFilter}};
   return {home:s('#home-page'),hero:s('.hero'),quick:s('.quick'),procs:s('.procs'),modeOff:s('#mode-0')};
  });
  assert(opaque(stylePalette.home.bg),`${widgetStyle}: menu background stays opaque`);
  for(const [name,st] of Object.entries(stylePalette)){
   assert.equal(st.img,'none',`${widgetStyle}: ${name} has no gradient`);
   assert.equal(st.bf,'none',`${widgetStyle}: ${name} has no backdrop-filter`);
  }
  assert.equal(stylePalette.hero.bg,'rgb(31, 31, 31)',`${widgetStyle}: hero stays on card #1f1f1f`);
  assert.equal(stylePalette.quick.bg,'rgb(31, 31, 31)',`${widgetStyle}: quick actions stay on card #1f1f1f`);
  assert.equal(stylePalette.procs.bg,'rgb(31, 31, 31)',`${widgetStyle}: processes stay on card #1f1f1f`);
  assert.equal(stylePalette.modeOff.bg,'rgb(31, 31, 31)',`${widgetStyle}: inactive mode stays on card #1f1f1f`);
  await page.hover('#restore');
  assert(await page.evaluate(()=>{
   const row=document.querySelector('#restore').getBoundingClientRect(),groupEl=document.querySelector('.quick'),group=groupEl.getBoundingClientRect();
   const radius=getComputedStyle(document.querySelector('#restore')).borderBottomLeftRadius;
   const radiusR=getComputedStyle(document.querySelector('#restore')).borderBottomRightRadius;
   return parseFloat(radius)>0&&radius===getComputedStyle(groupEl).borderBottomLeftRadius&&radiusR===getComputedStyle(groupEl).borderBottomRightRadius&&
    group.bottom-row.bottom<=parseFloat(getComputedStyle(groupEl).borderBottomWidth)+.01&&
    [row.left+.25,row.right-.25].every(x=>!document.elementFromPoint(x,row.bottom-.25)?.closest('#restore'));
  }), 'The hover must follow both bottom corners, with no empty strip');
  await page.waitForTimeout(160);const on=await background('#sw-widget');
  await page.hover('#sw-widget');await page.waitForTimeout(160);
  assert.equal(await background('#sw-widget'),on);
  await page.click('#sw-widget');await take();
  await host({widgetEnabled:false});
  for(const key of ['0','1','2','3','r','к']){
   await page.focus('#sw-widget');
   if(key==='к')await page.dispatchEvent('#sw-widget','keydown',{key});else await page.keyboard.press(key);
   assert.deepEqual(await take(),[{cmd:'applyProfile',key:/\d/.test(key)?key:'R'}]);
   await page.keyboard.press('3');assert.deepEqual(await take(),[{cmd:'applyProfile',key:'3'}],'Can retarget profile while busy');
   await host({busy:false,busyKey:null});
  }
  await host({previewOnly:true});await page.keyboard.press('1');assert.deepEqual(await take(),[]);
  await host({previewOnly:false});await page.keyboard.press('Control+1');assert.deepEqual(await take(),[]);
  const restoreBefore=await page.locator('#restore').boundingBox();
  await fail();
  const exitAfter=await page.locator('#exit-main').boundingBox();
  assert(exitAfter.y>=restoreBefore.y+restoreBefore.height,'An error must not move Exit under a restore click');
  assert.equal(await page.locator('#toast').isVisible(),true);
  for(const id of ['nav-settings','exit-main','connect-main','restore','mode-1','toast-close']){
   assert(await page.locator('#'+id).evaluate(el=>{
    const r=el.getBoundingClientRect();
    return r.top>=0&&r.bottom<=innerHeight&&el.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2));
   }),`${widgetStyle} ${id} covered by error`);
  }
  await page.click('#connect-main');
  assert.deepEqual(await take(),[{cmd:'openSettings',tab:'engine'}]);
  await page.keyboard.press('Escape');assert.equal(await page.locator('#toast').isVisible(),false);
  await fail();await page.click('#mode-3');await host({busy:false,activeKey:'3'});
  assert.equal(await page.locator('#toast').isVisible(),false,'Retry replaced stale error');
  await fail();await host({profileError:true});assert(await page.locator('#toast').isVisible());
  await host({profileError:false});assert(await page.locator('#toast').isHidden(),'Successful command outside menu');
  // MenuBounds can choose a narrow side gap. Include the compact alert layout.
  for(const width of [280,300,320,336,344]){
   await page.setViewportSize({width,height:225});
   for(const bad of [false,true]){
    if(bad)await fail();
    assert(await page.evaluate(()=>{
     const home=document.getElementById('home-page');
     return home.scrollWidth<=home.clientWidth&&Array.from(document.querySelectorAll('.mode')).every(button=>{
      const r=button.getBoundingClientRect();
      return button.scrollWidth<=button.clientWidth&&Array.from(button.querySelectorAll('strong,small')).every(label=>{
       const t=label.getBoundingClientRect();
       return t.left>=r.left&&t.right<=r.right&&t.top>=r.top&&t.bottom<=r.bottom;
      });
     });
    }),`${widgetStyle} mode label outside ${width}px tile layout, alert: ${bad}`);
    if(bad)await page.keyboard.press('Escape');
   }
  }
  await page.setViewportSize({width:360,height:215});
  await page.click('#exit-main');assert.equal((await take()).at(-1).cmd,'exitApp');
  assert(await page.locator('#home-page').evaluate(el=>el.clientHeight===innerHeight&&el.scrollTop>0&&el.scrollWidth<=el.clientWidth));
  await page.setViewportSize({width:380,height:760});
 }
 // v7 visual contract: solid opaque surfaces, neutral tokens, one accent, stroke SVG icons, tabular/mono numbers, pinned footer.
 await host({widgetStyle:'wallpaper-glass',widgetEnabled:true,scriptExists:true,previewOnly:false,busy:false,busyKey:null,activeKey:'1',menuTint:'neutral',profileError:false,monitor:sample});
 await page.mouse.move(2,2);await settle();
 const surface=sel=>page.locator(sel).first().evaluate(el=>{const s=getComputedStyle(el);return {bg:s.backgroundColor,img:s.backgroundImage,bf:s.backdropFilter}});
 const homeSurface=await surface('#home-page');
 assert.equal(homeSurface.bg,'rgb(23, 23, 23)','Neutral menu background is #171717');
 assert(opaque(homeSurface.bg),'Menu background is fully opaque');
 assert.equal(homeSurface.bf,'none','Menu background has no backdrop-filter');
 assert.equal(homeSurface.img,'none','Menu background has no gradient');
 const gradientAudit=await page.evaluate(()=>{
  const out={};
  for(const sel of ['.hero','.card','.mode','.procs','.quick','.stat']){
   let els=[...document.querySelectorAll(sel)];
   if(!els.length&&sel==='.card'){const probe=document.createElement('div');probe.className='card';document.getElementById('home-page').appendChild(probe);els=[probe]}
   out[sel]=els.map(el=>getComputedStyle(el).backgroundImage);
   if(sel==='.card'&&els[0]?.parentElement===document.getElementById('home-page'))els[0].remove();
  }
  return out;
 });
 for(const [sel,vals] of Object.entries(gradientAudit)){
  assert(vals.length>0,`${sel} exists for the no-gradient check`);
  assert(vals.every(v=>v==='none'),`${sel} must not use gradients: ${vals.join('|')}`);
 }
 const cardTokens=await page.evaluate(()=>{
  const pick=(sel,props)=>{const s=getComputedStyle(document.querySelector(sel));const o={};for(const p of props)o[p]=s[p];return o};
  const props=['backgroundColor','backgroundImage','borderTopWidth','borderTopStyle','borderTopColor','borderTopLeftRadius','backdropFilter'];
  return {hero:pick('.hero',props),procs:pick('.procs',props),quick:pick('.quick',props),stat:pick('.stat',props),modeOff:pick('#mode-0',props),modeOn:pick('#mode-1',props)};
 });
 for(const k of ['hero','procs','quick','stat','modeOff']){
  assert.equal(cardTokens[k].backgroundColor,'rgb(31, 31, 31)',`${k} uses card #1f1f1f`);
  assert.equal(cardTokens[k].borderTopWidth,'1px',`${k} hairline width`);
  assert.equal(cardTokens[k].borderTopStyle,'solid',`${k} hairline style`);
  assert.equal(cardTokens[k].borderTopColor,'rgba(255, 255, 255, 0.07)',`${k} hairline colour`);
  assert.equal(cardTokens[k].backgroundImage,'none',`${k} has no gradient`);
  assert.equal(cardTokens[k].backdropFilter,'none',`${k} has no backdrop-filter`);
 }
 assert.equal(cardTokens.hero.borderTopLeftRadius,'16px','Hero radius 16px');
 assert.equal(cardTokens.modeOff.borderTopLeftRadius,'12px','Mode radius 12px');
 assert.equal(cardTokens.quick.borderTopLeftRadius,'14px','Quick radius 14px');
 assert.equal(cardTokens.modeOn.backgroundColor,'rgb(39, 39, 39)','Active mode sits on card-2');
 assert.equal(cardTokens.modeOn.borderTopColor,'rgba(110, 168, 255, 0.4)','Active mode keeps the accent hairline');
 const accent=await page.evaluate(()=>{
  const s=sel=>getComputedStyle(document.querySelector(sel));
  return {onCircle:s('#mode-1 .circle').backgroundColor,offCircle:s('#mode-0 .circle').backgroundColor,sparkStroke:s('#spark-line').stroke,sparkFill:s('#spark-line').fill};
 });
 assert.equal(accent.onCircle,'rgb(110, 168, 255)','Active mode icon is the single accent');
 assert.notEqual(accent.offCircle,'rgb(110, 168, 255)','Inactive mode icon is not accent');
 assert.equal(accent.sparkStroke,'rgb(110, 168, 255)','Sparkline stroke is the single accent');
 assert.equal(accent.sparkFill,'none','Sparkline is a stroke path, not a fill');
 const iconAudit=await page.evaluate(()=>{
  const svg=sel=>document.querySelectorAll(sel+' svg').length;
  const row=document.getElementById('sw-widget').closest('.row');
  return {
   navSettings:svg('#nav-settings'),exitMain:svg('#exit-main'),restore:svg('#restore'),
   swWidgetRow:row?row.querySelectorAll('svg').length:0,
   modeCircles:Array.from(document.querySelectorAll('.mode .circle')).map(c=>c.querySelectorAll('svg').length),
   viewBoxes:Array.from(document.querySelectorAll('#nav-settings svg,#exit-main svg,#restore svg,.mode .circle svg,.quick .row svg')).map(s=>s.getAttribute('viewBox')),
  };
 });
 assert(iconAudit.navSettings>=1,'#nav-settings has a nested stroke SVG icon');
 assert(iconAudit.exitMain>=1,'#exit-main has a nested stroke SVG icon');
 assert(iconAudit.restore>=1,'#restore has a nested stroke SVG icon');
 assert(iconAudit.swWidgetRow>=1,'The widget quick row (with #sw-widget) has a nested stroke SVG icon');
 assert.equal(iconAudit.modeCircles.length,4,'Four mode tiles');
 assert(iconAudit.modeCircles.every(n=>n>=1),'Every mode circle has a nested stroke SVG icon');
 assert(iconAudit.viewBoxes.length>0&&iconAudit.viewBoxes.every(v=>v==='0 0 20 20'),'Icons use the 20x20 SVG grid');
 const buttonTexts=await page.evaluate(()=>Array.from(document.querySelectorAll('button')).map(b=>({id:b.id||b.className||'button',text:b.innerText})));
 const emoji=/\p{Extended_Pictographic}|\uFE0F/u;
 const allowedText=/^[\p{L}\p{N}\s.,…·—–\-:;!?()«»"'%+×°\/✕]*$/u;
 for(const {id,text} of buttonTexts){
  assert(!emoji.test(text),`${id}: button text must not contain emoji (${JSON.stringify(text)})`);
  assert(allowedText.test(text),`${id}: button text has unexpected symbols (${JSON.stringify(text)})`);
 }
 const typography=await page.evaluate(()=>{
  const s=sel=>getComputedStyle(document.querySelector(sel));
  return {wattsVariant:s('#m-watts').fontVariantNumeric,procVal:s('.proc-val').fontFamily,procMem:s('.proc-mem').fontFamily,mem:s('#m-mem').fontFamily};
 });
 assert.match(typography.wattsVariant,/tabular-nums/,'#m-watts uses tabular numerals');
 assert.match(typography.procVal,/Mono|Consolas/i,'.proc-val uses the monospace stack');
 assert.match(typography.procMem,/Mono|Consolas/i,'.proc-mem uses the monospace stack');
 assert.match(typography.mem,/Mono|Consolas/i,'#m-mem uses the monospace stack');
 const footer=await page.evaluate(()=>{
  const r=id=>document.getElementById(id).getBoundingClientRect();
  const h=document.getElementById('home-page').getBoundingClientRect(),nav=r('nav-settings'),exit=r('exit-main'),restore=r('restore');
  return {homeBottom:h.bottom,navTop:nav.top,navBottom:nav.bottom,exit:exit.toJSON(),restore:restore.toJSON()};
 });
 assert(footer.homeBottom-footer.navBottom>=0&&footer.homeBottom-footer.navBottom<=12,`Footer is pinned to the bottom of #home-page (gap ${footer.homeBottom-footer.navBottom}px)`);
 assert(footer.navTop>=0&&footer.navBottom<=760,'Footer stays inside the viewport');
 assert(footer.exit.top>=footer.restore.bottom-.5||footer.exit.left>=footer.restore.right-.5,'#exit-main sits below/right of #restore');
 assert(!(footer.exit.left<footer.restore.right&&footer.exit.right>footer.restore.left&&footer.exit.top<footer.restore.bottom&&footer.exit.bottom>footer.restore.top),'#exit-main never overlaps #restore');
 const homeFit=()=>page.evaluate(()=>{const el=document.getElementById('home-page');return {client:el.clientHeight,scroll:el.scrollHeight,clientW:el.clientWidth,scrollW:el.scrollWidth}});
 let fit=await homeFit();
 assert(fit.scroll<=fit.client&&fit.scrollW<=fit.clientW,`380x760 home fits with 5 processes: ${JSON.stringify(fit)}`);
 assert.equal(await page.locator('#script-warn').isHidden(),true);
 await host({scriptExists:false});
 assert.equal(await page.locator('#script-warn').isVisible(),true,'#script-warn is visible when scriptExists is false');
 fit=await homeFit();
 assert(fit.scroll<=fit.client&&fit.scrollW<=fit.clientW,`380x760 home fits with #script-warn: ${JSON.stringify(fit)}`);
 await host({previewOnly:true,scriptExists:true});
 assert.equal(await page.locator('#preview-note').isVisible(),true);
 fit=await homeFit();
 assert(fit.scroll<=fit.client&&fit.scrollW<=fit.clientW,`380x760 home fits in preview: ${JSON.stringify(fit)}`);
 await host({previewOnly:false,scriptExists:false});
 await fail();
 assert.equal(await page.locator('#toast').isVisible(),true);
 fit=await homeFit();
 assert(fit.scroll<=fit.client&&fit.scrollW<=fit.clientW,`380x760 home fits with the profile error: ${JSON.stringify(fit)}`);
 const errControls=await page.evaluate(()=>['nav-settings','exit-main','connect-main','restore','mode-1','toast-close'].map(id=>{
  const el=document.getElementById(id),r=el.getBoundingClientRect();
  return {id,inView:r.top>=0&&r.bottom<=innerHeight,hit:el.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2))};
 }));
 for(const c of errControls)assert(c.inView&&c.hit,`${c.id} stays inside the viewport and clickable with the profile error`);
 await page.keyboard.press('Escape');
 assert.equal(await page.locator('#toast').isVisible(),false);
 await host({scriptExists:true});

 await host({widgetStyle:'wallpaper-glass',widgetEnabled:true,widgetLabel:true,smartTransparency:true,pauseWidgetUnderLoad:true,menuTint:'neutral'});
 await page.setViewportSize({width:640,height:780});
 await page.evaluate(()=>{navigate('settings');window.messages=[]});
 assert.deepEqual(await page.evaluate(()=>messages),[]);
 await settle();
 const settingsSurface=await surface('#settings-page');
 assert.equal(settingsSurface.bg,'rgb(23, 23, 23)','Neutral settings background is #171717');
 assert(opaque(settingsSurface.bg),'Settings background is fully opaque');
 assert.equal(settingsSurface.bf,'none','Settings background has no backdrop-filter');
 assert.equal(settingsSurface.img,'none','Settings background has no gradient');
 const settingsTokens=await page.evaluate(()=>{
  const pick=(sel,props)=>{const el=document.querySelector(sel),s=getComputedStyle(el),o={};for(const p of props)o[p]=s[p];o.rectH=el.getBoundingClientRect().height;return o};
  const props=['backgroundColor','backgroundImage','backdropFilter','borderTopWidth','borderTopStyle','borderTopColor','borderTopLeftRadius','height'];
  return {titlebar:pick('.titlebar',props),group:pick('.group',props),switchOn:pick('.switch[aria-checked="true"]',props)};
 });
 assert.equal(settingsTokens.titlebar.rectH,48,'Settings titlebar is 48px tall');
 assert.equal(settingsTokens.titlebar.height,'48px','Settings titlebar computed height is 48px');
 assert.equal(settingsTokens.group.borderTopLeftRadius,'14px','Settings group radius is 14px');
 assert.equal(settingsTokens.group.backgroundColor,'rgb(31, 31, 31)','Settings group uses card #1f1f1f');
 assert.equal(settingsTokens.group.borderTopWidth,'1px');
 assert.equal(settingsTokens.group.borderTopStyle,'solid');
 assert.equal(settingsTokens.group.borderTopColor,'rgba(255, 255, 255, 0.07)');
 assert.equal(settingsTokens.group.backgroundImage,'none');
 assert.equal(settingsTokens.group.backdropFilter,'none');
 assert.equal(settingsTokens.switchOn.backgroundColor,'rgb(110, 168, 255)','Checked switch uses the single accent');
 async function chooseStyle(style){
  await page.locator('#style-trigger').click();
  assert.equal(await page.locator('#style-trigger').getAttribute('aria-expanded'),'true');
  await page.locator(`.style-option[data-value="${style}"]`).click();
  assert.equal(await page.locator('#style-options').isVisible(),false);
 }
 await page.locator('#style-trigger').click();
 await page.screenshot({path:path.join(out,'html-style-picker.png')});
 await page.keyboard.press('Escape');
 assert.equal(await page.locator('#style-options').isVisible(),false);
 assert.equal(await page.locator('#settings-page').isVisible(),true);
 await page.locator('#style-trigger').focus();await page.keyboard.press('ArrowDown');
 await page.keyboard.press('End');await page.keyboard.press('Enter');
 assert.equal((await page.evaluate(()=>messages.at(-1))).widgetStyle,'revera-glass');
 await chooseStyle('windows11');
 assert.equal(await page.locator('body').evaluate(el=>el.classList.contains('windows11')),true);
 assert.equal(await page.locator('#opacity').isDisabled(),true);
 assert.equal(await page.locator('#sw-smart').isDisabled(),true);
 assert.equal(await page.locator('#custom-color').isDisabled(),true);
 assert.equal(await page.locator('#tint-neutral').isDisabled(),true);
 await page.screenshot({path:path.join(out,'html-settings-windows11.png')});
 const winSettings=await page.evaluate(()=>{
  const s=sel=>{const c=getComputedStyle(document.querySelector(sel));return {bg:c.backgroundColor,img:c.backgroundImage,bf:c.backdropFilter}};
  return {page:s('#settings-page'),group:s('.group')};
 });
 assert.equal(winSettings.page.bg,'rgb(23, 23, 23)','Windows 11 style keeps the neutral v7 settings background');
 assert.equal(winSettings.page.img,'none');assert.equal(winSettings.page.bf,'none');
 assert.equal(winSettings.group.bg,'rgb(31, 31, 31)','Windows 11 style keeps the v7 card token');
 await page.evaluate(()=>navigate('home'));
 await page.setViewportSize({width:380,height:760});
 await settle();
 const fluentHeight=await page.locator('#home-page').evaluate(el=>({client:el.clientHeight,scroll:el.scrollHeight}));
 assert(fluentHeight.scroll<=fluentHeight.client,JSON.stringify(fluentHeight));
 assert.equal(await page.locator('body').evaluate(el=>el.classList.contains('windows11')),true,'body.windows11 stays for WindowsCapture');
 const winHome=await page.evaluate(()=>{
  const s=sel=>{const el=document.querySelector(sel),c=getComputedStyle(el);return {bg:c.backgroundColor,img:c.backgroundImage,bf:c.backdropFilter}};
  return {home:s('#home-page'),hero:s('.hero'),quick:s('.quick'),procs:s('.procs'),modeOff:s('#mode-0'),modeOnCircle:s('#mode-1 .circle')};
 });
 assert.equal(winHome.home.bg,'rgb(23, 23, 23)','Windows 11 style keeps the neutral v7 menu background');
 assert.equal(winHome.home.img,'none');assert.equal(winHome.home.bf,'none');
 assert.equal(winHome.hero.bg,'rgb(31, 31, 31)','Windows 11 style keeps the v7 hero card');
 assert.equal(winHome.hero.img,'none');assert.equal(winHome.hero.bf,'none');
 assert.equal(winHome.quick.bg,'rgb(31, 31, 31)');
 assert.equal(winHome.procs.bg,'rgb(31, 31, 31)');
 assert.equal(winHome.modeOff.bg,'rgb(31, 31, 31)');
 assert.equal(winHome.modeOnCircle.bg,'rgb(110, 168, 255)','Windows 11 style keeps the accent mode icon');
 await page.screenshot({path:path.join(out,'html-main-windows11.png')});
 await page.evaluate(()=>navigate('settings'));
 await page.setViewportSize({width:640,height:780});
 await chooseStyle('black');
 assert.equal(await page.locator('body').evaluate(el=>el.classList.contains('windows11')),false);
 assert.equal(await page.locator('#custom-color').isDisabled(),true);
 assert.equal(await page.locator('#tint-neutral').isDisabled(),false,'Menu tint is independent');
 assert.deepEqual(await page.evaluate(()=>messages.at(-1)),{cmd:'setAppearance',widgetStyle:'black'});
 assert.equal(await page.locator('#sw-smart').isDisabled(),true);
 assert.equal(await page.locator('#opacity').isDisabled(),false);
 await chooseStyle('wallpaper-glass');
 await page.locator('#sw-smart').click();
 assert.equal(await page.locator('#opacity').isDisabled(),false);
 await page.locator('#opacity').fill('75');await page.locator('#opacity').dispatchEvent('change');
 assert.equal((await page.evaluate(()=>messages.at(-1))).widgetOpacity,25);
 await chooseStyle('buttons');
 assert.equal(await page.locator('#opacity').isDisabled(),true);
 await chooseStyle('clear-glass');
 assert.equal(await page.locator('#sw-smart').isDisabled(),true);
 for(const style of ['clear-glass','revera-glass','black','windows11','black-tint','buttons','frost','wallpaper-glass']){
  await chooseStyle(style);
  const disabled=['black','clear-glass','revera-glass','windows11'].includes(style);
  for(const sel of ['#custom-color','#color-neutral','#wallpaper-color-1'])assert.equal(await page.locator(sel).isDisabled(),disabled,style);
  assert.equal(await page.locator('#tint-wallpaper').isDisabled(),style==='windows11'||style==='revera-glass');
  assert.equal(await page.locator('body').evaluate(el=>el.classList.contains('windows11')),style==='windows11',`body.windows11 only for windows11 (${style})`);
  assert.equal(await page.locator('body').evaluate(el=>el.classList.contains('revera-glass')),style==='revera-glass',`body.revera-glass only for revera-glass (${style})`);
  const styleSettings=await page.evaluate(()=>{
   const s=sel=>{const c=getComputedStyle(document.querySelector(sel));return {bg:c.backgroundColor,img:c.backgroundImage,bf:c.backdropFilter}};
   return {page:s('#settings-page'),group:s('.group')};
  });
  assert.equal(styleSettings.page.bg,'rgb(23, 23, 23)',`Settings keep the neutral v7 surface for ${style}`);
  assert.equal(styleSettings.page.img,'none');assert.equal(styleSettings.page.bf,'none');
  assert.equal(styleSettings.group.bg,'rgb(31, 31, 31)',`Settings group keeps card #1f1f1f for ${style}`);
  assert.equal(styleSettings.group.img,'none');
 }
 const swatch=await background('#wallpaper-color-2');
 await page.hover('#wallpaper-color-2');await page.waitForTimeout(160);
 assert.equal(await background('#wallpaper-color-2'),swatch);
 await page.locator('#scale-120').click();
 assert.deepEqual(await page.evaluate(()=>messages.at(-1)),{cmd:'setAppearance',widgetScale:120});
 await page.locator('#widget-corner').selectOption('top-right');
 assert.deepEqual(await page.evaluate(()=>messages.at(-1)),{cmd:'setAppearance',widgetCorner:'top-right'});
 assert.equal(await page.locator('#sw-locked').isDisabled(),true);
 await page.locator('#widget-corner').selectOption('free');
 assert.equal(await page.locator('#sw-locked').isDisabled(),false);
 await page.locator('#sw-label').click();await page.locator('#sw-locked').click();
 await page.locator('#wallpaper-color-2').click();
 assert.deepEqual(await page.evaluate(()=>messages.at(-1)),{cmd:'setAppearance',wallpaperColor:true,customColor:'#848b99'});
 await page.locator('#tint-neutral').click();
 const neutral=await page.locator('#settings-page').evaluate(el=>getComputedStyle(el).backgroundColor);
 await page.locator('#tint-wallpaper').click();
 const tinted=await page.locator('#settings-page').evaluate(el=>getComputedStyle(el).backgroundColor);
 assert.notEqual(neutral,tinted,'Wallpaper tone must actually change the surface, not only the selected segment');
 await page.evaluate(()=>__host({type:'state',wallpaperColors:['#90a424','#66841a','#c2bb26','#374b19']}));
 const changed=await page.locator('#settings-page').evaluate(el=>getComputedStyle(el).backgroundColor);
 assert.notEqual(tinted,changed,'New wallpaper palette must change the material');
 await page.locator('#click-left').click();
 await page.locator('#sw-pause').click();
 assert.deepEqual(await page.evaluate(()=>messages.at(-1)),{cmd:'setAppearance',pauseWidgetUnderLoad:false});
 await page.locator('#sw-pause').click();
 // Settings footer and window chrome keep their bridge commands.
 await take();
 await page.locator('#reset-widget-pos').click();
 assert.deepEqual(await take(),[{cmd:'resetWidgetPos'}]);
 await page.locator('#exit-settings').click();
 assert.deepEqual(await take(),[{cmd:'exitApp'}]);
 await page.locator('#nav-home').click();
 assert.deepEqual(await take(),[{cmd:'openMain'}]);
 await page.locator('#close-settings').click();
 assert.deepEqual(await take(),[{cmd:'closeToTray'}]);
 await page.locator('#bar').click({position:{x:320,y:24}});
 assert.deepEqual(await take(),[{cmd:'dragStart'}]);
 // Embedded engine: no RyzenAdj folder dependency, full modeSchema editor.
 assert.equal(await page.locator('#inp-path').count(),0,'Legacy RyzenAdj path editor must be gone');
 assert.equal(await page.locator('#browse-folder').count(),0);
 assert.match(await page.innerText('#engine-panel'),/RyzenAdj встроен в приложение/);
 assert.equal(await page.innerText('#engine-status'),'Встроен');
 await host({modeSchema:null,modeConfig:null});
 assert.match(await page.innerText('#engine-params'),/Схема параметров движка пока недоступна/);
 assert.equal(await page.locator('#engine-tools').isHidden(),true);
 const schema=[
  {path:'temperatureC',label:'Температура',unit:'°C',min:45,max:95,step:1,group:'Температурный профиль',type:'number'},
  {path:'cpuMaxPercent',label:'Максимум CPU',unit:'%',min:0,max:100,step:5,group:'Температурный профиль',type:'number'},
  {path:'boostMode',label:'Boost',min:0,max:3,step:1,group:'Температурный профиль',type:'number'},
  {path:'autonomy.dc.cpuMax',label:'CPU max (DC)',unit:'%',min:5,max:100,step:1,group:'Автономия',type:'number'},
  {path:'autonomy.limits.stapmMw',label:'STAPM',unit:'мВт',min:5000,max:35000,step:500,group:'Автономия',type:'number'},
  {path:'autonomy.flags.gpuPrefs',label:'GPU prefs',group:'Автономия',type:'bool'},
  {path:'autonomy.flags.quiet',label:'Lenovo Quiet',group:'Автономия',type:'bool'},
  {path:'autonomy.hwinfo.interval',label:'Интервал HWiNFO',unit:'мс',min:1000,max:60000,step:1000,group:'Мониторинг',type:'number'},
  {path:'autonomy.policy',label:'Схема питания',group:'Мониторинг',type:'select',options:[{value:'balanced',label:'Сбалансированная'},{value:'power',label:'Высокая производительность'}]},
  {path:'note',label:'Комментарий',group:'Мониторинг',type:'string'},
  {path:'modes.2.StapmLimitMw',label:'Лимит STAPM (Баланс)',unit:'мВт',min:0,max:120000,step:500,group:'Мониторинг',type:'number'}
 ];
 const modeConfig={temperatureC:75,cpuMaxPercent:100,boostMode:2,autonomy:{dc:{cpuMax:80},limits:{stapmMw:15000},flags:{gpuPrefs:true,quiet:false},hwinfo:{interval:10000},policy:'balanced'},note:'ok',modes:{'2':{StapmLimitMw:null}}};
 await host({modeSchema:schema,modeConfig});
 assert.equal(await page.locator('#engine-tools').isVisible(),true);
 assert.equal(await page.locator('.mgroup').count(),3);
 assert.deepEqual(await page.locator('.mgroup-title').allTextContents(),['Температурный профиль','Автономия','Мониторинг']);
 assert.equal(await page.locator('#engine-count').innerText(),'11 параметров');
 const tempRow=page.locator('.mrow[data-path="temperatureC"]');
 assert.equal(await tempRow.locator('.mlabel-text').innerText(),'Температура');
 assert.equal(await tempRow.locator('.mpath').innerText(),'temperatureC');
 assert.equal(await tempRow.locator('input[type=range]').inputValue(),'75');
 assert.equal(await tempRow.locator('input[type=range]').getAttribute('min'),'45');
 assert.equal(await tempRow.locator('input[type=range]').getAttribute('max'),'95');
 assert.equal(await tempRow.locator('input[type=range]').getAttribute('step'),'1');
 assert.equal(await tempRow.locator('.munit').innerText(),'°C');
 assert.equal(await tempRow.locator('input[type=number]').inputValue(),'75');
 assert.equal(await page.locator('.mrow[data-path="autonomy.limits.stapmMw"] input[type=number]').inputValue(),'15000');
 assert.equal(await page.locator('.mrow[data-path="autonomy.dc.cpuMax"] input[type=range]').getAttribute('min'),'5');
 await take();
 // Slider commits once on change with a numeric value.
 await tempRow.locator('input[type=range]').fill('85');
 assert.deepEqual(await take(),[{cmd:'setModeConfig',path:'temperatureC',value:85}]);
 // Number field clamps to max and rounds to step.
 const boostRow=page.locator('.mrow[data-path="boostMode"]');
 await boostRow.locator('input[type=number]').fill('9');
 await boostRow.locator('input[type=number]').press('Enter');
 assert.deepEqual(await take(),[{cmd:'setModeConfig',path:'boostMode',value:3}]);
 assert.equal(await boostRow.locator('input[type=number]').inputValue(),'3');
 assert.equal(await boostRow.locator('input[type=range]').inputValue(),'3');
 await tempRow.locator('input[type=number]').fill('85.4');
 await tempRow.locator('input[type=number]').press('Enter');
 assert.deepEqual(await take(),[{cmd:'setModeConfig',path:'temperatureC',value:85}]);
 // Booleans and selects send typed values.
 const quietRow=page.locator('.mrow[data-path="autonomy.flags.quiet"]');
 assert.equal(await quietRow.locator('.switch').getAttribute('aria-checked'),'false');
 await quietRow.locator('.switch').click();
 assert.equal(await quietRow.locator('.switch').getAttribute('aria-checked'),'true');
 assert.deepEqual(await take(),[{cmd:'setModeConfig',path:'autonomy.flags.quiet',value:true}]);
 const policyRow=page.locator('.mrow[data-path="autonomy.policy"]');
 assert.equal(await policyRow.locator('select option').count(),2);
 await policyRow.locator('select').selectOption('power');
 assert.deepEqual(await take(),[{cmd:'setModeConfig',path:'autonomy.policy',value:'power'}]);
 const noteRow=page.locator('.mrow[data-path="note"]');
 await noteRow.locator('input[type=text]').fill('night');
 await noteRow.locator('input[type=text]').press('Enter');
 assert.deepEqual(await take(),[{cmd:'setModeConfig',path:'note',value:'night'}]);
 // Late state must not overwrite a field the user is editing, but updates idle rows.
 await host({modeConfig:{...modeConfig,temperatureC:85,boostMode:3}});
 assert.equal(await tempRow.locator('input[type=range]').inputValue(),'85');
 await boostRow.locator('input[type=number]').focus();
 await boostRow.locator('input[type=number]').fill('1');
 await host({modeConfig:{...modeConfig,temperatureC:70,boostMode:0}});
 assert.equal(await tempRow.locator('input[type=range]').inputValue(),'70','Idle row follows host state');
 assert.equal(await boostRow.locator('input[type=number]').inputValue(),'1','Focused row keeps the draft');
 await boostRow.locator('input[type=number]').press('Tab');
 assert.deepEqual(await take(),[{cmd:'setModeConfig',path:'boostMode',value:1}],'Draft commits on blur');
 // Search, empty state and clear.
 await page.fill('#engine-search','stapm');
 assert.equal(await page.locator('.mrow:visible').count(),2);
 assert.equal(await page.locator('.mgroup:visible').count(),2);
 assert.equal(await page.locator('.mgroup[data-group="Автономия"] .mgroup-count').innerText(),'1 / 4');
 assert.equal(await page.locator('.mgroup[data-group="Мониторинг"] .mgroup-count').innerText(),'1 / 4');
 assert.equal(await page.innerText('#engine-count'),'2 из 11');
 assert.equal(await page.locator('#engine-clear').isVisible(),true);
 await page.fill('#engine-search','zzz');
 assert.equal(await page.locator('.mrow:visible').count(),0);
 assert.equal(await page.innerText('#engine-empty-filter'),'Ничего не найдено');
 await page.locator('#engine-clear').click();
 assert.equal(await page.locator('.mrow:visible').count(),11);
 assert.equal(await page.innerText('#engine-count'),'11 параметров');
 assert.equal(await page.locator('#engine-search').inputValue(),'');
 // Nullable numeric field: empty means auto, clearing commits null; step is relative to min.
 const stapmRow=page.locator('.mrow[data-path="modes.2.StapmLimitMw"]');
 assert.equal(await stapmRow.locator('input[type=number]').inputValue(),'');
 assert.equal(await stapmRow.locator('input[type=number]').getAttribute('placeholder'),'авто');
 await stapmRow.locator('input[type=number]').fill('15250');
 await stapmRow.locator('input[type=number]').press('Tab');
 assert.deepEqual(await take(),[{cmd:'setModeConfig',path:'modes.2.StapmLimitMw',value:15500}],'Step rounds relative to min');
 await stapmRow.locator('input[type=number]').fill('');
 await stapmRow.locator('input[type=number]').press('Tab');
 assert.deepEqual(await take(),[{cmd:'setModeConfig',path:'modes.2.StapmLimitMw',value:null}],'Clearing an optional field sends null');
 assert.equal(await stapmRow.locator('input[type=number]').inputValue(),'');
 // Collapsible group.
 const autoHead=page.locator('.mgroup[data-group="Автономия"] .mgroup-head');
 await autoHead.click();
 assert.equal(await page.locator('.mgroup[data-group="Автономия"] .mgroup-body').isHidden(),true);
 assert.equal(await autoHead.getAttribute('aria-expanded'),'false');
 await autoHead.click();
 assert.equal(await page.locator('.mgroup[data-group="Автономия"] .mgroup-body').isVisible(),true);
 await page.evaluate(()=>{__host({type:'state',widgetStyle:'wallpaper-glass',smartTransparency:true,widgetLabel:true,widgetLocked:false,widgetScale:100,menuTint:'wallpaper',rightClickMenu:true});selectTab('appearance')});
 await page.screenshot({path:path.join(out,'html-settings.png')});
 await page.setViewportSize({width:640,height:780});
 await page.evaluate(()=>selectTab('engine'));
 await page.screenshot({path:path.join(out,'html-settings-engine.png')});
 await page.setViewportSize({width:640,height:500});
 await page.evaluate(()=>selectTab('engine'));
 assert.equal(await page.locator('#engine-panel').evaluate(el=>el.getBoundingClientRect().top<innerHeight),true,'Engine tab scrolls into view');
 await page.screenshot({path:path.join(out,'html-short-settings.png')});
 for(const width of [360,580]){
  await page.setViewportSize({width,height:500});
  const sizes=await page.evaluate(()=>({scroll:document.documentElement.scrollWidth,client:document.documentElement.clientWidth}));
  assert(sizes.scroll<=sizes.client,JSON.stringify(sizes));
  await page.evaluate(()=>selectTab('appearance'));
  await page.locator('#style-trigger').click();
  const picker=await page.locator('#style-options').boundingBox();
  assert(picker.x>=0&&picker.y>=0&&picker.x+picker.width<=width&&picker.y+picker.height<=500,JSON.stringify(picker));
  await page.keyboard.press('Escape');
 }
 await page.setViewportSize({width:640,height:780});
 const finalButtonTexts=await page.evaluate(()=>Array.from(document.querySelectorAll('button')).map(b=>({id:b.id||b.className||'button',text:b.innerText})));
 for(const {id,text} of finalButtonTexts){
  assert(!emoji.test(text),`${id}: button text must not contain emoji (${JSON.stringify(text)})`);
  assert(allowedText.test(text),`${id}: button text has unexpected symbols (${JSON.stringify(text)})`);
 }
 await page.evaluate(()=>__host({type:'toast',detail:'Проверка сообщения',bad:true}));
 await host({profileError:false});
 assert.equal(await page.locator('#toast').isVisible(),true,'Unrelated settings error stays visible');
 assert(await page.evaluate(()=>document.querySelector('#toast').getBoundingClientRect().bottom<=document.querySelector('#settings-scroll').getBoundingClientRect().top));
 await page.locator('#toast-close').click();
 assert.equal(await page.locator('#toast').isVisible(),false);
 assert.deepEqual(errors,[]);
 console.log(`PASS Chromium (${checks} assertions): v7 dark workstation UI (solid opaque surfaces, #171717/#1f1f1f tokens, hairline borders, radii, single #6ea8ff accent, stroke SVG icons, tabular/mono numbers, pinned footer), live dashboard (watts, battery ring/time, APU/CPU/GPU, top-5 processes, honest placeholders), kill process from load list (✕ button, inline Да/Отмена confirm, Escape cancel, killProcess message, blocked «Завершаю…» row across ticks, result toast, immediate list refresh, failure unblocks row), modeSchema editor (groups, sliders, clamping, booleans, selects, search, collapse, host sync), embedded engine panel, mode hover/drag/keyboard/alerts, colour applicability, glass picker, palette + neutral tone, preview, 380x760 home and 640x780 settings with short-screen scrolling.`);
 await browser.close();
})().catch(e=>{console.error(e);process.exit(1)});
