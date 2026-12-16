// Харнесс тикета 09 карты «моушен и логотип»: финальная проверка effort'а.
// Сценарии:
//   S1 смоун всех экранов (тёмная→светлая, таб-бар, автосейв-статус) — errors пуст
//   S2 клавиатура/фокус 360×800 и 390×844 (автофокус после «+ Добавить упражнение»,
//      scrollIntoView-центрирование, record-keyboard-spacer, анимация карточки не ломает фокус)
//   S3 prefers-reduced-motion: reduce — ни одной длинной анимации, вёрстка не поехала
//   S4 10 подходов подряд + пер-символьный ввод названия: анимации не перезапускаются
//      на перерисовках автосейва, задержки ввода приемлемы
// Запуск: node check.mjs  (сервер на http://localhost:5264)
// Скриншоты и логи → .scratch/ui-polish/review/out/
import { chromium } from '../../../.claude/skills/run-gymtracker/node_modules/playwright/index.mjs';
import { mkdirSync, writeFileSync } from 'node:fs';

const BASE = 'http://localhost:5264';
const OUT = new URL('./out/', import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1');
mkdirSync(OUT, { recursive: true });
const log = [];
const say = (...a) => { const s = a.join(' '); console.log(s); log.push(s); };

const browser = await chromium.launch({ channel: 'msedge', headless: true });
const errors = [];
async function newPage({ width = 390, height = 844, reducedMotion = null } = {}) {
  const ctx = await browser.newContext({ viewport: { width, height }, reducedMotion });
  const page = await ctx.newPage();
  page.on('console', m => { if (m.type() === 'error') errors.push(m.text()); });
  page.on('pageerror', e => errors.push(String(e)));
  page.on('response', r => { if (r.status() >= 400) errors.push(`HTTP ${r.status()} ${r.url()}`); });
  return { ctx, page };
}
const shot = (page, name) => page.screenshot({ path: OUT + name + '.png', fullPage: true });

async function addExercise(page, name = 'жим лежа') {
  await page.getByPlaceholder('Например: жим лежа').fill(name);
  await page.getByRole('button', { name: '+ Добавить упражнение' }).first().click();
  await page.waitForSelector('input[data-weight="true"]');
}
async function addSet(page, weight, reps) {
  await page.locator('input[data-weight="true"]').last().fill(weight);
  await page.locator('.set-inputs .set-field').nth(1).locator('input').first().fill(reps);
  await page.getByRole('button', { name: '+ Подход' }).last().click();
}

// ---------- S1: смоун всех экранов ----------
{
  const { ctx, page } = await newPage();
  await page.goto(BASE + '/record', { waitUntil: 'domcontentloaded' });
  await page.getByText('Запись тренировки').first().waitFor({ timeout: 30000 });
  await addExercise(page);
  await addSet(page, '60', '8');
  await page.waitForSelector('.set-row');
  await page.waitForTimeout(400);
  const status = await page.locator('.save-status').innerText();
  say('S1 /record save-status:', JSON.stringify(status));
  await shot(page, 's1-record');
  // таб-бар: все четыре вкладки через клики
  for (const [tab, marker] of [['История', 'Открыть «Настройки»'], ['Упражнения', 'Открыть «Настройки»'], ['Настройки', 'GitHub-токен']]) {
    await page.getByRole('link', { name: tab }).first().click();
    await page.getByText(marker).first().waitFor({ timeout: 15000 });
    say(`S1 tab ${tab}: ok`);
  }
  await shot(page, 's1-settings');
  await page.getByRole('button', { name: 'Светлая' }).first().click();
  const theme = await page.evaluate(() => document.documentElement.dataset.theme + '/' + localStorage.getItem('gymtracker.theme'));
  say('S1 theme after click:', theme);
  await shot(page, 's1-settings-light');
  await page.getByRole('link', { name: 'История' }).first().click();
  await page.getByText('Открыть «Настройки»').first().waitFor({ timeout: 15000 });
  await shot(page, 's1-history-light');
  await page.getByRole('link', { name: 'Упражнения' }).first().click();
  await page.getByText('Открыть «Настройки»').first().waitFor({ timeout: 15000 });
  await shot(page, 's1-exercises-light');
  await page.getByRole('link', { name: 'Запись' }).first().click();
  await page.getByText('Запись тренировки').first().waitFor({ timeout: 15000 });
  say('S1 tab Запись (возврат): ok');
  await ctx.close();
}

// ---------- S2: клавиатура и фокус ----------
for (const [w, h] of [[360, 800], [390, 844]]) {
  const { ctx, page } = await newPage({ width: w, height: h });
  await page.goto(BASE + '/record', { waitUntil: 'domcontentloaded' });
  await page.getByText('Запись тренировки').first().waitFor({ timeout: 30000 });
  await addExercise(page);
  // автофокус после «+ Добавить упражнение» сохранён (тикет 06 POC)
  const af = await page.evaluate(() => document.activeElement?.getAttribute('data-weight'));
  // во время mount-анимации карточки поле уже видимо (анимация не ломает центрирование)
  const mid = await page.evaluate(() => {
    const el = document.querySelector('input[data-weight="true"]');
    const r = el.getBoundingClientRect();
    return { top: r.top, bottom: r.bottom, vh: innerHeight };
  });
  await page.waitForTimeout(500); // анимация закончилась
  const after = await page.evaluate(() => {
    const el = document.querySelector('input[data-weight="true"]');
    const r = el.getBoundingClientRect();
    const sp = document.querySelector('.record-keyboard-spacer');
    return { top: r.top, bottom: r.bottom, vh: innerHeight, spacer: sp ? sp.getBoundingClientRect().height : null };
  });
  // тап по полю: focusin → scrollIntoView, поле остаётся в вьюпорте
  await page.locator('input[data-weight="true"]').first().click();
  await page.waitForTimeout(600);
  const tapped = await page.evaluate(() => {
    const el = document.activeElement;
    const r = el.getBoundingClientRect();
    return { isWeight: el.getAttribute('data-weight') === 'true', top: r.top, bottom: r.bottom, vh: innerHeight };
  });
  say(`S2 ${w}×${h}: autofocus=${af === 'true'} mid-visible=${mid.top >= 0 && mid.bottom <= mid.vh} after-visible=${after.top >= 0 && after.bottom <= after.vh} spacer=${after.spacer} tap-focused=${tapped.isWeight} tap-visible=${tapped.top >= 0 && tapped.bottom <= tapped.vh}`);
  await shot(page, `s2-keyboard-${w}`);
  await ctx.close();
}

// ---------- S3: reduced-motion ----------
{
  const { ctx, page } = await newPage({ reducedMotion: 'reduce' });
  await page.goto(BASE + '/record', { waitUntil: 'domcontentloaded' });
  await page.getByText('Запись тренировки').first().waitFor({ timeout: 30000 });
  await addExercise(page);
  await addSet(page, '60', '8');
  const anims = await page.evaluate(() =>
    document.getAnimations().map(a => ({ name: a.animationName ?? a.transitionProperty ?? '?', dur: a.effect?.getTiming?.().duration ?? null })));
  say('S3 animations under reduce:', JSON.stringify(anims));
  await page.getByRole('link', { name: 'История' }).first().click();
  await page.getByText('Открыть «Настройки»').first().waitFor({ timeout: 15000 });
  const vt = await page.evaluate(() => !!document.querySelector('::view-transition'));
  say('S3 view-transition pseudo present (expect false):', vt);
  await shot(page, 's3-reduced-history');
  await ctx.close();
}

// ---------- S4: 10 подходов подряд + пер-символьный ввод ----------
{
  const { ctx, page } = await newPage();
  await page.goto(BASE + '/record', { waitUntil: 'domcontentloaded' });
  await page.getByText('Запись тренировки').first().waitFor({ timeout: 30000 });
  // пер-символьный ввод названия: подсказки пересчитываются на каждый oninput
  const t0 = Date.now();
  await page.getByPlaceholder('Например: жим лежа').pressSequentially('жим лежа', { delay: 80 });
  const typeMs = Date.now() - t0;
  const sugg = await page.locator('.suggest-item').count();
  say(`S4 typing 8 chars: ${typeMs} ms, suggestions visible: ${sugg}`);
  await page.getByRole('button', { name: '+ Добавить упражнение' }).first().click();
  await page.waitForSelector('input[data-weight="true"]');
  const times = [];
  for (let i = 1; i <= 10; i++) {
    const t = Date.now();
    await addSet(page, String(40 + i), '8');
    await page.waitForFunction(n => document.querySelectorAll('.set-row').length === n, i, { timeout: 5000 });
    times.push(Date.now() - t);
  }
  say('S4 add-set latencies (ms):', JSON.stringify(times), 'max:', Math.max(...times));
  // анимации mount-подходов: сразу после последнего клика идут; на перерисовке
  // автосейва (debounce 2 с) НЕ перезапускаются
  await page.waitForTimeout(2600); // debounce + PUT-ошибка без токена + ререндер
  const afterRerender = await page.evaluate(() => document.getAnimations().map(a => a.playState));
  say('S4 animations after autosave re-render (expect [] / finished):', JSON.stringify(afterRerender));
  await shot(page, 's4-ten-sets');
  await ctx.close();
}

await browser.close();
say('console/HTTP errors total:', errors.length);
if (errors.length) say('ERRORS:', JSON.stringify(errors, null, 1));
writeFileSync(OUT + 'check-log.txt', log.join('\n') + '\n');
process.exit(errors.length ? 1 : 0);