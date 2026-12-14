// Проверка первой отрисовки при замедленном app.css: попадал ли route, что видно до загрузки CSS.
import { pathToFileURL, fileURLToPath } from 'node:url';
const skillDir = 'C:/Users/user/source/repos/GymTrackerApp/.claude/skills/run-gymtracker';
const { chromium } = await import(pathToFileURL(`${skillDir}/node_modules/playwright/index.mjs`).href);
const base = process.env.GYMTRACKER_URL || 'http://localhost:5391';
const outDir = fileURLToPath(new URL('./shots/', import.meta.url));

const browser = await chromium.launch({ channel: 'msedge', headless: true });
const context = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true });
const page = await context.newPage();
let cssHit = false;
await page.route('**/css/app.css', async (route) => {
    cssHit = true;
    console.log('app.css route hit, delaying 4s');
    await new Promise((res) => setTimeout(res, 4000));
    await route.continue();
});
await page.route('**/_framework/blazor.webassembly*', () => { /* hang */ });
page.on('console', (m) => console.log('page:', m.text()));

await page.goto(base + '/', { waitUntil: 'commit' });
for (let i = 1; i <= 8; i++) {
    await page.waitForTimeout(500);
    const s = await page.evaluate(() => {
        const l = document.querySelector('.app-loader');
        if (!l) return { readyState: document.readyState, hasLoader: false, url: location.href };
        const cs = getComputedStyle(l);
        return { readyState: document.readyState, hasLoader: true, pos: cs.position, bg: cs.backgroundColor, display: cs.display };
    }).catch((e) => ({ err: String(e) }));
    console.log(`t=${i * 500}ms cssHit=${cssHit}`, JSON.stringify(s));
    if (i <= 6) await page.screenshot({ path: `${outDir}/slow2-t${i * 500}.png` });
}
await browser.close();
console.log('OK');