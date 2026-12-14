import { pathToFileURL } from 'node:url';
const skillDir = 'C:/Users/user/source/repos/GymTrackerApp/.claude/skills/run-gymtracker';
const { chromium } = await import(pathToFileURL(`${skillDir}/node_modules/playwright/index.mjs`).href);
const base = process.env.GYMTRACKER_URL || 'http://localhost:5391';
const browser = await chromium.launch({ channel: 'msedge', headless: true });
const context = await browser.newContext({ viewport: { width: 390, height: 844 } });
const page = await context.newPage();
page.on('request', (r) => console.log('REQ', r.resourceType(), r.url()));
page.on('requestfailed', (r) => console.log('FAILED', r.url(), r.failure()?.errorText));
page.on('response', (r) => console.log('RES', r.status(), r.url()));
await page.route('**/css/app.css', async (route) => {
    console.log('DELAY app.css');
    await new Promise((res) => setTimeout(res, 4000));
    await route.continue();
});
await page.route('**/_framework/blazor.webassembly*', () => {});
await page.goto(base + '/', { waitUntil: 'commit' });
await page.waitForTimeout(5000);
await browser.close();
