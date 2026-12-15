// Генератор PNG-иконок GymTracker из wwwroot/icon.svg (тикет 08 карты ui-polish).
//
//   node gen.mjs [outDir]        — по умолчанию ./out
//
// Растеризация — headless Edge (Playwright из node_modules скилла run-gymtracker,
// отдельной установки нет). Для каждого варианта рендерится страница size×size
// с инлайновым SVG; «с фоном» — rect #101418 первым дочерним элементом SVG
// (recipe тикета 07), прозрачные — omitBackground у скриншота.
//
// После правки знака: node gen.mjs && скопировать out/*.png в wwwroot
// (имена и размеры совпадают — см. VARIANTS).
import { readFileSync, mkdirSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from '../../../.claude/skills/run-gymtracker/node_modules/playwright/index.mjs';

const HERE = dirname(fileURLToPath(import.meta.url));
const OUT = resolve(process.argv[2] ?? resolve(HERE, 'out'));
const SVG_PATH = resolve(HERE, '../../../src/GymTracker/wwwroot/icon.svg');

// file, размер, фон (#101418) — состав wwwroot после тикета 08
const VARIANTS = [
    { file: 'favicon.png', size: 32, bg: false },            // вкладка браузера; перезапись заглушки
    { file: 'icon-192.png', size: 192, bg: false },          // манифест any; перезапись заглушки
    { file: 'icon-512.png', size: 512, bg: false },          // манифест any
    { file: 'icon-maskable-512.png', size: 512, bg: true },  // манифест maskable: знак в safe zone + фон
    { file: 'apple-touch-icon.png', size: 180, bg: true },   // iOS: непрозрачный фон заранее
];

mkdirSync(OUT, { recursive: true });

const svgRaw = readFileSync(SVG_PATH, 'utf8');

const browser = await chromium.launch({ channel: 'msedge', headless: true });
try {
    for (const v of VARIANTS) {
        // viewBox 512×512 → явный размер в px; фон — rect до знака
        let svg = svgRaw
            .replace('<svg ', `<svg width="${v.size}" height="${v.size}" `)
            .replace(/<!--[\s\S]*?-->/g, '');
        if (v.bg) {
            svg = svg.replace(/(<svg[^>]*>)/, '$1<rect width="512" height="512" fill="#101418"/>');
        }
        const page = await (await browser.newContext({ viewport: { width: v.size, height: v.size } })).newPage();
        await page.setContent(
            `<!DOCTYPE html><html><head><style>html,body{margin:0;padding:0}</style></head><body>${svg}</body></html>`,
            { waitUntil: 'load' },
        );
        await page.screenshot({
            path: resolve(OUT, v.file),
            omitBackground: !v.bg,
            clip: { x: 0, y: 0, width: v.size, height: v.size },
        });
        await page.context().close();
        console.log(`${v.file}: ${v.size}×${v.size}, фон: ${v.bg ? '#101418' : 'прозрачный'}`);
    }

    // Превью maskable под круговой маской Android (критерий приёмки тикета 08)
    const svg = svgRaw
        .replace('<svg ', '<svg width="512" height="512" ')
        .replace(/<!--[\s\S]*?-->/g, '')
        .replace(/(<svg[^>]*>)/, '$1<rect width="512" height="512" fill="#101418"/>');
    const page = await (await browser.newContext({ viewport: { width: 560, height: 560 } })).newPage();
    await page.setContent(
        `<!DOCTYPE html><html><head><style>
            html,body{margin:0;padding:0;background:#2a2f36}
            .circle{width:512px;height:512px;margin:24px;border-radius:50%;overflow:hidden}
            .circle svg{display:block}
         </style></head><body><div class="circle">${svg}</div></body></html>`,
        { waitUntil: 'load' },
    );
    await page.screenshot({ path: resolve(OUT, 'maskable-circle-preview.png') });
    await page.context().close();
    console.log('maskable-circle-preview.png: круговая маска 512 на сером фоне');
} finally {
    await browser.close();
}

// Манифест, который ожидает тикет 08 (пишем рядом как памятку — сам файл правится вручную)
writeFileSync(resolve(OUT, 'manifest-expected.webmanifest'), JSON.stringify({
    name: 'GymTracker',
    short_name: 'GymTracker',
    start_url: './',
    scope: './',
    display: 'standalone',
    orientation: 'portrait',
    background_color: '#101418',
    theme_color: '#101418',
    icons: [
        { src: 'icon-192.png', sizes: '192x192', type: 'image/png', purpose: 'any' },
        { src: 'icon-512.png', sizes: '512x512', type: 'image/png', purpose: 'any' },
        { src: 'icon-maskable-512.png', sizes: '512x512', type: 'image/png', purpose: 'maskable' },
    ],
}, null, 2) + '\n');
console.log(`Готово: ${OUT}`);