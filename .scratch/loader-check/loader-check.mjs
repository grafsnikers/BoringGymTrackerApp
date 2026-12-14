// Скриншот сплэш-лоадера GymTracker на мобильном вьюпорте.
// Blazor-скрипт намеренно «подвешен» (route без continue/abort) — лоадер не исчезает.
// Запуск: node loader-check.mjs <tag>   (tag — имя для файлов скриншотов)
import { pathToFileURL, fileURLToPath } from 'node:url';

const skillDir = 'C:/Users/user/source/repos/GymTrackerApp/.claude/skills/run-gymtracker';
const { chromium } = await import(pathToFileURL(`${skillDir}/node_modules/playwright/index.mjs`).href);

const tag = process.argv[2] || 'shot';
const base = process.env.GYMTRACKER_URL || 'http://localhost:5264';
const outDir = new URL('./shots/', import.meta.url);

const browser = await chromium.launch({ channel: 'msedge', headless: true });

async function capture(theme, progress) {
    const context = await browser.newContext({
        viewport: { width: 390, height: 844 },
        deviceScaleFactor: 2,
        isMobile: true,
        hasTouch: true,
    });
    if (theme === 'light') {
        await context.addInitScript(() => {
            try { localStorage.setItem('gymtracker.theme', 'light'); } catch (e) { /* приватный режим */ }
        });
    }
    const page = await context.newPage();
    // Вешаем загрузку рантайма: лоадер остаётся на экране
    await page.route('**/_framework/blazor.webassembly*', () => { /* hang forever */ });
    await page.goto(base + '/', { waitUntil: 'commit' });
    await page.waitForTimeout(2500); // CSS + рендер
    if (progress != null) {
        // Имитуем переменную, которую выставляет рантайм Blazor при загрузке
        await page.evaluate((p) => {
            document.documentElement.style.setProperty('--blazor-load-percentage', p + '%');
        }, progress);
        await page.waitForTimeout(300); // transition stroke-dasharray
    }

    const geo = await page.evaluate(() => {
        const svg = document.querySelector('.loading-progress');
        const text = document.querySelector('.loading-progress-text');
        const sb = svg ? svg.getBoundingClientRect() : null;
        const tb = text ? text.getBoundingClientRect() : null;
        const circles = svg ? [...svg.querySelectorAll('circle')].map(c => c.getBoundingClientRect()) : [];
        return {
            svg: sb && { x: sb.x, y: sb.y, w: sb.width, h: sb.height },
            text: tb && { x: tb.x, y: tb.y, w: tb.width, h: tb.height, cx: tb.x + tb.width / 2 },
            circlesInsideSvg: circles.length > 0 && circles.every(c =>
                c.x >= sb.x - 1 && c.y >= sb.y - 1 && c.x + c.width <= sb.x + sb.width + 1 && c.y + c.height <= sb.y + sb.height + 1),
            viewportCx: window.innerWidth / 2,
            dataTheme: document.documentElement.getAttribute('data-theme'),
            textContent: text ? getComputedStyle(text, '::after').content : null,
        };
    });

    const file = fileURLToPath(new URL(`${tag}-${theme}.png`, outDir));
    await page.screenshot({ path: file, fullPage: false });
    console.log(`${tag}-${theme}:`, JSON.stringify(geo, null, 2));
    await context.close();
}

await capture('dark');
await capture('light');
// Прогресс-дуга: имитируем --blazor-load-percentage, который выставляет рантайм
await capture('progress', 65);
await browser.close();
console.log('OK — скриншоты в .scratch/loader-check/shots/');