// UI-проверка карточки графика упражнения (тикет 03 карты «График упражнений»).
// GitHub не доступен агенту — api.github.com мокается на месте (Contents API:
// листинг data/, 404 на снапшот, файлы тренировкой base64, PUT снапшота — 200).
// Демо-история детерминирована (LCG, как ProtoChartData.DemoSets прототипа):
// ~год, жим 60→90 кг, провал 6,5 недель.
// Запуск: node .scratch/exercise-chart/verify-chart.mjs  (из корня репозитория)
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';
const require = createRequire(pathToFileURL('.claude/skills/run-gymtracker/').href);
const { chromium } = require('playwright');

const BASE = 'http://localhost:5264';
const SHOTS = `${process.env.TEMP ?? '/tmp'}/gymtracker-shots`;
const browser = await chromium.launch({ channel: 'msedge', headless: true });
const errors = [];
const checks = [];
const check = (name, ok) => { checks.push([name, ok]); console.log(`${ok ? 'PASS' : 'FAIL'} ${name}`); };

// ---- демо-история (детерминированная, LCG-сид 42 — формула прототипа) ----
function demoWorkouts(scenario) {
  const today = new Date();
  const files = [];
  let n = 0;
  const push = (date, exercises) => {
    const iso = date.toISOString().slice(0, 10);
    files.push({ name: `data/${iso}-${n++}.json`, workout: { date: date.toISOString(), exercises } });
  };
  const mk = (name, sets) => ({ name, sets: sets.map(([weight, reps]) => ({ weight, reps })) });

  if (scenario === 'one') {
    push(today, [mk('Жим лёжа', [[90, 5]]), mk('Пустое упражнение', [])]);
  } else if (scenario === 'empty') {
    const old = new Date(today); old.setDate(old.getDate() - 400);
    push(old, [mk('Жим лёжа', [[60, 8]])]);
  } else {
    let seed = 42;
    for (let ago = 370; ago >= 0; ago--) {
      if (ago % 4 === 1 || (ago >= 150 && ago <= 195)) continue; // отдых / провал
      seed = (seed * 1103515245 + 12345) & 0x7fffffff;
      const progress = (370 - ago) / 370.0;
      const weight = 60 + Math.round(progress * 30 / 2.5) * 2.5 + (((seed >> 8) % 3) - 1) * 2.5;
      const reps = 4 + ((seed >> 4) % 4);
      const setCount = 3 + (seed % 2);
      const date = new Date(today); date.setDate(date.getDate() - ago);
      const sets = [];
      for (let s = 0; s < setCount; s++) sets.push([weight, reps - (s % 2)]);
      // два написания одного упражнения — проверка склейки имён (User Story 17)
      push(date, [mk(ago % 8 === 0 ? 'жим лежа' : 'Жим лёжа', sets)]);
    }
    push(today, [mk('Пустое упражнение', [])]); // упражнение без подходов
  }
  return files;
}

async function mockGithub(ctx, files) {
  const listing = files.map((f, i) => ({ name: f.name.slice(5), path: f.name, sha: `sha${i}` }));
  // валидный снапшот (без 404 — браузер логирует «Failed to load resource»):
  // workouts в порядке манифеста (сортировка path, Ordinal === дефолтная JS-сортировка)
  const byPath = new Map(files.map((f, i) => [f.name, f.workout]));
  const ordered = [...listing].sort((a, b) => (a.path < b.path ? -1 : 1));
  const snapshot = {
    count: ordered.length,
    workouts: ordered.map(e => byPath.get(e.path)),
    manifest: Object.fromEntries(ordered.map(e => [e.path, e.sha])),
  };
  await ctx.route('https://api.github.com/**', async (route) => {
    const url = new URL(route.request().url());
    const p = url.pathname;
    if (route.request().method() === 'PUT') {
      return route.fulfill({ status: 200, contentType: 'application/json', body: '{"content":{}}' });
    }
    if (p.endsWith('/contents/data')) {
      return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(listing) });
    }
    if (p.endsWith('/contents/data/snapshots/latest.json')) {
      // Contents API отдаёт файл как {content: base64} — TryGetSnapshotAsync ждёт конверт
      return route.fulfill({ status: 200, contentType: 'application/json',
        body: JSON.stringify({ content: Buffer.from(JSON.stringify(snapshot)).toString('base64') }) });
    }
    const file = files.find(f => p.endsWith('/contents/' + f.name));
    if (file) {
      const content = Buffer.from(JSON.stringify(file.workout)).toString('base64');
      return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ content }) });
    }
    return route.fulfill({ status: 404, contentType: 'application/json', body: '{"message":"Not Found"}' });
  });
}

async function session(theme, width = 390, scenario) {
  const ctx = await browser.newContext({ viewport: { width, height: 844 } });
  const page = await ctx.newPage();
  page.on('console', m => { if (m.type() === 'error') errors.push(m.text()); });
  page.on('pageerror', e => errors.push(String(e)));
  await ctx.addInitScript(([t, w]) => {
    localStorage.setItem('gymtracker.theme', t);
    localStorage.setItem('gymtracker.token', 'fake-token');
    localStorage.setItem('gymtracker.owner', 'owner');
    localStorage.setItem('gymtracker.repo', 'repo');
    localStorage.setItem('gymtracker.branch', 'main');
  }, [theme ?? 'dark', width]);
  await mockGithub(ctx, demoWorkouts(scenario));
  await page.goto(`${BASE}/exercises`, { waitUntil: 'domcontentloaded' });
  await page.getByText('Жим лёжа').first().waitFor({ state: 'visible', timeout: 60000 });
  await page.getByText('Жим лёжа').first().click();
  await page.locator('.pc-plot').waitFor({ state: 'visible', timeout: 30000 });
  return { ctx, page };
}

async function shot(page, name) {
  await page.screenshot({ path: `${SHOTS}/${name}.png`, clip: { x: 0, y: 0, width: 390, height: 700 } });
  console.log('shot ->', name);
}

// ---- 1. тёмная тема: карточка, контролы, кроссхейр, смена Метрики/Периода ----
{
  const { ctx, page } = await session(null);
  check('тёмная: герой-значение крупным шрифтом',
    await page.locator('.pc-hero-value').evaluate(el => getComputedStyle(el).fontSize) === '24px');
  check('тёмная: точка = день, точек больше одной', await page.locator('.pc-dot').count() > 5);
  check('тёмная: подписи min/max оси Y и краевых дат',
    (await page.locator('svg text.pc-axis').allTextContents()).length === 4);
  await shot(page, 'chart-dark');

  const heroBefore = await page.locator('.pc-hero-value').textContent();
  const subBefore = await page.locator('.pc-hero-sub').textContent();
  const box = await page.locator('.pc-plot').boundingBox();
  await page.mouse.move(box.x + box.width * 0.3, box.y + box.height / 2);
  await page.mouse.down();
  await page.mouse.move(box.x + box.width * 0.45, box.y + box.height / 2, { steps: 5 });
  await page.waitForTimeout(300);
  check('кроссхейр: пунктирная вертикаль появилась', await page.locator('.pc-cross').count() === 1);
  check('кроссхейр: герой показывает день под пальцем',
    (await page.locator('.pc-hero-value').textContent()) !== heroBefore);
  await shot(page, 'chart-crosshair');
  await page.mouse.up();
  await page.waitForTimeout(300);
  check('кроссхейр: отпускание — возврат к последнему дню',
    (await page.locator('.pc-hero-value').textContent()) === heroBefore &&
    (await page.locator('.pc-hero-sub').textContent()) === subBefore &&
    (await page.locator('.pc-cross').count()) === 0);

  await page.getByRole('button', { name: 'Повторы', exact: true }).click();
  await page.waitForTimeout(300);
  check('смена Метрики: герой в «повт»', (await page.locator('.pc-hero-value').textContent()).includes('повт'));
  const dotsAll = await page.locator('.pc-dot').count();
  await page.selectOption('.pc-select', '90');
  await page.waitForTimeout(300);
  check('смена Периода: дней за 3 мес меньше, чем за всё',
    await page.locator('.pc-dot').count() < dotsAll);
  await shot(page, 'chart-reps-90');
  await ctx.close();
}

// ---- 2. светлая тема ----
{
  const { ctx, page } = await session('light');
  check('светлая: тема применена',
    (await page.evaluate(() => document.documentElement.dataset.theme)) === 'light');
  await shot(page, 'chart-light');
  await ctx.close();
}

// ---- 3. 360 px: без горизонтального переполнения ----
{
  const { ctx, page } = await session(null, 360);
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth > window.innerWidth);
  check('360 px: без переполнения', !overflow);
  const segH = await page.locator('.pc-seg-btn').first().evaluate(el => el.getBoundingClientRect().height);
  const selH = await page.locator('.pc-select').evaluate(el => el.getBoundingClientRect().height);
  check('360 px: тач-области ≥ 38 px', segH >= 38 && selH >= 38);
  await shot(page, 'chart-360');
  await ctx.close();
}

// ---- краевые случаи ----
{
  // ---- 4. краевые случаи: 1 день и «Нет данных за период» ----
  {
    const { ctx, page } = await session(null, 390, 'one');
    check('1 день: точка без линии и area',
      (await page.locator('.pc-line').count()) === 0 &&
      (await page.locator('.pc-area').count()) === 0 &&
      (await page.locator('.pc-dot').count()) === 1);
    await shot(page, 'chart-one');
    await ctx.close();
  }
  {
    const { ctx, page } = await session(null, 390, 'empty');
    await page.selectOption('.pc-select', '90');
    await page.waitForTimeout(300);
    check('0 дней: «Нет данных за период», контролы видны',
      (await page.getByText('Нет данных за период').isVisible()) &&
      (await page.locator('.pc-select').isVisible()));
    await shot(page, 'chart-empty');
    await ctx.close();
  }
  // ---- 5. упражнение без подходов: график не рендерится ----
  {
    const { ctx, page } = await session(null);
    await page.getByText('← К списку').click(); // session() открыл упражнение — возвращаемся в список
    await page.getByText('Пустое упражнение').first().click();
    await page.getByText('Подходов по этому упражнению не записано').waitFor({ timeout: 10000 });
    check('без подходов: график не рендерится, старая ветка на месте',
      (await page.locator('.pc-plot').count()) === 0);
    await ctx.close();
  }
}

const failed = checks.filter(([, ok]) => !ok).length;
console.log(errors.length ? `errors:\n${errors.join('\n')}` : 'console errors: нет');
console.log(failed ? `FAILED checks: ${failed}` : 'все проверки пройдены');
process.exitCode = errors.length || failed ? 1 : 0;