import AxeBuilder from '@axe-core/playwright';
import { expect, test, type Page } from '@playwright/test';

// WCAG 2.1 A and AA rules.
const WCAG = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'];

interface DemoApp {
  applicationId: number;
  statusCode: string;
}

async function applicationId(page: Page, status = 'InReview'): Promise<number> {
  const data = await (await page.request.get('demo-data.json')).json();
  return (data.applications as DemoApp[]).find((a) => a.statusCode === status)!.applicationId;
}

async function expectNoViolations(page: Page) {
  const results = await new AxeBuilder({ page }).withTags(WCAG).analyze();
  const summary = results.violations.map((v) => `${v.id} (${v.impact}): ${v.nodes.length} node(s) - ${v.help}`);
  expect(summary, summary.join('\n')).toEqual([]);
}

async function loaded(page: Page) {
  await expect(page.locator('h1')).toBeVisible();
  await expect(page.getByText(/^\s*Loading/)).toHaveCount(0);
}

const pages = [
  { name: 'applications list', path: 'applications' },
  { name: 'applications list, empty result', path: 'applications?search=Zzzz' },
  { name: 'case aging report', path: 'reports/case-aging' },
  { name: 'about', path: 'about' },
];

for (const p of pages) {
  test(`${p.name} has no WCAG 2.1 AA violations`, async ({ page }) => {
    await page.goto(p.path);
    await loaded(page);
    await expectNoViolations(page);
  });
}

test('application detail has no WCAG 2.1 AA violations', async ({ page }) => {
  await page.goto(`applications/${await applicationId(page)}`);
  await loaded(page);
  await expectNoViolations(page);
});

test('application detail with the error summary showing has no WCAG 2.1 AA violations', async ({ page }) => {
  await page.goto(`applications/${await applicationId(page)}`);
  await loaded(page);
  await page.getByLabel(/^Denied/).check();
  await page.getByRole('button', { name: 'Change status' }).click();
  await expect(page.locator('.error-summary')).toBeFocused();
  await expect(page.getByLabel(/^Note/)).toHaveAttribute('aria-invalid', 'true');
  await expectNoViolations(page);
});

test('application detail after a concurrency conflict has no WCAG 2.1 AA violations', async ({ page }) => {
  await page.goto(`applications/${await applicationId(page)}`);
  await loaded(page);
  await page.getByText('Demo: try the concurrency check').click();
  await page.getByRole('button', { name: 'Simulate another caseworker saving' }).click();
  await page.getByLabel(/^Approved/).check();
  await page.getByRole('button', { name: 'Change status' }).click();
  await expect(page.getByRole('button', { name: 'Reload application' })).toBeVisible();
  await expectNoViolations(page);
});

test('case aging report with a validation error has no WCAG 2.1 AA violations', async ({ page }) => {
  await page.goto('reports/case-aging');
  await loaded(page);
  await page.getByLabel('Submitted from').fill('2020-01-01');
  await page.getByRole('button', { name: 'Run report' }).click();
  await expect(page.locator('#report-errors')).toBeFocused();
  await expectNoViolations(page);
});
