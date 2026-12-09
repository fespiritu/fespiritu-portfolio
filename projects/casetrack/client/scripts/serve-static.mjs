// Minimal static server for the demo build, mounted under the same path GitHub Pages uses.
// No dependencies: used by the Playwright tests and for a local look at the demo.
//   node scripts/serve-static.mjs [dir] [port] [basePath]
import { createServer } from 'node:http';
import { readFile, stat } from 'node:fs/promises';
import { extname, join, normalize, resolve } from 'node:path';

const root = resolve(process.argv[2] ?? 'dist/client/browser');
const port = Number(process.argv[3] ?? 4310);
const base = process.argv[4] ?? '/fespiritu-portfolio/casetrack/';

const types = {
  '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css',
  '.json': 'application/json', '.sarif': 'application/json', '.ico': 'image/x-icon',
  '.pdf': 'application/pdf', '.svg': 'image/svg+xml', '.png': 'image/png', '.txt': 'text/plain',
};

createServer(async (req, res) => {
  const url = new URL(req.url ?? '/', 'http://localhost');
  if (!url.pathname.startsWith(base)) {
    res.writeHead(302, { Location: base }).end();
    return;
  }
  const relative = normalize(decodeURIComponent(url.pathname.slice(base.length))).replace(/^([/\\])+/, '');
  const file = join(root, relative === '.' || relative === '' ? 'index.html' : relative);
  if (!file.startsWith(root)) {
    res.writeHead(400).end();
    return;
  }
  try {
    const info = await stat(file);
    if (!info.isFile()) throw new Error('not a file');
    res.writeHead(200, { 'Content-Type': types[extname(file)] ?? 'application/octet-stream' }).end(await readFile(file));
  } catch {
    // Same behaviour as GitHub Pages: unknown paths get 404.html, which boots the app.
    res.writeHead(404, { 'Content-Type': types['.html'] }).end(await readFile(join(root, '404.html')));
  }
}).listen(port, () => console.log(`Demo at http://localhost:${port}${base}`));
