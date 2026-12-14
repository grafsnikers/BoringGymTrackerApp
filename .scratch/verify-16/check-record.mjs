// Временная live-проверка тикета 16 (rollback fullscreen-кнопки), НЕ часть репозитория.
// Использует playwright из node_modules skill'а run-gymtracker (тот же headless Edge).
import { createRequire } from 'node:module';
const require = createRequire('C:/Users/user/source/repos/GymTrackerApp/.claude/skills/run-gymtracker/package.json');
const { chromium } = require('playwright');

const BASE = 'http://localhost:5264';
const browser = await chromium.launch({ channel: 'msedge', headless: true });
const page = await (await browser.newContext({ viewport: { width: 390, height: 844 } })).newPage();
const consoleErrors = [];
page.on('console', m => { if (m.type() === 'error') consoleErrors.push(m.text()); });
page.on('pageerror', e => consoleErrors.push(String(e)));
page.on('response', r => { if (r.status() >= 400) consoleErrors.push(`HTTP ${r.status()} ${r.url()}`); });

const results = [];
const check = (name, ok, detail = '') => {
  results.push({ name, ok, detail });
  console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? '  — ' + detail : ''}`);
};

try {
  await page.goto(BASE + '/record', { waitUntil: 'domcontentloaded' });
  await page.getByText('Запись тренировки', { exact: false }).first().waitFor({ state: 'visible', timeout: 30000 });

  // 1. Заголовок отображается
  const h1 = await page.locator('h1.page-title').first().textContent();
  check('h1.page-title виден и равен «Запись тренировки»', (h1 ?? '').trim() === 'Запись тренировки', JSON.stringify(h1));

  // 2. Кнопки fullscreen больше нет
  check('locator(.btn-fs) count = 0', await page.locator('.btn-fs').count() === 0);
  check('locator(.page-title-row) count = 0', await page.locator('.page-title-row').count() === 0);
  check('текст «Полноэкранный» отсутствует на странице', await page.getByText('Полноэкранный').count() === 0);
  check('символ «⛶» отсутствует в тексте страницы', await page.getByText('⛶').count() === 0);

  // 3. Хелперы убраны из window.gymtracker
  const fs = await page.evaluate(() => ({
    hasNs: typeof window.gymtracker !== 'undefined',
    toggle: typeof window.gymtracker?.toggleFullscreen,
    is: typeof window.gymtracker?.isFullscreen,
  }));
  check('window.gymtracker.toggleFullscreen undefined', fs.toggle === 'undefined', `typeof=${fs.toggle}`);
  check('window.gymtracker.isFullscreen undefined', fs.is === 'undefined', `typeof=${fs.is}`);

  // 4. PWA-ссылки на месте и резолвятся в.origin самой страницы
  //    (headless Edge апгрейдит http->https localhost-навигацию, поэтому origin может
  //    отличаться от BASE; важно, что ссылки относительные и резолвятся в свой origin)
  const links = await page.evaluate(() => ({
    origin: location.origin,
    manifest: document.querySelector('link[rel="manifest"]')?.href ?? null,
    apple: document.querySelector('link[rel="apple-touch-icon"]')?.href ?? null,
    iconLink: document.querySelector('link[rel*="icon"]')?.href ?? null,
  }));
  check('link[rel=manifest] -> <origin>/manifest.webmanifest', links.manifest === links.origin + '/manifest.webmanifest', `${links.manifest} при origin=${links.origin}`);
  check('link[rel=apple-touch-icon] -> <origin>/icon-192.png', links.apple === links.origin + '/icon-192.png', `${links.apple} при origin=${links.origin}`);
  console.log(`info  favicon link: ${links.iconLink}`);

  // 4b. манифест и иконки реально грузятся из браузера без 404 (in-page fetch)
  const statuses = await page.evaluate(async () => {
    const get = async u => (await fetch(u, { cache: 'no-store' })).status;
    return {
      manifest: await get('manifest.webmanifest'),
      icon192: await get('icon-192.png'),
      favicon: await get('favicon.png'),
    };
  });
  check('fetch manifest.webmanifest = 200', statuses.manifest === 200, `status=${statuses.manifest}`);
  check('fetch icon-192.png = 200', statuses.icon192 === 200, `status=${statuses.icon192}`);
  check('fetch favicon.png = 200', statuses.favicon === 200, `status=${statuses.favicon}`);

  // 5. Console errors / HTTP >= 400 — пусто
  check('console errors + HTTP>=400 пусты', consoleErrors.length === 0, consoleErrors.join(' | ') || 'нет');

  const failed = results.filter(r => !r.ok);
  console.log(failed.length ? `ИТОГ: ${failed.length} FAIL из ${results.length}` : `ИТОГ: все ${results.length} проверок PASS`);
  process.exitCode = failed.length ? 1 : 0;
} finally {
  await browser.close();
}