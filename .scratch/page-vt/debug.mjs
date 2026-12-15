// Отладка гонки тикета 06: лог жизненного цикла VT при двух быстрых тапах.
import { createRequire } from 'module';
const require = createRequire(new URL('../../.claude/skills/run-gymtracker/', import.meta.url));
const { chromium } = require('playwright');
const BASE = process.env.GYMTRACKER_URL || 'http://localhost:5264';

const INSTRUMENT = `
  window.__log = [];
  const t0 = performance.now();
  const stamp = () => Math.round(performance.now() - t0);
  // Глобальный лог мутаций body — когда Blazor реально рисует новую страницу
  // (addInitScript исполняется до построения DOM — ждём body)
  window.__muts = [];
  function installMuts() {
    new MutationObserver(ms => {
      window.__muts.push({ at: stamp(), n: ms.length,
        first: (ms[0].target.nodeName || '?') + (ms[0].type === 'attributes' ? '[' + ms[0].attributeName + ']' : '') });
    }).observe(document.body, { subtree: true, childList: true, attributes: true, characterData: true });
  }
  if (document.body) installMuts(); else document.addEventListener('DOMContentLoaded', installMuts);
  if (ViewTransition.prototype.skip) {
    const nativeSkip = ViewTransition.prototype.skip;
    ViewTransition.prototype.skip = function () { window.__log.push({ event: 'skip', at: stamp() }); return nativeSkip.call(this); };
  }
  if (Document.prototype.startViewTransition) {
    const native = Document.prototype.startViewTransition;
    Document.prototype.startViewTransition = function (cb) {
      const id = window.__log.length;
      window.__log.push({ id, event: 'start', at: stamp(), activeBefore: !!document.activeViewTransition });
      const t = native.call(this, function () {
        window.__log.push({ id, event: 'cb-start', at: stamp() });
        const r = cb.apply(this, arguments);
        if (r && typeof r.then === 'function') {
          return r.then(v => { window.__log.push({ id, event: 'cb-resolved', at: stamp() }); return v; },
                           e => { window.__log.push({ id, event: 'cb-rejected', at: stamp() }); throw e; });
        }
        window.__log.push({ id, event: 'cb-sync', at: stamp() });
        return r;
      });
      t.ready.then(() => window.__log.push({ id, event: 'ready', at: stamp() }),
                  e => window.__log.push({ id, event: 'ready-rejected', at: stamp(), err: String(e).slice(0, 80) }));
      t.finished.then(() => window.__log.push({ id, event: 'finished', at: stamp() }),
                   e => window.__log.push({ id, event: 'finished-rejected', at: stamp(), err: String(e).slice(0, 80) }));
      return t;
    };
  }
  window.__logVT = () => window.__log;
`;

const browser = await chromium.launch({ channel: 'msedge' });
const ctx = await browser.newContext({ viewport: { width: 390, height: 844 } });
await ctx.addInitScript(INSTRUMENT);
const page = await ctx.newPage();
page.on('pageerror', e => console.log('PAGEERROR:', e.message.slice(0, 100)));
page.on('console', m => { if (m.type() === 'error') console.log('CONSOLE-ERR:', m.text().slice(0, 100)); });

await page.goto(BASE + '/record');
await page.waitForFunction(() => document.querySelector('.content h1.page-title')?.textContent?.includes('Запись тренировки'), null, { timeout: 30000 });
await page.waitForTimeout(800);

console.log('--- одиночный тап history ---');
await page.click('.tabbar-item[href="history"]');
await page.waitForTimeout(120);
console.log('probe activeVT:', JSON.stringify(await page.evaluate(() => {
  const t = document.activeViewTransition;
  if (!t) return null;
  let proto = Object.getPrototypeOf(t);
  const names = [];
  while (proto && proto !== Object.prototype) { names.push(...Object.getOwnPropertyNames(proto)); proto = Object.getPrototypeOf(proto); }
  return { ctor: t.constructor && t.constructor.name, typeofSkip: typeof t.skip, names: names.slice(0, 30) };
})));
await page.waitForTimeout(700);
console.log('log:', JSON.stringify(await page.evaluate(() => window.__logVT())));
console.log('muts:', JSON.stringify(await page.evaluate(() => window.__muts.slice(0, 8))));

console.log('--- гонка: синтетические клики в одном таске ---');
await page.evaluate(() => {
  window.__log.length = 0;
  window.__muts.length = 0;
  document.querySelector('.tabbar-item[href="exercises"]').click();
  document.querySelector('.tabbar-item[href="history"]').click();
});
await page.waitForTimeout(1500);
console.log('log:', JSON.stringify(await page.evaluate(() => window.__logVT())));
console.log('muts:', JSON.stringify(await page.evaluate(() => window.__muts)));

await browser.close();