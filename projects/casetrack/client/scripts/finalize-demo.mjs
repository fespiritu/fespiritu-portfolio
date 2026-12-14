// Turns a production build into the static GitHub Pages demo:
//  - config.json switches the app to demo mode (API answered in the browser from demo-data.json)
//  - 404.html = index.html, so deep links such as /applications/12 work on GitHub Pages
import { copyFileSync, existsSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

const dist = process.argv[2] ?? 'dist/client/browser';
if (!existsSync(join(dist, 'index.html'))) {
  console.error(`No build found in ${dist}. Run the demo build first.`);
  process.exit(1);
}

writeFileSync(join(dist, 'config.json'), JSON.stringify({ apiBaseUrl: '', demo: true }, null, 2) + '\n');
copyFileSync(join(dist, 'index.html'), join(dist, '404.html'));
console.log(`Demo build ready in ${dist} (demo mode on, 404.html fallback added).`);
