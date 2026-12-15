// Превью знака «гиря» (тикет 07): icon.svg в 16/32/64/192 px на тёмном и светлом фоне,
// плюс вариант «с фоном --bg». dsf=1 — честные размеры favicon, dsf=4 — для разглядывания.
// Запуск: node preview.mjs
import { pathToFileURL, fileURLToPath } from 'node:url';
import { readFile } from 'node:fs/promises';

const skillDir = 'C:/Users/user/source/repos/GymTrackerApp/.claude/skills/run-gymtracker';
const { chromium } = await import(pathToFileURL(`${skillDir}/node_modules/playwright/index.mjs`).href);

const outDir = new URL('./shots/', import.meta.url);
// Читаем реальный файл исходника и встраиваем разметку (file://-ссылка из about:blank не грузится)
const ICON_SVG = await readFile(
    fileURLToPath(new URL('../../../src/GymTracker/wwwroot/icon.svg', import.meta.url)), 'utf8');
const MARK = ICON_SVG.replace(/^[\s\S]*?<svg[^>]*>/, '').replace(/<\/svg>\s*$/, '');

const THEMES = {
  dark: { bg: '#101418', label: '#8b98a5' },
  light: { bg: '#f5f7fa', label: '#5b6773' },
};
const SIZES = [16, 32, 64, 192];

const browser = await chromium.launch({ channel: 'msedge', headless: true });

async function capture(tag, theme, items, dsf) {
    const { bg, label } = THEMES[theme];
    const ctx = await browser.newContext({ viewport: { width: 620, height: 320 }, deviceScaleFactor: dsf });
    const page = await ctx.newPage();
    const cells = items.map((i) => {
        const art = `<svg viewBox="0 0 512 512" width="${i.size}" height="${i.size}" style="display:block">${i.bgVariant ? '<rect width="512" height="512" fill="#101418"/>' : ''}${MARK}</svg>`;
        return `<div style="text-align:center">${art}<div style="color:${label};font:11px system-ui;margin-top:8px">${i.caption ?? i.size}</div></div>`;
    }).join('');
    await page.setContent(`<!doctype html><html><body style="margin:0;background:${bg};"><div style="display:flex;gap:32px;align-items:flex-end;padding:28px;">${cells}</div></body></html>`);
    await page.waitForTimeout(200);
    await page.screenshot({ path: fileURLToPath(new URL(`${tag}.png`, outDir)) });
    console.log(tag);
    await ctx.close();
}

for (const theme of Object.keys(THEMES)) {
    const items = SIZES.map((s) => ({ size: s }));
    await capture(`transparent-${theme}-dsf1`, theme, items, 1);
    await capture(`transparent-${theme}-dsf4`, theme, items, 4);
}
// Вариант «с фоном --bg»: на светлой странице видно, что знак сам несёт тёмный фон
await capture('bg-variant-light-dsf4', 'light', [{ size: 192, bgVariant: true, caption: '192 + фон --bg' }], 4);
await capture('bg-variant-dark-dsf4', 'dark', [{ size: 192, bgVariant: true, caption: '192 + фон --bg' }], 4);

await browser.close();
console.log('OK — скриншоты в .scratch/ui-polish/logo/shots/');