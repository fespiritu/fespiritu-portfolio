// Builds the public demo's data from the REAL API, so the static site shows exactly what the
// full stack produced (seed data + imported real scans). Run with the API up:
//   node scripts/export-demo-data.mjs [http://localhost:5112]
// Writes client/public/demo-data.json and copies scans/results/*.sarif to client/public/scans/.
import { copyFileSync, mkdirSync, readdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const api = process.argv[2] ?? 'http://localhost:5112';
const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const get = async (path) => {
  const r = await fetch(api + path);
  if (!r.ok) throw new Error(`${path}: HTTP ${r.status}`);
  return r.json();
};

const lookups = await get('/api/lookups');
const policy = await get('/api/risk-policy');
const ids = [];
for (let page = 1; ; page++) {
  const r = await get(`/api/findings?openOnly=false&pageSize=100&page=${page}`);
  ids.push(...r.items.map((f) => f.id));
  if (page >= r.totalPages) break;
}
const findings = [];
for (const id of ids) findings.push(await get(`/api/findings/${id}`));

const out = join(root, 'client', 'public');
writeFileSync(join(out, 'demo-data.json'), JSON.stringify({ exportedAt: new Date().toISOString(), lookups, policy, findings }));

const scans = join(out, 'scans');
mkdirSync(scans, { recursive: true });
for (const f of readdirSync(join(root, 'scans', 'results')).filter((f) => f.endsWith('.sarif'))) {
  copyFileSync(join(root, 'scans', 'results', f), join(scans, f));
}
console.log(`demo-data.json: ${findings.length} findings, ${lookups.applications.length} applications`);
