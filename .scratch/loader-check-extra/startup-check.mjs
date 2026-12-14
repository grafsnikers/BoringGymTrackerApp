import { pathToFileURL, fileURLToPath } from 'node:url';
const skillDir = 'C:/Users/user/source/repos/GymTrackerApp/.claude/skills/run-gymtracker';
const { chromium } = await import(pathToFileURL(`${skillDir}/node_modules/playwright/index.mjs`).href);
const base = process.env.GYMTRACKER_URL || 'http://localhost:5264';
const outDir = fileURLToPath(new URL('./shots/', import.meta.url));
const browser = await chromium.launch({ channel: 'msedge', headless: true });
const context = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true });
const page = await context.newPage();
page.on('console', (m) => { if (m.type() === 'error') console.log('page error:', m.text().slice(0, 120)); });
const t0 = Date.now();
await page.goto(base + '/', { waitUntil: 'commit' });
// ждём, пока Blazor отрисует приложение (лоадер исчезнет)
let loaderGone = false;
for (let i = 0; i < 40; i++) {
    await page.waitForTimeout(500);
    const st = await page.evaluate(() => ({
        hasLoader: !!document.querySelector('.app-loader'),
        appChildren: document.getElementById('app') ? document.getElementById('app').children.length : -1,
        appHtmlHead: document.getElementById('app') ? document.getElementById('app').innerHTML.slice(0, 80) : '',
    })).catch(() => null);
    if (st && !st.hasLoader) {
        loaderGone = true;
        console.log(`loader gone at +${Date.now() - t0}ms`, JSON.stringify(st));
        break;
    }
    if (i % 4 === 0) console.log(`t+${Date.now() - t0}ms`, JSON.stringify(st));
}
await page.waitForTimeout(1000);
await page.screenshot({ path: `${outDir}/post-startup.png` });
console.log('loaderGone=', loaderGone);
await browser.close();
