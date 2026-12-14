import { pathToFileURL, fileURLToPath } from 'node:url';
const skillDir = 'C:/Users/user/source/repos/GymTrackerApp/.claude/skills/run-gymtracker';
const { chromium } = await import(pathToFileURL(`${skillDir}/node_modules/playwright/index.mjs`).href);
const base = process.env.GYMTRACKER_URL || 'http://localhost:5391';
const outDir = fileURLToPath(new URL('./shots/', import.meta.url));
const t0 = Date.now();
const ts = () => `+${Date.now() - t0}ms`;
const browser = await chromium.launch({ channel: 'msedge', headless: true });
const context = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true });
const page = await context.newPage();
await page.route('**/css/app.css', async (route) => {
    console.log(ts(), 'DELAY start');
    await new Promise((res) => setTimeout(res, 4000));
    console.log(ts(), 'DELAY end, continue');
    await route.continue();
});
await page.route('**/_framework/blazor.webassembly*', () => {});
await page.goto(base + '/', { waitUntil: 'commit' });
for (const t of [800, 1600, 2400, 3200]) {
    await page.waitForTimeout(t - (Date.now() - t0) > 0 ? t - (Date.now() - t0) : 0);
    const s = await page.evaluate(() => {
        const l = document.querySelector('.app-loader');
        if (!l) return { hasLoader: false, rs: document.readyState };
        const cs = getComputedStyle(l);
        return { hasLoader: true, pos: cs.position, bg: cs.backgroundColor };
    }).catch((e) => ({ err: String(e).slice(0, 80) }));
    console.log(ts(), JSON.stringify(s));
    await page.screenshot({ path: `${outDir}/slow3-t${t}.png` });
}
await browser.close();
