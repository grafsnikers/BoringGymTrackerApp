import { pathToFileURL, fileURLToPath } from 'node:url';
const skillDir = 'C:/Users/user/source/repos/GymTrackerApp/.claude/skills/run-gymtracker';
const { chromium } = await import(pathToFileURL(`${skillDir}/node_modules/playwright/index.mjs`).href);
const base = process.env.GYMTRACKER_URL || 'http://localhost:5391';
const outDir = fileURLToPath(new URL('./shots/', import.meta.url));
const browser = await chromium.launch({ channel: 'msedge', headless: true });
const context = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true });
const page = await context.newPage();
const cdp = await context.newCDPSession(page);
await cdp.send('Network.enable');
// Slow 3G-ish: 400ms latency, 400kbps
await cdp.send('Network.emulateNetworkConditions', { offline: false, latency: 400, downloadThroughput: 50 * 1024, uploadThroughput: 20 * 1024 });
await page.route('**/_framework/blazor.webassembly*', () => {});
page.goto(base + '/', { waitUntil: 'commit' }).catch(() => {});
const t0 = Date.now();
let i = 0;
while (Date.now() - t0 < 9000) {
    i++;
    await new Promise((r) => setTimeout(r, 700));
    try {
        await page.screenshot({ path: `${outDir}/throttle-${String(i).padStart(2, '0')}-t${Date.now() - t0}.png`, timeout: 2000 });
        console.log(`shot ${i} at +${Date.now() - t0}ms`);
    } catch (e) { console.log(`shot ${i} failed: ${String(e).slice(0, 60)}`); }
}
await browser.close();
