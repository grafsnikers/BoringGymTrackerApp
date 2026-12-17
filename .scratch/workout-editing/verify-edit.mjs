// Headless-прогон режима правки /history (tiket 04 карты .scratch/workout-editing).
// GitHub API моканется через page.route (токена у агента нет): листинг data/, 404 на
// снапшот, чтение и PUT файла тренировки. Запуск: node .scratch/workout-editing/verify-edit.mjs
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';
const SKILL = 'C:/Users/user/source/repos/GymTrackerApp/.claude/skills/run-gymtracker/';
const require = createRequire(pathToFileURL(SKILL).href);
const { chromium } = require('playwright');

const BASE = 'http://localhost:5264';
const SHOTS = `${process.env.TEMP ?? '/tmp'}/gymtracker-shots`;

const workout = (exercises) => JSON.stringify({
  date: '2026-12-15T00:00:00',
  exercises,
});
const ex = (name, sets) => ({ name, sets: sets.map(([w, r]) => ({ weight: w, reps: r })) });

const browser = await chromium.launch({ channel: 'msedge', headless: true });
const errors = [];

async function session(theme) {
  const ctx = await browser.newContext({ viewport: { width: 360, height: 780 } });
  const page = await ctx.newPage();
  page.on('console', m => { if (m.type() === 'error') errors.push(m.text()); });
  page.on('pageerror', e => errors.push(String(e)));
  page.on('dialog', d => d.accept()); // window.confirm на удалениях и «Отмене»
  await ctx.addInitScript(([t]) => {
    localStorage.setItem('gymtracker.theme', t);
    localStorage.setItem('gymtracker.token', 'fake-token');
    localStorage.setItem('gymtracker.owner', 'sv');
    localStorage.setItem('gymtracker.repo', 'gym');
    localStorage.setItem('gymtracker.branch', 'main');
  }, [theme ?? 'dark']);
  return { ctx, page };
}

// мок GitHub Contents API: состояние файла — в переменной current
function mockGithub(page) {
  const state = {
    current: workout([ex('Жим лёжа', [[60, 8], [60, 8], [65.5, 5]]), ex('Приседания', [[80, 5]])]),
    puts: [],
  };
  page.route('https://api.github.com/**', route => {
    const req = route.request();
    const url = req.url();
    const json = (body, status = 200) =>
      route.fulfill({ status, contentType: 'application/json', body: JSON.stringify(body) });
    if (url.includes('/contents/data?')) {
      return json([{ name: '2026-12-15-bench-press.json', path: 'data/2026-12-15-bench-press.json', type: 'file', sha: 's1' }]);
    }
    if (url.includes('/contents/data/snapshots/latest.json')) {
      // пустой снапшот — штатный случай «снапшота нет»: Count(0) != файлов(1)
      // даёт полный откат на пофайловое чтение; 404 здесь не мок-руем, чтобы
      // console errors в прогоне остались пустыми
      const snap = Buffer.from(JSON.stringify({ count: 0, workouts: [], manifest: {} }), 'utf8').toString('base64');
      return json({
        name: 'latest.json', path: 'data/snapshots/latest.json', sha: 'snap-sha', content: snap,
      });
    }
    if (url.includes('/contents/data/2026-12-15-bench-press.json')) {
      if (req.method() === 'PUT') {
        state.puts.push(req.postData());
        const payload = JSON.parse(req.postData());
        state.current = Buffer.from(payload.content, 'base64').toString('utf8');
        return json({ content: { sha: 's2' } }, 201);
      }
      return json({
        name: '2026-12-15-bench-press.json',
        path: 'data/2026-12-15-bench-press.json',
        sha: 's1',
        content: Buffer.from(state.current, 'utf8').toString('base64'),
      });
    }
    return route.fulfill({ status: 404, contentType: 'application/json', body: '{"message":"Not Found"}' });
  });
  return state;
}

async function open(page, query = 'date=2026-12-15') {
  await page.goto(`${BASE}/history?${query}`, { waitUntil: 'domcontentloaded' });
  await page.getByText('📅 15.12.2026').first().waitFor({ state: 'visible', timeout: 30000 });
}

const shot = (page, name) => page.screenshot({ path: `${SHOTS}/${name}.png`, fullPage: true });

// 1. Вход в режим, правка чисел, удаление сета с confirm, дубль имени, сохранение
{
  const { ctx, page } = await session('dark');
  const gh = mockGithub(page);
  await open(page);
  await page.getByRole('button', { name: 'Изменить' }).click();
  await page.getByText('Сохранить').waitFor();
  await shot(page, 'edit-mode-dark');

  await page.getByLabel('Вес подхода 2 «Жим лёжа», кг').fill('61');
  await page.getByLabel('Удалить подход 1 «Жим лёжа»').click(); // dialog: accept
  await page.getByLabel('Вес подхода 2 «Жим лёжа», кг').waitFor();

  // дубль имени: ошибка под полем + «Сохранить» заблокирован
  await page.getByLabel('Название упражнения 2').fill('Жим   ЛЁЖа');
  await page.getByText('Упражнение с таким именем уже есть в тренировке.').waitFor();
  await page.getByRole('button', { name: 'Сохранить' }).isDisabled().then(d => {
    if (!d) throw new Error('Сохранить не заблокирован при дубле имени');
  });
  await shot(page, 'edit-mode-invalid-dark');

  // исправляем имя и сохраняем
  await page.getByLabel('Название упражнения 2').fill('Приседания со штангой');
  await page.getByRole('button', { name: 'Сохранить' }).click();
  await page.getByText('Сохранено').waitFor({ timeout: 15000 });
  await page.getByRole('button', { name: 'Изменить' }).waitFor(); // вышли из режима
  if (gh.puts.length !== 1) throw new Error(`PUT не один: ${gh.puts.length}`);
  const saved = JSON.parse(Buffer.from(JSON.parse(gh.puts[0]).content, 'base64').toString('utf8'));
  if (saved.exercises[0].name !== 'Жим лёжа' || saved.exercises[0].sets.length !== 2
      || saved.exercises[0].sets[0].weight !== 61
      || saved.exercises[1].name !== 'Приседания со штангой') {
    throw new Error('PUT-тело не соответствует правкам: ' + gh.puts[0]);
  }
  await ctx.close();
}

// 2. Светлая тема + удаление последнего упражнения (пустая карточка)
{
  const { ctx, page } = await session('light');
  mockGithub(page);
  await open(page);
  await page.getByRole('button', { name: 'Изменить' }).click();
  await page.getByLabel('Удалить упражнение «Приседания»').click();
  await page.getByLabel('Удалить упражнение «Жим лёжа»').click();
  await page.getByText('В этой тренировке не было упражнений.').waitFor();
  await shot(page, 'edit-mode-empty-light');
  const saveDisabled = await page.getByRole('button', { name: 'Сохранить' }).isDisabled();
  if (saveDisabled) throw new Error('Сохранить заблокирован на пустой карточке');
  await page.getByRole('button', { name: 'Сохранить' }).click();
  await page.getByText('Сохранено').waitFor({ timeout: 15000 });
  // после сохранения нуль упражнений: «Изменить» не показывается
  if (await page.getByRole('button', { name: 'Изменить' }).count()) {
    throw new Error('«Изменить» показана при нуле упражнений');
  }
  await ctx.close();
}

// 3. Отмена с несохранёнными правками — confirm, черновик сброшен
{
  const { ctx, page } = await session('dark');
  mockGithub(page);
  await open(page);
  await page.getByRole('button', { name: 'Изменить' }).click();
  await page.getByLabel('Вес подхода 1 «Жим лёжа», кг').fill('99'); // правка без сохранения
  await page.getByRole('button', { name: 'Отмена' }).click(); // dialog: accept
  await page.getByRole('button', { name: 'Изменить' }).waitFor();
  await page.getByRole('button', { name: 'Изменить' }).click();
  const weight = await page.getByLabel('Вес подхода 1 «Жим лёжа», кг').inputValue();
  if (weight !== '60') throw new Error('Отмена не сбросила черновик: ' + weight);
  await ctx.close();
}

await browser.close();
console.log(errors.length ? `errors:\n${errors.join('\n')}` : 'console errors: нет');
process.exitCode = errors.length ? 1 : 0;