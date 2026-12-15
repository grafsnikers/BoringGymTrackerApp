// Тикет 06 карты .scratch/ui-polish: межстраничные переходы (View Transitions API).
// Проверяет (без токена репо — данные не грузятся, это не мешает навигации):
//   A) normal: переход по тап-бару запускает VT, фокус FocusOnNavigate не сломан,
//      гонка быстрых тапов скипает активный переход (нет «залипания»), скриншот
//      середины кросс-фейда;
//   B) reduced-motion: VT не запускается вообще, навигация работает;
//   C) нет API (delete Document.prototype.startViewTransition — эмуляция iOS < 18):
//      мгновенная смена, без ошибок консоли.
// Во всех сценариях console errors / pageerror / HTTP >= 400 обязаны быть пустыми.
import { createRequire } from 'module';
const require = createRequire(new URL('../../.claude/skills/run-gymtracker/', import.meta.url));
const { chromium } = require('playwright');

const BASE = process.env.GYMTRACKER_URL || 'http://localhost:5264';
const VIEWPORT = { width: 390, height: 844 };

const INSTRUMENT = `
  window.__vt = { calls: 0, skipped: 0, finished: 0 };
  if (typeof Document !== 'undefined' && Document.prototype.startViewTransition) {
    const native = Document.prototype.startViewTransition;
    Document.prototype.startViewTransition = function (cb) {
      window.__vt.calls++;
      const t = native.call(this, cb);
      t.finished.then(() => { window.__vt.finished++; }).catch(() => {});
      return t;
    };
  }
  // Имя метода скипа зависит от версии Chromium: skipTransition() (новый) / skip() (старый)
  if (typeof ViewTransition !== 'undefined') {
    for (const name of ['skipTransition', 'skip']) {
      if (typeof ViewTransition.prototype[name] === 'function') {
        const native = ViewTransition.prototype[name];
        ViewTransition.prototype[name] = function () { window.__vt.skipped++; return native.call(this); };
      }
    }
  }
`;

function attachErrors(page, bag) {
  page.on('console', m => { if (m.type() === 'error') bag.push('console: ' + m.text()); });
  page.on('pageerror', e => bag.push('pageerror: ' + e.message));
  page.on('response', r => { if (r.status() >= 400) bag.push('http ' + r.status() + ': ' + r.url()); });
}

const h1 = () => document.querySelector('.content h1.page-title')?.textContent?.trim();

async function gotoAndSettle(page, path, title) {
  await page.goto(BASE + path);
  await page.waitForFunction(t => document.querySelector('.content h1.page-title')?.textContent?.includes(t), title, { timeout: 30000 });
  await page.waitForTimeout(800); // даём OnInitializedAsync доиграть (плейсхолдер → карточка)
}

const browser = await chromium.launch({ channel: 'msedge' });
const results = [];
const fail = (name, msg) => { results.push('FAIL ' + name + ': ' + msg); };

// ---- A: normal ----
{
  const ctx = await browser.newContext({ viewport: VIEWPORT });
  await ctx.addInitScript(INSTRUMENT);
  const page = await ctx.newPage();
  const errors = [];
  attachErrors(page, errors);

  await gotoAndSettle(page, '/record', 'Запись тренировки');
  await page.click('.tabbar-item[href="history"]');
  await page.waitForFunction(() => location.pathname.endsWith('/history'));
  await page.waitForFunction(() => document.querySelector('.content h1.page-title')?.textContent?.includes('История'));
  // Переход обязан ЗАВЕРШИТЬСЯ (не «залипать»): ждём до 3 с, activeViewTransition → null.
  let settled = true;
  await page.waitForFunction(() => !document.activeViewTransition, null, { timeout: 3000 })
    .catch(() => { settled = false; });
  if (!settled) fail('A-stuck', 'переход активен спустя 3 с после навигации');
  const vtA = await page.evaluate(() => ({
    ...window.__vt,
    focus: document.activeElement ? document.activeElement.tagName + '|' + (document.activeElement.textContent || '').trim().slice(0, 20) : null,
    activeNow: !!document.activeViewTransition,
    bodyOpacity: getComputedStyle(document.body).opacity,
  }));
  if (vtA.calls < 1) fail('A-vt-fired', `startViewTransition не вызван: ${JSON.stringify(vtA)}`);
  if (!/^H1/.test(vtA.focus || '')) fail('A-focus', `фокус не на h1 новой страницы: ${vtA.focus}`);
  if (vtA.activeNow) fail('A-stuck', 'переход активен спустя 600 мс после навигации');
  if (vtA.bodyOpacity !== '1') fail('A-opacity', `body opacity = ${vtA.bodyOpacity}`);

  // Гонка: два клика в одном таске (синтетические — реальные клики Playwright
  // расходятся по времени из-за actionability-проверок). Первый переход должен
  // быть скипнут, второй — завершиться, приземление — на /history.
  await page.evaluate(() => {
    document.querySelector('.tabbar-item[href="exercises"]').click();
    document.querySelector('.tabbar-item[href="history"]').click();
  });
  await page.waitForTimeout(1200);
  const vtRace = await page.evaluate(() => ({
    ...window.__vt,
    path: location.pathname,
    title: document.querySelector('.content h1.page-title')?.textContent?.trim(),
    activeNow: !!document.activeViewTransition,
  }));
  if (vtRace.skipped < 1) fail('A-race-skip', `активный переход не скипнут: ${JSON.stringify(vtRace)}`);
  if (vtRace.activeNow) fail('A-race-stuck', 'активный переход завис после гонки');
  if (!vtRace.path.endsWith('/history') || vtRace.title !== 'История') fail('A-race-land', `приземление не на /history: ${JSON.stringify(vtRace)}`);

  // Скриншот середины кросс-фейда (для пост-фактум ревью владельцем).
  await page.click('.tabbar-item[href="settings"]');
  await page.waitForTimeout(140);
  await page.screenshot({ path: process.env.GYMTRACKER_SHOTS ? process.env.GYMTRACKER_SHOTS + '/page-vt-mid.png' : '/tmp/page-vt-mid.png' });
  await page.waitForFunction(() => document.querySelector('.content h1.page-title')?.textContent?.includes('Настройки'));

  // Финальный визит /exercises (приёмка: record → history → exercises).
  await page.click('.tabbar-item[href="exercises"]');
  await page.waitForFunction(() => document.querySelector('.content h1.page-title')?.textContent?.includes('Упражнения'));
  if (errors.length) fail('A-errors', errors.join('; '));
  results.push('A: ' + JSON.stringify({ calls: vtA.calls, race: vtRace.skipped + ' skipped / ' + vtRace.finished + ' finished', focus: vtA.focus, errors: errors.length }));
  await ctx.close();
}

// ---- B: reduced-motion ----
{
  const ctx = await browser.newContext({ viewport: VIEWPORT, reducedMotion: 'reduce' });
  await ctx.addInitScript(INSTRUMENT);
  const page = await ctx.newPage();
  const errors = [];
  attachErrors(page, errors);
  await gotoAndSettle(page, '/record', 'Запись тренировки');
  await page.click('.tabbar-item[href="history"]');
  await page.waitForFunction(() => location.pathname.endsWith('/history'));
  await page.waitForFunction(() => document.querySelector('.content h1.page-title')?.textContent?.includes('История'));
  await page.waitForTimeout(600);
  const vtB = await page.evaluate(() => ({ ...window.__vt, title: document.querySelector('.content h1.page-title')?.textContent?.trim() }));
  if (vtB.calls !== 0) fail('B-vt', `при reduced-motion VT запущен: ${JSON.stringify(vtB)}`);
  if (vtB.title !== 'История') fail('B-nav', `навигация не сработала: ${JSON.stringify(vtB)}`);
  if (errors.length) fail('B-errors', errors.join('; '));
  results.push('B (reduced): calls=0, навигация ок, errors=' + errors.length);
  await ctx.close();
}

// ---- C: нет API (эмуляция iOS < 18) ----
{
  const ctx = await browser.newContext({ viewport: VIEWPORT });
  await ctx.addInitScript(`delete Document.prototype.startViewTransition;`);
  const page = await ctx.newPage();
  const errors = [];
  attachErrors(page, errors);
  await gotoAndSettle(page, '/record', 'Запись тренировки');
  await page.click('.tabbar-item[href="history"]');
  await page.waitForFunction(() => location.pathname.endsWith('/history'));
  await page.waitForFunction(() => document.querySelector('.content h1.page-title')?.textContent?.includes('История'));
  await page.waitForTimeout(600);
  if (errors.length) fail('C-errors', errors.join('; '));
  results.push('C (no API): мгновенная смена ок, errors=' + errors.length);
  await ctx.close();
}

await browser.close();
console.log(results.join('\n'));
const failed = results.filter(r => r.startsWith('FAIL'));
console.log(failed.length ? 'ИТОГ: FAIL (' + failed.length + ')' : 'ИТОГ: PASS');
process.exit(failed.length ? 1 : 0);