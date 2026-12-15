// Временный харнесс тикета 03 (моушен /record): headless Edge (Playwright).
// Checks:
//   1. after "+ Подход": .set-row has running animations (mount-only keyframes started)
//   2. after a full re-render (typing -> StateHasChanged): animations finished, NOT restarted
//   3. with reducedMotion: 'reduce': computed animation-duration is 0.01ms (media block kills it)
//   4. console errors empty
// Usage: node check.mjs   (app on http://localhost:5264)
// playwright живёт в node_modules скилла run-gymtracker (см. .scratch-харнессы раньше)
import { chromium } from '../../.claude/skills/run-gymtracker/node_modules/playwright/index.mjs';

const BASE = 'http://localhost:5264';
const browser = await chromium.launch({ channel: 'msedge', headless: true });
const errors = [];

async function newPage(reducedMotion) {
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, reducedMotion });
  const page = await ctx.newPage();
  page.on('console', m => { if (m.type() === 'error') errors.push(m.text()); });
  page.on('pageerror', e => errors.push(String(e)));
  page.on('response', r => { if (r.status() >= 400) errors.push(`HTTP ${r.status()} ${r.url()}`); });
  return { ctx, page };
}

// --- scenario 1: animations run on mount, do not restart on re-render ---
{
  const { ctx, page } = await newPage(null);
  await page.goto(BASE + '/record', { waitUntil: 'domcontentloaded' });
  await page.getByText('Запись тренировки').first().waitFor({ state: 'visible', timeout: 30000 });
  // wait for loading card to disappear (Blazor ready)
  await page.waitForTimeout(500);

  // экран пустой: сначала добавляем упражнение
  await page.getByPlaceholder('Например: жим лежа').fill('жим лежа');
  await page.getByRole('button', { name: '+ Добавить упражнение' }).first().click();
  await page.waitForSelector('input[data-weight="true"]');
  await page.locator('input[data-weight="true"]').first().fill('60');
  await page.locator('.set-field').nth(1).locator('input').first().fill('8');
  await page.getByRole('button', { name: '+ Подход' }).first().click();
  await page.waitForSelector('.set-row');

  const afterClick = await page.evaluate(() => {
    const row = document.querySelectorAll('.set-row');
    return Array.from(row).map(r => r.getAnimations({ subtree: true }).map(a => a.animationName ?? '?'));
  });
  console.log('animations right after click:', JSON.stringify(afterClick));

  await page.screenshot({ path: process.env.TEMP + '/gymtracker-shots/record-set-motion.png' });

  // full re-render of the tree: typing into reps input (oninput -> StateHasChanged)
  await page.waitForTimeout(600); // let mount animations finish
  await page.locator('input[data-weight="true"]').first().fill('60');
  const afterRerender = await page.evaluate(() => {
    const row = document.querySelectorAll('.set-row');
    return Array.from(row).map(r => r.getAnimations({ subtree: true }).length);
  });
  console.log('animations after re-render (expect all 0 — no restart):', JSON.stringify(afterRerender));

  // save-status exists (error state — no token) and has animation defined
  const saveStatus = await page.evaluate(() => {
    const el = document.querySelector('.save-status');
    return el ? getComputedStyle(el).animationName : null;
  });
  console.log('save-status animationName:', saveStatus);
  await ctx.close();
}

// --- scenario 2: reduced motion kills animations ---
{
  const { ctx, page } = await newPage('reduce');
  await page.goto(BASE + '/record', { waitUntil: 'domcontentloaded' });
  await page.getByText('Запись тренировки').first().waitFor({ state: 'visible', timeout: 30000 });
  await page.waitForTimeout(500);
  const durations = await page.evaluate(() => {
    const el = document.querySelector('.record-card') || document.querySelector('.card-dark');
    return el ? getComputedStyle(el).animationDuration : null;
  });
  console.log('reduced-motion: .card animation-duration (expect 0.01ms):', durations);
  await ctx.close();
}

console.log('console errors:', errors.length ? errors : 'нет');
await browser.close();
process.exit(errors.length ? 1 : 0);