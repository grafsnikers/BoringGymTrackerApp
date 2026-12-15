// Тикет 04 карты .scratch/ui-polish: проверка CSS stagger'а и reduced-motion.
// Без токена реальных карточек нет — инжектим .workout-card с тем же инлайн-делеем,
// что рендерит Razor (calc(var(--motion-fast) * min(i,5))), и читаем computed styles.
import { createRequire } from 'module';
const require = createRequire(new URL('../../.claude/skills/run-gymtracker/', import.meta.url));
const { chromium } = require('playwright');

const BASE = process.env.GYMTRACKER_URL || 'http://localhost:5264';

async function probe(page) {
  return page.evaluate(() => {
    const host = document.querySelector('#app') || document.body;
    const cards = [];
    for (let i = 0; i < 8; i++) {
      const el = document.createElement('div');
      el.className = 'card-dark workout-card';
      el.style.animationDelay = `calc(var(--motion-fast) * ${Math.min(i, 5)})`;
      host.appendChild(el);
      cards.push(el);
    }
    const cs = getComputedStyle(cards[0]);
    return {
      cardDelays: cards.map(el => getComputedStyle(el).animationDelay),
      cardAnim: { name: cs.animationName, duration: cs.animationDuration, fill: cs.animationFillMode },
      detailEnter: getComputedStyle(host.appendChild(Object.assign(document.createElement('div'), { className: 'detail-enter' }))).animationName,
      fadeIn: getComputedStyle(host.appendChild(Object.assign(document.createElement('div'), { className: 'fade-in' }))).animationName,
    };
  });
}

const browser = await chromium.launch({ channel: 'msedge' });
for (const [label, opts] of [['normal', {}], ['reduced', { reducedMotion: 'reduce' }]]) {
  const ctx = await browser.newContext({ viewport: { width: 390, height: 844 }, ...opts });
  const page = await ctx.newPage();
  await page.goto(BASE + '/history');
  await page.waitForSelector('.card-dark');
  console.log(label + ':', JSON.stringify(await probe(page)));
  await ctx.close();
}
await browser.close();