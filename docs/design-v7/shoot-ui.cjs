// Headless proof screenshots for ui/index.html (12 PNGs, no desktop interaction).
// Run: NODE_PATH='C:\Users\mopre\projects\MediaShelf\node_modules' node docs/design-v7/shoot-ui.cjs
// Env: UI_PROOF_DIR (default C:/Users/mopre/.capy/work/v6-design-proof), MENU_W / MENU_H (default 380x760).
'use strict';
const path = require('node:path');
const fs = require('node:fs');
const { pathToFileURL } = require('node:url');

function loadPlaywright() {
  const candidates = ['playwright', 'C:/Users/mopre/projects/MediaShelf/node_modules/playwright'];
  for (const name of candidates) {
    try { return require(name); }
    catch (e) { if (e.code !== 'MODULE_NOT_FOUND') throw e; }
  }
  throw new Error('Playwright не найден. Запуск: NODE_PATH="C:\\Users\\mopre\\projects\\MediaShelf\\node_modules" node docs/design-v7/shoot-ui.cjs');
}
const { chromium } = loadPlaywright();

const REPO = path.resolve(__dirname, '..', '..');
const OUT = process.env.UI_PROOF_DIR || 'C:/Users/mopre/.capy/work/v6-design-proof';
const MENU = { width: +(process.env.MENU_W || 380), height: +(process.env.MENU_H || 760) };
const PAGE_URL = pathToFileURL(path.join(REPO, 'ui', 'index.html')).href;

if (!Number.isFinite(MENU.width) || MENU.width <= 0 || !Number.isFinite(MENU.height) || MENU.height <= 0) {
  console.error(`Некорректный размер меню: MENU_W=${process.env.MENU_W} MENU_H=${process.env.MENU_H}`);
  process.exit(1);
}

const errors = [];
const warnings = [];
const saved = [];
const fail = (scenario, kind, message) => { errors.push({ scenario, kind, message }); };
const warn = (scenario, message) => { warnings.push({ scenario, message }); };
const firstLine = text => String(text || '').split('\n')[0];
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

const WALLPAPER = ['#536078', '#344258', '#848b99', '#30343f'];

const HOME_STATE = {
  scriptExists: true,
  activeKey: '0',
  monitor: null,
  modeSchema: null,
  modeConfig: null,
  widgetEnabled: true,
  widgetStyle: 'wallpaper-glass',
  wallpaperColors: WALLPAPER,
  menuTint: 'wallpaper',
  previewOnly: false,
  busy: false,
  busyKey: null,
};

const PROCESSES = [
  { pid: 1, name: 'chrome', cpuPercent: 12.3, gpuPercent: 4.5, memoryMb: 1520 },
  { pid: 2, name: 'explorer', cpuPercent: 3.2, gpuPercent: 0, memoryMb: 180 },
  { pid: 3, name: 'Ryzen Temp', cpuPercent: 1.1, gpuPercent: 0.4, memoryMb: 64 },
  { pid: 4, name: 'Telegram', cpuPercent: 0.8, gpuPercent: 0.1, memoryMb: 220 },
  { pid: 5, name: 'steam', cpuPercent: 0.4, gpuPercent: 0, memoryMb: 410 },
];

const dischargeMonitor = total => ({
  onAc: false,
  watts: { total, battery: total, apu: 3.6, charge: null },
  battery: { percent: 31, minutesLeft: 92, state: 'discharging' },
  cpu: { percent: 12.3 },
  gpu: { percent: 3.0 },
  memory: { usedGb: 6.2, totalGb: 15.4 },
  processes: PROCESSES,
});
const DISCHARGE_TOTALS = [6.8, 7.9, 9.6, 8.4];

const CHARGE_MONITOR = {
  onAc: true,
  watts: { total: 25, battery: null, apu: 2.1, charge: 25 },
  battery: { percent: 82, minutesLeft: 40, state: 'charging' },
  cpu: { percent: 5 },
  gpu: { percent: 1 },
  memory: { usedGb: 4, totalGb: 16 },
  processes: [],
};

const APPEARANCE_STATE = {
  scriptExists: true,
  widgetEnabled: true,
  widgetStyle: 'wallpaper-glass',
  wallpaperColors: WALLPAPER,
  smartTransparency: true,
  widgetOpacity: 40,
  widgetLabel: true,
  widgetLocked: false,
  widgetScale: 100,
  widgetCorner: 'free',
  menuTint: 'wallpaper',
  rightClickMenu: true,
  pauseWidgetUnderLoad: true,
  lastApplyMilliseconds: 420,
};

const MODE_SCHEMA = [
  { path: 'temperatureC', label: 'Температура', unit: '°C', min: 45, max: 95, step: 1, group: 'Температурный профиль', type: 'number' },
  { path: 'cpuMaxPercent', label: 'Максимум CPU', unit: '%', min: 0, max: 100, step: 5, group: 'Температурный профиль', type: 'number' },
  { path: 'boostMode', label: 'Boost', min: 0, max: 3, step: 1, group: 'Температурный профиль', type: 'number' },
  { path: 'autonomy.dc.cpuMax', label: 'CPU max (DC)', unit: '%', min: 5, max: 100, step: 1, group: 'Автономия', type: 'number' },
  { path: 'autonomy.limits.stapmMw', label: 'STAPM', unit: 'мВт', min: 5000, max: 35000, step: 500, group: 'Автономия', type: 'number' },
  { path: 'autonomy.flags.gpuPrefs', label: 'GPU prefs', group: 'Автономия', type: 'bool' },
  { path: 'autonomy.flags.quiet', label: 'Lenovo Quiet', group: 'Автономия', type: 'bool' },
  { path: 'autonomy.hwinfo.interval', label: 'Интервал HWiNFO', unit: 'мс', min: 1000, max: 60000, step: 1000, group: 'Мониторинг', type: 'number' },
  { path: 'autonomy.policy', label: 'Схема питания', group: 'Мониторинг', type: 'select', options: [{ value: 'balanced', label: 'Сбалансированная' }, { value: 'power', label: 'Высокая производительность' }] },
  { path: 'note', label: 'Комментарий', group: 'Мониторинг', type: 'string' },
  { path: 'modes.2.StapmLimitMw', label: 'Лимит STAPM (Баланс)', unit: 'мВт', min: 0, max: 120000, step: 500, group: 'Мониторинг', type: 'number' },
];
const MODE_CONFIG = {
  temperatureC: 75, cpuMaxPercent: 100, boostMode: 2,
  autonomy: { dc: { cpuMax: 80 }, limits: { stapmMw: 15000 }, flags: { gpuPrefs: true, quiet: false }, hwinfo: { interval: 10000 }, policy: 'balanced' },
  note: 'ok',
  modes: { '2': { StapmLimitMw: null } },
};

function pngDimensions(buf) {
  if (buf.length >= 24 && buf[0] === 0x89 && buf.toString('ascii', 1, 4) === 'PNG') {
    return { width: buf.readUInt32BE(16), height: buf.readUInt32BE(20) };
  }
  return { width: null, height: null };
}

async function settle(page, ms = 80) {
  await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve()))));
  await sleep(ms);
}

async function shot(page, scenario, name) {
  const file = path.join(OUT, name);
  await page.screenshot({ path: file });
  const buf = fs.readFileSync(file);
  saved.push({ file: name, path: file, ...pngDimensions(buf), bytes: buf.length });
}

async function withPage(browser, scenario, viewport, fn) {
  const page = await browser.newPage({ viewport: { width: viewport.width, height: viewport.height }, deviceScaleFactor: 2 });
  page.on('pageerror', e => fail(scenario, 'pageerror', e.message || String(e)));
  page.on('console', msg => { if (msg.type() === 'error') fail(scenario, 'console.error', msg.text()); });
  await page.addInitScript(() => {
    window.messages = [];
    window.chrome = { webview: { postMessage: m => window.messages.push(JSON.parse(m)) } };
  });
  try {
    await page.goto(PAGE_URL, { waitUntil: 'load', timeout: 15000 });
    const hasHost = await page.evaluate(() => typeof window.__host === 'function');
    if (!hasHost) throw new Error(`[${scenario}] window.__host не найден после загрузки ui/index.html`);
    await fn(page);
  } finally {
    await page.close();
  }
}

async function host(page, scenario, message) {
  try {
    await page.evaluate(m => window.__host(m), message);
  } catch (e) {
    throw new Error(`[${scenario}] __host(${message.type}) завершился ошибкой: ${firstLine(e.message)}`);
  }
}
const hostState = (page, scenario, patch) => host(page, scenario, { type: 'state', ...patch });

async function callUi(page, scenario, fnName, arg) {
  let ok;
  try {
    ok = await page.evaluate(([name, value]) => {
      if (typeof window[name] !== 'function') return false;
      window[name](value);
      return true;
    }, [fnName, arg]);
  } catch (e) {
    throw new Error(`[${scenario}] ${fnName}(${JSON.stringify(arg)}) упал: ${firstLine(e.message)}`);
  }
  if (!ok) throw new Error(`[${scenario}] Функция ${fnName}(${JSON.stringify(arg)}) не найдена в ui/index.html`);
}

async function requireVisible(page, selector, scenario) {
  const loc = page.locator(selector);
  const count = await loc.count();
  if (count === 0) throw new Error(`[${scenario}] Элемент не найден: ${selector}`);
  const first = loc.first();
  if (!(await first.isVisible())) throw new Error(`[${scenario}] Элемент не виден: ${selector}`);
  return first;
}

async function clickElement(page, selector, scenario) {
  const loc = await requireVisible(page, selector, scenario);
  try {
    await loc.click({ timeout: 5000 });
  } catch (e) {
    throw new Error(`[${scenario}] Не удалось кликнуть ${selector}: ${firstLine(e.message)}`);
  }
}

async function feedDischarge(page, scenario, activeKey = '0') {
  await hostState(page, scenario, { ...HOME_STATE, activeKey });
  for (const total of DISCHARGE_TOTALS) await hostState(page, scenario, { monitor: dischargeMonitor(total) });
}

async function checkHomeEmpty(page, scenario) {
  const res = await page.evaluate(() => {
    const watts = document.getElementById('m-watts');
    const proc = document.getElementById('proc-list');
    return {
      watts: watts ? watts.textContent.trim() : null,
      proc: proc ? proc.textContent.replace(/\s+/g, ' ').trim() : null,
    };
  });
  if (res.watts === null) warn(scenario, 'нет #m-watts — пустое показание мощности не проверено');
  else if (res.watts !== '—') fail(scenario, 'check', `#m-watts в пустом состоянии: "${res.watts}", ожидалось "—"`);
  if (res.proc === null) warn(scenario, 'нет #proc-list — заглушка процессов не проверена');
  else if (!/Мониторинг запускается/.test(res.proc)) fail(scenario, 'check', `#proc-list в пустом состоянии: "${res.proc}", ожидалось «Мониторинг запускается…»`);
}

async function checkSparkline(page, scenario) {
  const res = await page.evaluate(() => {
    const line = document.getElementById('spark-line');
    if (!line) return { missing: true };
    return { d: (line.getAttribute('d') || '').trim() };
  });
  if (res.missing) { warn(scenario, 'нет #spark-line — спарклайн не проверен'); return; }
  if (!res.d || !/[Ll]/.test(res.d)) fail(scenario, 'check', `Спарклайн не нарисован: #spark-line d="${res.d}"`);
}

async function checkDischarge(page, scenario) {
  const res = await page.evaluate(() => {
    const watts = document.getElementById('m-watts');
    const list = document.getElementById('proc-list');
    const rows = list ? Array.from(list.querySelectorAll('.proc-row')) : [];
    return {
      watts: watts ? watts.textContent.trim() : null,
      hasList: !!list,
      rows: rows.length,
      firstName: rows.length ? (rows[0].querySelector('.proc-name')?.textContent.trim() ?? '') : null,
    };
  });
  if (res.watts === null) warn(scenario, 'нет #m-watts — показание мощности не проверено');
  else if (res.watts !== '8,4') fail(scenario, 'check', `#m-watts="${res.watts}", ожидалось "8,4"`);
  if (!res.hasList) warn(scenario, 'нет #proc-list — список процессов не проверен');
  else if (res.rows !== 5) fail(scenario, 'check', `#proc-list .proc-row: ${res.rows}, ожидалось 5`);
  else if (res.firstName !== 'chrome') fail(scenario, 'check', `Первая строка процессов: "${res.firstName}", ожидалось "chrome"`);
  await checkSparkline(page, scenario);
}

async function checkCharge(page, scenario) {
  const res = await page.evaluate(() => {
    const pct = document.getElementById('m-batt-pct');
    const time = document.getElementById('m-batt-time');
    const list = document.getElementById('proc-list');
    return {
      pct: pct ? pct.textContent.trim() : null,
      time: time ? time.textContent.trim() : null,
      rows: list ? list.querySelectorAll('.proc-row').length : null,
    };
  });
  if (res.pct === null) warn(scenario, 'нет #m-batt-pct — заряд не проверен');
  else if (res.pct !== '82') fail(scenario, 'check', `#m-batt-pct="${res.pct}", ожидалось "82"`);
  if (res.time === null) warn(scenario, 'нет #m-batt-time — время заряда не проверено');
  else if (!/40/.test(res.time)) fail(scenario, 'check', `#m-batt-time="${res.time}", ожидалось время с «40»`);
  if (res.rows === null) warn(scenario, 'нет #proc-list — пустой список процессов не проверен');
  else if (res.rows !== 0) fail(scenario, 'check', `#proc-list .proc-row: ${res.rows}, ожидалось 0`);
}

async function checkBusy(page, scenario) {
  const res = await page.evaluate(() => {
    const name = document.getElementById('active-name');
    const mode = document.getElementById('mode-1');
    return {
      activeName: name ? name.textContent.trim() : null,
      modeClasses: mode ? mode.className : null,
    };
  });
  if (res.activeName === null) warn(scenario, 'нет #active-name — заголовок переключения не проверен');
  else if (!/Тихий/.test(res.activeName)) fail(scenario, 'check', `#active-name="${res.activeName}", ожидалось переключение на «Тихий»`);
  if (res.modeClasses === null) fail(scenario, 'check', 'Элемент не найден: #mode-1');
  else if (!/\bwait\b/.test(res.modeClasses)) fail(scenario, 'check', `#mode-1 не в состоянии wait: class="${res.modeClasses}"`);
}

async function checkKillConfirm(page, scenario) {
  const res = await page.evaluate(() => {
    const row = document.querySelector('#proc-list .proc-row');
    if (!row) return { missing: '#proc-list .proc-row' };
    const box = row.querySelector('.proc-confirm');
    return {
      text: box ? box.textContent.replace(/\s+/g, ' ').trim() : null,
      confirming: row.classList.contains('confirming'),
    };
  });
  if (res.missing) { fail(scenario, 'check', `Элемент не найден: ${res.missing}`); return; }
  if (!res.text || !/Завершить/.test(res.text) || !/chrome/.test(res.text)) {
    fail(scenario, 'check', `Подтверждение завершения: "${res.text}", ожидалось «Завершить chrome? Да/Отмена»`);
  } else if (!/Да/.test(res.text) || !/Отмена/.test(res.text)) {
    fail(scenario, 'check', `В подтверждении нет «Да»/«Отмена»: "${res.text}"`);
  }
}

async function checkPreview(page, scenario) {
  const res = await page.evaluate(() => {
    const note = document.getElementById('preview-note');
    const mode = document.getElementById('mode-1');
    let noteVisible = null;
    if (note) {
      const cs = getComputedStyle(note);
      noteVisible = !note.hidden && cs.display !== 'none' && cs.visibility !== 'hidden';
    }
    return {
      noteVisible,
      modeDisabled: mode ? mode.disabled === true || mode.getAttribute('aria-disabled') === 'true' : null,
    };
  });
  if (res.noteVisible === null) warn(scenario, 'нет #preview-note — пометка предпросмотра не проверена');
  else if (!res.noteVisible) fail(scenario, 'check', '#preview-note не виден в previewOnly');
  if (res.modeDisabled === null) warn(scenario, 'нет #mode-1 — блокировка режимов не проверена');
  else if (!res.modeDisabled) fail(scenario, 'check', '#mode-1 не заблокирован в previewOnly');
}

async function checkErrorFit(page, scenario) {
  const data = await page.evaluate(() => {
    const home = document.getElementById('home-page');
    if (!home) return { missing: '#home-page' };
    const ids = ['toast', 'toast-text', 'toast-close', 'connect-main', 'nav-settings', 'exit-main', 'restore', 'mode-0', 'mode-1', 'mode-2', 'mode-3'];
    const items = {};
    for (const id of ids) {
      const el = document.getElementById(id);
      if (!el) { items[id] = null; continue; }
      const r = el.getBoundingClientRect();
      const cs = getComputedStyle(el);
      const visible = !el.hidden && cs.display !== 'none' && cs.visibility !== 'hidden' && r.width > 0 && r.height > 0;
      const hit = visible ? document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2) : null;
      items[id] = {
        visible,
        inViewport: r.top >= -0.5 && r.left >= -0.5 && r.bottom <= innerHeight + 0.5 && r.right <= innerWidth + 0.5,
        clickable: !!hit && (hit === el || el.contains(hit)),
        rect: [Math.round(r.left), Math.round(r.top), Math.round(r.right), Math.round(r.bottom)],
      };
    }
    return {
      viewport: [innerWidth, innerHeight],
      home: { clientWidth: home.clientWidth, scrollWidth: home.scrollWidth, clientHeight: home.clientHeight, scrollHeight: home.scrollHeight },
      items,
    };
  });
  if (data.missing) { fail(scenario, 'fit', `Элемент не найден: ${data.missing}`); return; }
  const vp = data.viewport;
  if (data.home.scrollWidth > data.home.clientWidth + 0.5) {
    fail(scenario, 'fit', `#home-page шире MENU ${vp[0]}x${vp[1]}: scrollWidth ${data.home.scrollWidth} > clientWidth ${data.home.clientWidth}`);
  }
  if (data.home.scrollHeight > data.home.clientHeight + 0.5) {
    fail(scenario, 'fit', `#home-page не влезает по высоте в MENU ${vp[0]}x${vp[1]}: scrollHeight ${data.home.scrollHeight} > clientHeight ${data.home.clientHeight}`);
  }
  for (const [id, info] of Object.entries(data.items)) {
    if (!info) { fail(scenario, 'fit', `Элемент не найден: #${id}`); continue; }
    if (!info.visible) { fail(scenario, 'fit', `#${id} не виден в состоянии ошибки`); continue; }
    if (!info.inViewport) { fail(scenario, 'fit', `#${id} выходит за пределы MENU ${vp[0]}x${vp[1]}: rect ${info.rect.join(',')}`); continue; }
    if (!info.clickable) fail(scenario, 'fit', `#${id} перекрыт другим элементом в состоянии ошибки: rect ${info.rect.join(',')}`);
  }
}

async function scrollEngineIntoView(page, scenario) {
  const res = await page.evaluate(() => {
    const scroller = document.getElementById('settings-scroll');
    if (!scroller) return { error: '#settings-scroll' };
    const panel = document.getElementById('engine-panel') || document.getElementById('engine-heading') || document.getElementById('engine-params');
    if (!panel) return { error: '#engine-panel' };
    const sr = scroller.getBoundingClientRect();
    const pr = panel.getBoundingClientRect();
    const top = pr.top - sr.top + scroller.scrollTop;
    scroller.scrollTop = Math.max(0, Math.round(top - 8));
    const rect = id => {
      const el = document.getElementById(id);
      if (!el) return null;
      const r = el.getBoundingClientRect();
      return { top: Math.round(r.top), bottom: Math.round(r.bottom) };
    };
    return {
      scrollTop: scroller.scrollTop,
      viewportHeight: innerHeight,
      heading: rect('engine-heading'),
      params: rect('engine-params'),
    };
  });
  if (res.error) throw new Error(`[${scenario}] Элемент не найден: ${res.error}`);
  return res;
}

function checkEngineVisible(vis, scenario) {
  const H = vis.viewportHeight;
  if (vis.heading) {
    if (!(vis.heading.top >= 0 && vis.heading.bottom <= H)) {
      fail(scenario, 'fit', `Заголовок движка (#engine-heading) не виден целиком: top=${vis.heading.top}, bottom=${vis.heading.bottom}, viewport=${H}`);
    }
  } else warn(scenario, 'нет #engine-heading — видимость заголовка не проверена');
  if (!vis.params) fail(scenario, 'fit', 'Элемент не найден: #engine-params');
  else if (!(vis.params.top >= 0 && vis.params.top < H)) {
    fail(scenario, 'fit', `Параметры движка (#engine-params) не видны: top=${vis.params.top}, bottom=${vis.params.bottom}, viewport=${H}`);
  }
}

async function checkEngineContent(page, scenario) {
  const res = await page.evaluate(() => {
    const box = document.getElementById('engine-params');
    if (!box) return { missing: '#engine-params' };
    return { text: box.textContent.replace(/\s+/g, ' ').trim() };
  });
  if (res.missing) { fail(scenario, 'check', `Элемент не найден: ${res.missing}`); return; }
  if (!/Температура/.test(res.text)) fail(scenario, 'check', `В #engine-params нет параметра «Температура» (modeSchema не отрисована): "${res.text.slice(0, 120)}"`);
  if (!/STAPM/i.test(res.text)) fail(scenario, 'check', `В #engine-params нет параметра STAPM: "${res.text.slice(0, 120)}"`);
}

async function checkAppearance(page, scenario) {
  const res = await page.evaluate(() => {
    const sel = document.getElementById('widget-style');
    const val = document.getElementById('style-value');
    return { style: sel ? sel.value : null, label: val ? val.textContent.trim() : null };
  });
  if (res.style !== null && res.style !== 'wallpaper-glass') fail(scenario, 'check', `#widget-style="${res.style}", ожидалось "wallpaper-glass"`);
  if (res.label === null) warn(scenario, 'нет #style-value — подпись стиля не проверена');
  else if (!res.label) fail(scenario, 'check', '#style-value пуст');
}

const SCENARIOS = [
  ['home-empty', MENU, async page => {
    await hostState(page, 'home-empty', { ...HOME_STATE, activeKey: '0', monitor: null, modeSchema: null, modeConfig: null });
    await settle(page);
    await requireVisible(page, '#home-page', 'home-empty');
    await checkHomeEmpty(page, 'home-empty');
    await shot(page, 'home-empty', 'home-empty.png');
  }],
  ['home-discharge', MENU, async page => {
    await feedDischarge(page, 'home-discharge', '0');
    await settle(page);
    await requireVisible(page, '#home-page', 'home-discharge');
    await checkDischarge(page, 'home-discharge');
    await shot(page, 'home-discharge', 'home-discharge.png');
  }],
  ['home-charge', MENU, async page => {
    await hostState(page, 'home-charge', { ...HOME_STATE, activeKey: '2', onAc: true });
    await hostState(page, 'home-charge', { monitor: CHARGE_MONITOR });
    await settle(page);
    await requireVisible(page, '#home-page', 'home-charge');
    await checkCharge(page, 'home-charge');
    await shot(page, 'home-charge', 'home-charge.png');
  }],
  ['home-busy', MENU, async page => {
    await hostState(page, 'home-busy', { ...HOME_STATE, activeKey: '0', busy: true, busyKey: '1' });
    await settle(page, 120);
    await requireVisible(page, '#home-page', 'home-busy');
    await checkBusy(page, 'home-busy');
    await shot(page, 'home-busy', 'home-busy.png');
  }],
  ['home-kill-confirm', MENU, async page => {
    await feedDischarge(page, 'home-kill-confirm', '0');
    await settle(page);
    await clickElement(page, '#proc-list .proc-row .proc-kill', 'home-kill-confirm');
    const confirm = page.locator('#proc-list .proc-row .proc-confirm').first();
    if (await page.locator('#proc-list .proc-row .proc-confirm').count() === 0) {
      throw new Error('[home-kill-confirm] Элемент не найден: #proc-list .proc-row .proc-confirm');
    }
    await confirm.waitFor({ state: 'visible', timeout: 3000 }).catch(() => {
      throw new Error('[home-kill-confirm] После клика по #proc-list .proc-row .proc-kill не появилось подтверждение (#proc-list .proc-row .proc-confirm)');
    });
    await settle(page);
    await checkKillConfirm(page, 'home-kill-confirm');
    await shot(page, 'home-kill-confirm', 'home-kill-confirm.png');
  }],
  ['home-error', MENU, async page => {
    await hostState(page, 'home-error', { ...HOME_STATE, scriptExists: false, activeKey: '0', monitor: null });
    await host(page, 'home-error', { type: 'toast', detail: 'Не удалось применить режим: встроенный движок не ответил', bad: true, source: 'profile' });
    await settle(page);
    await requireVisible(page, '#home-page', 'home-error');
    await requireVisible(page, '#toast', 'home-error');
    await shot(page, 'home-error', 'home-error.png');
    await checkErrorFit(page, 'home-error');
  }],
  ['home-preview', MENU, async page => {
    await hostState(page, 'home-preview', { ...HOME_STATE, previewOnly: true, scriptExists: false, activeKey: '0', monitor: null });
    await settle(page);
    await requireVisible(page, '#home-page', 'home-preview');
    await checkPreview(page, 'home-preview');
    await shot(page, 'home-preview', 'home-preview.png');
  }],
  ['home-narrow', { width: 280, height: MENU.height }, async page => {
    await feedDischarge(page, 'home-narrow', '1');
    await settle(page);
    await requireVisible(page, '#home-page', 'home-narrow');
    const fit = await page.evaluate(() => {
      const home = document.getElementById('home-page');
      return { clientWidth: home.clientWidth, scrollWidth: home.scrollWidth };
    });
    if (fit.scrollWidth > fit.clientWidth + 0.5) fail('home-narrow', 'fit', `#home-page шире 280px: scrollWidth ${fit.scrollWidth} > clientWidth ${fit.clientWidth}`);
    await shot(page, 'home-narrow', 'home-narrow.png');
  }],
  ['settings-appearance', { width: 640, height: 780 }, async page => {
    await callUi(page, 'settings-appearance', 'navigate', 'settings');
    await hostState(page, 'settings-appearance', { ...APPEARANCE_STATE });
    await settle(page);
    await requireVisible(page, '#settings-page', 'settings-appearance');
    await requireVisible(page, '#style-trigger', 'settings-appearance');
    await checkAppearance(page, 'settings-appearance');
    await shot(page, 'settings-appearance', 'settings-appearance.png');
  }],
  ['settings-style-picker', { width: 640, height: 780 }, async page => {
    await callUi(page, 'settings-style-picker', 'navigate', 'settings');
    await hostState(page, 'settings-style-picker', { ...APPEARANCE_STATE });
    await settle(page);
    await requireVisible(page, '#settings-page', 'settings-style-picker');
    await clickElement(page, '#style-trigger', 'settings-style-picker');
    await requireVisible(page, '#style-options', 'settings-style-picker');
    const expanded = await page.locator('#style-trigger').first().getAttribute('aria-expanded');
    if (expanded !== 'true') fail('settings-style-picker', 'check', `#style-trigger aria-expanded="${expanded}", ожидалось "true"`);
    const options = await page.locator('#style-options .style-option').count();
    if (options === 0) warn('settings-style-picker', 'в #style-options нет .style-option');
    await settle(page);
    await shot(page, 'settings-style-picker', 'settings-style-picker.png');
  }],
  ['settings-engine', { width: 640, height: 780 }, async page => {
    await callUi(page, 'settings-engine', 'navigate', 'settings');
    await hostState(page, 'settings-engine', { ...APPEARANCE_STATE, modeSchema: MODE_SCHEMA, modeConfig: MODE_CONFIG });
    await settle(page);
    await requireVisible(page, '#settings-page', 'settings-engine');
    await callUi(page, 'settings-engine', 'selectTab', 'engine');
    await settle(page);
    await requireVisible(page, '#engine-params', 'settings-engine');
    const vis = await scrollEngineIntoView(page, 'settings-engine');
    await settle(page);
    checkEngineVisible(vis, 'settings-engine');
    await checkEngineContent(page, 'settings-engine');
    await shot(page, 'settings-engine', 'settings-engine.png');
  }],
  ['settings-short', { width: 640, height: 500 }, async page => {
    await callUi(page, 'settings-short', 'navigate', 'settings');
    await hostState(page, 'settings-short', { ...APPEARANCE_STATE, modeSchema: MODE_SCHEMA, modeConfig: MODE_CONFIG });
    await settle(page);
    await requireVisible(page, '#settings-page', 'settings-short');
    await callUi(page, 'settings-short', 'selectTab', 'engine');
    await settle(page);
    await requireVisible(page, '#engine-params', 'settings-short');
    const vis = await scrollEngineIntoView(page, 'settings-short');
    await settle(page);
    checkEngineVisible(vis, 'settings-short');
    await shot(page, 'settings-short', 'settings-short.png');
  }],
];

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const browser = await chromium.launch({ headless: true, args: ['--no-sandbox'] });
  try {
    for (const [scenario, viewport, fn] of SCENARIOS) {
      try {
        await withPage(browser, scenario, viewport, fn);
      } catch (e) {
        fail(scenario, 'error', e.message || String(e));
      }
    }
  } finally {
    try { await browser.close(); }
    catch (e) { fail('browser', 'error', `browser.close(): ${e.message || e}`); }
  }
  if (warnings.length) fs.writeSync(2, 'WARNINGS:\n' + JSON.stringify(warnings, null, 2) + '\n');
  if (errors.length) fs.writeSync(2, `ERRORS (${errors.length}):\n` + JSON.stringify(errors, null, 2) + '\n');
  fs.writeSync(1, JSON.stringify(saved, null, 2) + '\n');
  process.exit(errors.length ? 1 : 0);
})().catch(e => { console.error(e); process.exit(1); });
