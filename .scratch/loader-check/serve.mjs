// Статический сервер для проверки сплэш-лоадера: раздаёт актуальный wwwroot
// проекта (index.html + css) без dotnet-сервера, который держит порт 5264.
// Запуск: node serve.mjs [port]   (по умолчанию 5299)
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { join, extname, normalize } from 'node:path';

const root = 'C:/Users/user/source/repos/GymTrackerApp/src/GymTracker/wwwroot';
const port = Number(process.argv[2] || 5299);
const mime = {
    '.html': 'text/html; charset=utf-8',
    '.css': 'text/css; charset=utf-8',
    '.js': 'text/javascript; charset=utf-8',
    '.mjs': 'text/javascript; charset=utf-8',
    '.json': 'application/json; charset=utf-8',
    '.webmanifest': 'application/manifest+json; charset=utf-8',
    '.png': 'image/png',
    '.svg': 'image/svg+xml',
    '.ico': 'image/x-icon',
};

createServer(async (req, res) => {
    const urlPath = decodeURIComponent(new URL(req.url, 'http://localhost').pathname);
    const rel = urlPath === '/' ? 'index.html' : urlPath.replace(/^\/+/, '');
    const file = join(root, normalize(rel));
    if (!file.startsWith(normalize(root))) { res.writeHead(403); res.end(); return; }
    try {
        const body = await readFile(file);
        res.writeHead(200, { 'Content-Type': mime[extname(file)] || 'application/octet-stream' });
        res.end(body);
    } catch {
        res.writeHead(404); res.end('not found');
    }
}).listen(port, () => console.log(`serving ${root} on http://localhost:${port}`));