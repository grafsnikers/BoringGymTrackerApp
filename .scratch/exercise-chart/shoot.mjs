// Одноразовая съёмка прототипа графика (wayfinder-карта «График упражнений», тикет 02).
// не fullPage: демо-хронология под графиком растягивает кадр на ~28k px.
// Запуск: node .scratch/exercise-chart/shoot.mjs  (из корня репозитория)
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';
// playwright берём из node_modules скила run-gymtracker (отдельной установки тут нет)
const require = createRequire(pathToFileURL('.claude/skills/run-gymtracker/').href);
const { chromium } = require('playwright');

const BASE = 'http://localhost:5264';
const SHOTS = `${process.env.TEMP ?? '/tmp'}/gymtracker-shots`;

const browser = await chromium.launch({ channel: 'msedge', headless: true });
const errors = [];

async function session(theme) {
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 } });
  const page = await ctx.newPage();
  page.on('console', m => { if (m.type() === 'error') errors.push(m.text()); });
  page.on('pageerror', e => errors.push(String(e)));
  if (theme) {
    await ctx.addInitScript(t => localStorage.setItem('gymtracker.theme', t), theme);
  }
  return { ctx, page };
}

async function shot(page, name, clipTop = 0, clipHeight = 700) {
  await page.screenshot({
    path: `${SHOTS}/${name}.png`,
    clip: { x: 0, y: clipTop, width: 390, height: clipHeight },
  });
  console.log('shot ->', name);
}

for (const v of ['A', 'B', 'C']) {
  for (const theme of [null, 'light']) {
    const { ctx, page } = await session(theme);
    await page.goto(`${BASE}/exercises?variant=${v}`, { waitUntil: 'domcontentloaded' });
    await page.getByText('Жим лёжа (демо)').first().waitFor({ state: 'visible', timeout: 30000 });
    await shot(page, `proto-${v}-${theme ?? 'dark'}`);
    await ctx.close();
  }
}

// Кроссхейр: тап-скольжение по графику (вариант A, тёмная)
{
  const { ctx, page } = await session(null);
  await page.goto(`${BASE}/exercises?variant=A`, { waitUntil: 'domcontentloaded' });
  await page.getByText('Жим лёжа (демо)').first().waitFor({ state: 'visible', timeout: 30000 });
  const box = await page.locator('.pc-plot').boundingBox();
  await page.mouse.move(box.x + box.width * 0.3, box.y + box.height / 2);
  await page.mouse.down();
  await page.mouse.move(box.x + box.width * 0.45, box.y + box.height / 2, { steps: 5 });
  await shot(page, 'proto-A-crosshair', 0, 700);
  await page.mouse.up();
  await ctx.close();
}

// Краевые случаи (вариант A): 1 точка и пусто
for (const [s, name] of [['one', 'proto-A-one'], ['empty', 'proto-A-empty']]) {
  const { ctx, page } = await session(null);
  await page.goto(`${BASE}/exercises?variant=A&s=${s}`, { waitUntil: 'domcontentloaded' });
  await page.waitForTimeout(1500); // Blazor уже прогрет — короткая пауза на рендер ветки
  await shot(page, name);
  await ctx.close();
}

await browser.close();
console.log(errors.length ? `errors:\n${errors.join('\n')}` : 'console errors: нет');
process.exitCode = errors.length ? 1 : 0;