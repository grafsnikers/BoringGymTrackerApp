// Съёмка прототипа режима правки (wayfinder-карта workout-editing, тикет 03).
// Запуск: node .scratch/workout-editing/shoot.mjs  (из корня репозитория; сервер уже поднят)
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';
// playwright — из node_modules скила run-gymtracker В ОСНОВНОМ чекауте (в worktree не ставится)
const SKILL = 'C:/Users/user/source/repos/GymTrackerApp/.claude/skills/run-gymtracker/';
const require = createRequire(pathToFileURL(SKILL).href);
const { chromium } = require('playwright');

const BASE = 'http://localhost:5264';
const SHOTS = `${process.env.TEMP ?? '/tmp'}/gymtracker-shots`;
const W = 360; // тикет 03: 360 px

const browser = await chromium.launch({ channel: 'msedge', headless: true });
const errors = [];

async function session(theme) {
  const ctx = await browser.newContext({ viewport: { width: W, height: 780 } });
  const page = await ctx.newPage();
  page.on('console', m => { if (m.type() === 'error') errors.push(m.text()); });
  page.on('pageerror', e => errors.push(String(e)));
  if (theme) {
    await ctx.addInitScript(t => localStorage.setItem('gymtracker.theme', t), theme);
  }
  return { ctx, page };
}

async function shot(page, name) {
  await page.screenshot({ path: `${SHOTS}/${name}.png`, fullPage: true });
  console.log('shot ->', name);
}

async function open(page, query) {
  await page.goto(`${BASE}/history?${query}`, { waitUntil: 'domcontentloaded' });
  await page.getByText('(прототип)').first().waitFor({ state: 'visible', timeout: 30000 });
}

// Основные варианты: тёмная + светлая
for (const v of ['A', 'B', 'C']) {
  for (const theme of [null, 'light']) {
    const { ctx, page } = await session(theme);
    await open(page, `proto=${v}`);
    await shot(page, `proto-${v}-${theme ?? 'dark'}`);
    await ctx.close();
  }
}

// Состояния (вариант A, тёмная): ошибка сохранения, невалид, пусто
for (const state of ['error', 'invalid', 'empty']) {
  const { ctx, page } = await session(null);
  await open(page, `proto=A&state=${state}`);
  await shot(page, `proto-A-${state}-dark`);
  await ctx.close();
}

// Пусто в светлой теме (пара кнопок над пустой карточкой)
{
  const { ctx, page } = await session('light');
  await open(page, 'proto=A&state=empty');
  await shot(page, 'proto-A-empty-light');
  await ctx.close();
}

// Удаление подхода: тап по ✕ первого подхода «Жим лёжа» (телепорт строк — вопрос тикета 03)
{
  const { ctx, page } = await session(null);
  await open(page, 'proto=A');
  await page.getByLabel('Удалить подход 1 «Жим лёжа»').click();
  await page.waitForTimeout(300);
  await shot(page, 'proto-A-deleted-dark');
  await ctx.close();
}

await browser.close();
console.log(errors.length ? `errors:\n${errors.join('\n')}` : 'console errors: нет');
process.exitCode = errors.length ? 1 : 0;