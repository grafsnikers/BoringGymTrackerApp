// GymTracker run-skill driver: headless Edge (Playwright) + GymTracker на localhost:5264.
//
//   node driver.mjs <команда> [аргументы...]
//
// Команды (можно несколько подряд, выполняются слева направо в одной сессии браузера):
//   nav <путь|url>        — перейти на страницу (путь отнесётся к базовому адресу)
//   expect <текст>        — ждать появления текста на странице (таймаут 30 с)
//   click <текст>         — тапнуть по первому элементу с этим текстом (кнопка/ссылка)
//   fill <селектор> <текст> — заполнить поле ввода
//   theme                 — вывести data-theme <html> и gymtracker.theme из localStorage
//   errors                — вывести собранные ошибки консоли ( exit 1 если были)
//   shot <имя>            — скриншот в $GYMTRACKER_SHOTS (по умолчанию %TEMP%/gymtracker-shots)
//
// Пример representative-флоу (тёмная тема -> светлая):
//   node driver.mjs nav /record expect "Запись" shot record-dark \
//                    nav /settings click "Светлая" expect "Сохраняется" theme shot settings-light errors
import { chromium } from 'playwright';

const BASE = process.env.GYMTRACKER_URL ?? 'http://localhost:5264';
const SHOTS = process.env.GYMTRACKER_SHOTS
  ?? `${process.env.TEMP ?? '/tmp'}/gymtracker-shots`;

const args = process.argv.slice(2);
if (args.length === 0) {
  console.error('driver.mjs: нет команд. См. комментарии в шапке файла.');
  process.exit(2);
}

const browser = await chromium.launch({ channel: 'msedge', headless: true });
const page = await (await browser.newContext({ viewport: { width: 390, height: 844 } })).newPage();
const consoleErrors = [];
page.on('console', m => { if (m.type() === 'error') consoleErrors.push(m.text()); });
page.on('pageerror', e => consoleErrors.push(String(e)));
page.on('response', r => {
  if (r.status() >= 400) consoleErrors.push(`HTTP ${r.status()} ${r.url()}`);
});

try {
  for (let i = 0; i < args.length; i++) {
    const cmd = args[i];
    const arg = args[i + 1];
    switch (cmd) {
      case 'nav': {
        const url = arg.startsWith('http') ? arg : BASE + (arg.startsWith('/') ? arg : '/' + arg);
        await page.goto(url, { waitUntil: 'domcontentloaded' });
        console.log(`nav -> ${url}`);
        i++;
        break;
      }
      case 'expect':
        await page.getByText(arg, { exact: false }).first().waitFor({ state: 'visible', timeout: 30000 });
        console.log(`expect ok: ${arg}`);
        i++;
        break;
      case 'click':
        await page.getByRole('button', { name: arg }).or(page.getByRole('link', { name: arg })).first().click({ timeout: 10000 });
        console.log(`click ok: ${arg}`);
        i++;
        break;
      case 'fill':
        await page.locator(arg).first().fill(args[i + 2]);
        console.log(`fill ok: ${arg} = ${args[i + 2]}`);
        i += 2;
        break;
      case 'theme': {
        const theme = await page.evaluate(() => ({
          dataTheme: document.documentElement.getAttribute('data-theme'),
          stored: localStorage.getItem('gymtracker.theme'),
        }));
        console.log(`theme: data-theme=${theme.dataTheme} localStorage=${theme.stored}`);
        break;
      }
      case 'errors':
        if (consoleErrors.length) {
          console.log('console errors:');
          for (const e of consoleErrors) console.log('  ' + e);
        } else {
          console.log('console errors: нет');
        }
        break;
      case 'shot': {
        const file = `${SHOTS}/${arg}.png`;
        await page.screenshot({ path: file, fullPage: true });
        console.log(`shot -> ${file}`);
        i++;
        break;
      }
      default:
        console.error(`driver.mjs: неизвестная команда "${cmd}"`);
        process.exitCode = 2;
        i = args.length;
    }
  }
} finally {
  if (consoleErrors.length) process.exitCode = 1;
  await browser.close();
}