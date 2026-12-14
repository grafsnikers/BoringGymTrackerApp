// Дополнительные проверки сплэш-лоадера: Landscape, 320px, blazor-error-ui,
// текст рантайма ("N%"), первая отрисовка при замедленном app.css.
import { pathToFileURL, fileURLToPath } from 'node:url';

const skillDir = 'C:/Users/user/source/repos/GymTrackerApp/.claude/skills/run-gymtracker';
const { chromium } = await import(pathToFileURL(`${skillDir}/node_modules/playwright/index.mjs`).href);

const base = process.env.GYMTRACKER_URL || 'http://localhost:5391';
const outDir = fileURLToPath(new URL('./shots/', import.meta.url));

const browser = await chromium.launch({ channel: 'msedge', headless: true });

async function newPage(opts = {}) {
    const context = await browser.newContext({
        viewport: opts.viewport, deviceScaleFactor: 2, isMobile: true, hasTouch: true,
    });
    if (opts.light) {
        await context.addInitScript(() => { try { localStorage.setItem('gymtracker.theme', 'light'); } catch (e) {} });
    }
    const page = await context.newPage();
    await page.route('**/_framework/blazor.webassembly*', () => { /* hang */ });
    return { context, page };
}

const geo = (page) => page.evaluate(() => {
    const r = (el) => el ? el.getBoundingClientRect().toJSON() : null;
    const svg = document.querySelector('.loading-progress');
    const text = document.querySelector('.loading-progress-text');
    const loader = document.querySelector('.app-loader');
    const err = document.getElementById('blazor-error-ui');
    const sb = r(svg), tb = r(text), lb = r(loader), eb = r(err);
    return {
        viewport: { w: innerWidth, h: innerHeight },
        loader: lb && { x: lb.x, y: lb.y, w: lb.width, h: lb.height, pos: getComputedStyle(loader).position },
        svg: sb, text: tb,
        textInsideViewport: tb ? tb.x >= 0 && tb.y >= 0 && tb.right <= innerWidth && tb.bottom <= innerHeight : null,
        svgInsideViewport: sb ? sb.x >= 0 && sb.y >= 0 && sb.right <= innerWidth && sb.bottom <= innerHeight : null,
        textAfterContent: text ? getComputedStyle(text, '::after').content : null,
        errVisible: err ? getComputedStyle(err).display !== 'none' : null,
        errBox: eb,
        loaderCoversErrArea: (lb && eb) ? !(eb.y >= lb.y + lb.height || eb.y + eb.height <= lb.y) : null,
    };
});

async function shot(page, name) {
    await page.screenshot({ path: `${outDir}/${name}.png` });
    const g = await geo(page);
    console.log(name, JSON.stringify(g));
}

// 1. Small portrait 320x568 (dark + light)
for (const [name, light] of [['se320-dark', false], ['se320-light', true]]) {
    const { context, page } = await newPage({ viewport: { width: 320, height: 568 }, light });
    await page.goto(base + '/', { waitUntil: 'commit' });
    await page.waitForTimeout(2000);
    await shot(page, name);
    await context.close();
}

// 2. Landscape 844x390 and 740x360
for (const vp of [{ width: 844, height: 390 }, { width: 740, height: 360 }]) {
    const { context, page } = await newPage({ viewport: vp });
    await page.goto(base + '/', { waitUntil: 'commit' });
    await page.waitForTimeout(2000);
    await shot(page, `landscape-${vp.width}x${vp.height}`);
    await context.close();
}

// 3. blazor-error-ui shown while loader still up
{
    const { context, page } = await newPage({ viewport: { width: 390, height: 844 } });
    await page.goto(base + '/', { waitUntil: 'commit' });
    await page.waitForTimeout(2000);
    await page.evaluate(() => { document.getElementById('blazor-error-ui').style.display = 'block'; });
    await shot(page, 'error-ui');
    await context.close();
}

// 4. Runtime-like text: --blazor-load-percentage-text = "42%", percentage 42
{
    const { context, page } = await newPage({ viewport: { width: 390, height: 844 } });
    await page.goto(base + '/', { waitUntil: 'commit' });
    await page.waitForTimeout(2000);
    await page.evaluate(() => {
        document.documentElement.style.setProperty('--blazor-load-percentage', '42%');
        document.documentElement.style.setProperty('--blazor-load-percentage-text', '"42%"');
    });
    await page.waitForTimeout(300);
    await shot(page, 'runtime-text-42');
    await context.close();
}

// 5. Slow CSS: delay app.css by 3s — does anything unstyled get painted before CSS arrives?
{
    const { context, page } = await newPage({ viewport: { width: 390, height: 844 } });
    await page.route('**/css/app.css', async (route) => {
        await new Promise((res) => setTimeout(res, 3000));
        await route.continue();
    });
    await page.goto(base + '/', { waitUntil: 'commit' });
    const samples = [];
    for (let i = 0; i < 6; i++) {
        await page.waitForTimeout(400);
        const s = await page.evaluate(() => {
            const l = document.querySelector('.app-loader');
            const svg = document.querySelector('.loading-progress');
            if (!l || !svg) return { hasDom: false };
            const cs = getComputedStyle(l);
            const sb = svg.getBoundingClientRect();
            return { hasDom: true, loaderPos: cs.position, loaderBg: cs.backgroundColor, svg: { x: sb.x, y: sb.y, w: sb.width, h: sb.height } };
        });
        samples.push({ t: (i + 1) * 400, ...s });
    }
    await page.screenshot({ path: `${outDir}/slow-css-t2400.png` });
    console.log('slow-css samples:', JSON.stringify(samples));
    await page.waitForTimeout(2000);
    await shot(page, 'slow-css-after');
    await context.close();
}

await browser.close();
console.log('OK');