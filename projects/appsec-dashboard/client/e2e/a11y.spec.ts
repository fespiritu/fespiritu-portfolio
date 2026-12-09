import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Page } from '@playwright/test';

// WCAG 2.1 A and AA rules (axe also runs its best-practice rules unless tags filter them out).
const WCAG = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'];

async function firstFindingId(page: Page): Promise<number> {
  const data = await (await page.request.get('demo-data.json')).json();
  return data.findings[0].summary.id;
}

async function expectNoViolations(page: Page) {
  const results = await new AxeBuilder({ page }).withTags(WCAG).analyze();
  const summary = results.violations.map((v) => `${v.id} (${v.impact}): ${v.nodes.length} node(s) - ${v.help}`);
  expect(summary, summary.join('\n')).toEqual([]);
}

async function loaded(page: Page) {
  await expect(page.locator('h1')).toBeVisible();
  await expect(page.getByText(/^Loading/)).toHaveCount(0);
}

const pages = [
  { name: 'dashboard', path: '' },
  { name: 'findings list', path: 'findings' },
  { name: 'import', path: 'import' },
  { name: 'risk model', path: 'risk-model' },
];

for (const p of pages) {
  test(`${p.name} has no WCAG 2.1 AA violations`, async ({ page }) => {
    await page.goto(p.path);
    await loaded(page);
    await expectNoViolations(page);
  });
}

test('finding detail has no WCAG 2.1 AA violations', async ({ page }) => {
  await page.goto(`findings/${await firstFindingId(page)}`);
  await loaded(page);
  await expectNoViolations(page);
});

test('an open triage dialog has no WCAG 2.1 AA violations', async ({ page }) => {
  await page.goto(`findings/${await firstFindingId(page)}`);
  await loaded(page);
  await page.locator('aside button').first().click();
  await expect(page.locator('dialog[open]')).toBeVisible();
  await expectNoViolations(page);
});
