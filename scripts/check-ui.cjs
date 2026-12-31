// Optional headless layout/bridge check: NODE_PATH=<playwright node_modules> node scripts/check-ui.cjs
// Not a replacement for the real Windows/WebView2/desktop-layer capture.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const path=require('node:path');
const fs=require('node:fs');
const {pathToFileURL}=require('node:url');
(async()=>{
 const out=process.env.UI_PROOF_DIR||'/tmp/rtg-ui-proof';fs.mkdirSync(out,{recursive:true});
 const browser=await chromium.launch({headless:true,args:['--no-sandbox']});
 const page=await browser.newPage({viewport:{width:360,height:354},deviceScaleFactor:2});
 const errors=[];page.on('pageerror',e=>errors.push(e.message));
 await page.addInitScript(()=>{window.messages=[];window.chrome={webview:{postMessage:m=>window.messages.push(JSON.parse(m))}}});
 await page.goto(pathToFileURL(path.join(__dirname,'../ui/index.html')).href);
 await page.evaluate(()=>__host({type:'state',scriptExists:true,activeKey:'2',wallpaperColors:['#536078','#344258','#848b99','#30343f']}));
 await page.locator('#mode-1').click();
 assert.deepEqual(await page.evaluate(()=>messages.at(-1)),{cmd:'applyProfile',key:'1'});
 assert.equal(await page.locator('#mode-1').evaluate(el=>el.classList.contains('wait')),true);
 assert.equal(await page.locator('#mode-1 .circle').evaluate(el=>getComputedStyle(el).animationName),'none');
 await page.evaluate(()=>__host({type:'state',busy:false,activeKey:'1'}));
 await page.locator('#nav-settings').click();
 assert.deepEqual(await page.evaluate(()=>messages.at(-1)),{cmd:'openSettings'});
 assert.equal(await page.locator('#home-page').isVisible(),true);
 await page.screenshot({path:path.join(out,'html-main.png')});
 await page.evaluate(()=>__host({type:'state',previewOnly:true,scriptExists:false}));
 assert.equal(await page.locator('#mode-1').isDisabled(),true);
 assert.equal(await page.locator('#preview-note').isVisible(),true);
 await page.screenshot({path:path.join(out,'html-preview.png')});
 await page.evaluate(()=>__host({type:'state',previewOnly:false,scriptExists:false}));
 const size=await page.locator('#home-page').evaluate(el=>({client:el.clientHeight,scroll:el.scrollHeight}));
 assert(size.scroll<=size.client,JSON.stringify(size));

 const background=selector=>page.locator(selector).evaluate(el=>getComputedStyle(el).backgroundColor);
 const host=data=>page.evaluate(m=>__host({type:'state',...m}),data);
 const take=()=>page.evaluate(()=>messages.splice(0));
 const errorDetail='Не найден скрипт: D:\\App\\RyzenAdj\\Ryzen Control Classic\\Ryzen Temp Menu.ps1. Укажите папку RyzenAdj в настройках.';
 const fail=()=>page.evaluate(detail=>__host({type:'toast',detail,bad:true,source:'profile'}),errorDetail);
 // Mode hover must not paint a frame/background; the selected circle is a horizontal drag handle.
 const modeLook=key=>page.evaluate(k=>{
  const b=document.getElementById('mode-'+k),c=b.querySelector('.circle'),s=getComputedStyle(b),t=getComputedStyle(c);
  return [s.backgroundColor,s.outline,s.boxShadow,s.filter,t.backgroundColor,t.backgroundImage,t.outline,t.boxShadow];
 },key);
 await host({busy:false,busyKey:null,activeKey:'1',previewOnly:false,scriptExists:true});
 for(const key of ['0','1']){
  const before=await modeLook(key);
  await page.hover('#mode-'+key);await page.waitForTimeout(160);
  assert.deepEqual(await modeLook(key),before,'Mode hover must not paint a frame or background');
 }
 assert.equal(await page.locator('#mode-1 .circle').evaluate(el=>getComputedStyle(el).cursor),'grab');
 assert.equal(await page.locator('#mode-1 .circle').evaluate(el=>getComputedStyle(el).touchAction),'none');
 await page.focus('#home-page');await page.keyboard.press('Tab');
 assert.equal(await page.evaluate(()=>document.activeElement.id),'mode-0');
 assert.notEqual(await page.locator('#mode-0').evaluate(el=>getComputedStyle(el).outlineStyle),'none','focus-visible outline stays for keyboard');
 await page.evaluate(()=>document.activeElement.blur());
 const center=async sel=>{const b=await page.locator(sel).boundingBox();return{x:b.x+b.width/2,y:b.y+b.height/2}};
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
  await page.hover('#restore');
  assert(await page.evaluate(()=>{
   const row=document.querySelector('#restore').getBoundingClientRect(),group=document.querySelector('.quick').getBoundingClientRect();
   const radius=getComputedStyle(document.querySelector('#restore')).borderBottomLeftRadius;
   return parseFloat(radius)>0&&radius===getComputedStyle(document.querySelector('.quick')).borderBottomLeftRadius&&
    row.bottom===group.bottom && [row.left+.25,row.right-.25].every(x=>!document.elementFromPoint(x,row.bottom-.25)?.closest('#restore'));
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
  assert.deepEqual(await take(),[{cmd:'openSettings',tab:'connection'}]);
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
  await page.setViewportSize({width:360,height:354});
 }
 await host({widgetStyle:'wallpaper-glass',widgetEnabled:true});
 await page.setViewportSize({width:580,height:740});
 await page.evaluate(()=>{navigate('settings');window.messages=[]});
 assert.deepEqual(await page.evaluate(()=>messages),[]);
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
 await page.evaluate(()=>navigate('home'));
 await page.setViewportSize({width:360,height:354});
 const fluentHeight=await page.locator('#home-page').evaluate(el=>({client:el.clientHeight,scroll:el.scrollHeight}));
 assert(fluentHeight.scroll<=fluentHeight.client,JSON.stringify(fluentHeight));
 await page.screenshot({path:path.join(out,'html-main-windows11.png')});
 await page.evaluate(()=>navigate('settings'));
 await page.setViewportSize({width:580,height:740});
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
 assert.notEqual(neutral,tinted,'Wallpaper tone must actually change glass, not only selected segment');
 await page.evaluate(()=>__host({type:'state',wallpaperColors:['#90a424','#66841a','#c2bb26','#374b19']}));
 const changed=await page.locator('#settings-page').evaluate(el=>getComputedStyle(el).backgroundColor);
 assert.notEqual(tinted,changed,'New wallpaper palette must change the material');
 await page.locator('#click-left').click();
 await page.locator('#sw-pause').click();
 assert.deepEqual(await page.evaluate(()=>messages.at(-1)),{cmd:'setAppearance',pauseWidgetUnderLoad:false});
 await page.locator('#sw-pause').click();
 await page.locator('#inp-path').fill('D:\\Apps\\RyzenAdj');
 await page.keyboard.press('Tab');assert.equal(await page.evaluate(()=>document.activeElement.id),'save-path');
 await host({ryzenAdjPath:'D:\\App\\RyzenAdj',scriptExists:true});
 assert.equal(await page.inputValue('#inp-path'),'D:\\Apps\\RyzenAdj');
 assert(!(await page.innerText('#path-hint')).includes('Найден'));
 await page.keyboard.press('Enter');
 assert.deepEqual(await page.evaluate(()=>messages.at(-1)),{cmd:'setRyzenAdjPath',path:'D:\\Apps\\RyzenAdj'});
 await page.fill('#inp-path','E:\\New');
 await host({ryzenAdjPath:'D:\\Apps\\RyzenAdj'}); // Late acknowledgement of the previous edit.
 await page.click('#sw-label');assert.equal(await page.inputValue('#inp-path'),'E:\\New');
 await page.focus('#inp-path');await page.keyboard.press('Enter');
 assert.deepEqual(await page.evaluate(()=>messages.at(-1)),{cmd:'setRyzenAdjPath',path:'E:\\New'});
 await host({ryzenAdjPath:'E:\\New',scriptExists:true});
 assert.match(await page.innerText('#path-hint'),/Найден/);
 await page.fill('#inp-path','C:\\Discard');
 await page.evaluate(()=>__host({type:'folderPicked',path:'E:\\RyzenAdj',scriptExists:true}));
 assert.equal(await page.locator('#inp-path').inputValue(),'E:\\RyzenAdj');
 await page.evaluate(()=>{__host({type:'state',widgetStyle:'wallpaper-glass',smartTransparency:true,widgetLabel:true,widgetLocked:false,widgetScale:100,menuTint:'wallpaper',rightClickMenu:true});selectTab('appearance')});
 await page.screenshot({path:path.join(out,'html-settings.png')});
 await page.setViewportSize({width:580,height:500});
 await page.evaluate(()=>selectTab('connection'));
 await page.locator('#browse-folder').click();
 assert.equal((await page.evaluate(()=>messages.at(-1))).cmd,'browseFolder');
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
 await page.evaluate(()=>__host({type:'toast',detail:'Проверка сообщения',bad:true}));
 await host({profileError:false});
 assert.equal(await page.locator('#toast').isVisible(),true,'Unrelated settings error stays visible');
 assert(await page.evaluate(()=>document.querySelector('#toast').getBoundingClientRect().bottom<=document.querySelector('#settings-scroll').getBoundingClientRect().top));
 await page.locator('#toast-close').click();
 assert.equal(await page.locator('#toast').isVisible(),false);
 assert.deepEqual(errors,[]);
 console.log('PASS Chromium: RC5 hover, keyboard, alerts, path drafts, colour applicability, short-menu scroll, bridge, separate surfaces, seven materials including opt-in Windows 11 and glass restore, custom glass picker mouse/keyboard/Escape/bounds, stationary busy feedback, load preference, transparency inversion/ranges, palette + neutral tone, settings, preview, 360/580px and short-screen scrolling.');
 await browser.close();
})().catch(e=>{console.error(e);process.exit(1)});
