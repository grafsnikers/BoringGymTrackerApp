// Временный зонд: куда реально приводит goto http://localhost:5264/record. Не часть репозитория.
import { createRequire } from 'node:module';
const require = createRequire('C:/Users/user/source/repos/GymTrackerApp/.claude/skills/run-gymtracker/package.json');
const { chromium } = require('playwright');

const browser = await chromium.launch({ channel: 'msedge', headless: true });
const page = await (await browser.newContext({ viewport: { width: 390, height: 844 } })).newPage();
const resp = await page.goto('http://localhost:5264/record', { waitUntil: 'domcontentloaded' });
console.log('goto response status:', resp.status());
console.log('goto response url:', resp.url());
console.log('page.url() right after goto:', page.url());
const reqs = [];
page.on('request', r => reqs.push(r.url()));
await page.getByText('Запись тренировки', { exact: false }).first().waitFor({ state: 'visible', timeout: 30000 });
console.log('page.url() after render:', page.url());
console.log('baseURI:', await page.evaluate(() => document.baseURI));
console.log('location.href:', await page.evaluate(() => location.href));
console.log('manifest link href attr:', await page.evaluate(() => document.querySelector('link[rel="manifest"]')?.getAttribute('href')));
console.log('redirect chain seen by playwright:', reqs.slice(0, 5));
await browser.close();