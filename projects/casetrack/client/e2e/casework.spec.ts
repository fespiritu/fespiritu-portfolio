import { expect, test, type Page } from '@playwright/test';

interface DemoApp {
  applicationId: number;
  statusCode: string;
}

async function applicationId(page: Page, status: string): Promise<number> {
  const data = await (await page.request.get('demo-data.json')).json();
  return (data.applications as DemoApp[]).find((a) => a.statusCode === status)!.applicationId;
}

test('skip link moves keyboard focus to the main content', async ({ page }) => {
  await page.goto('applications');
  await expect(page.locator('h1')).toBeVisible();
  await page.keyboard.press('Tab');
  await expect(page.getByRole('link', { name: 'Skip to main content' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.locator('#main')).toBeFocused();
});

test('navigation marks the current page and moves focus to the new heading', async ({ page }) => {
  await page.goto('applications');
  await expect(page.getByRole('link', { name: 'Applications', exact: true })).toHaveAttribute('aria-current', 'page');
  await page.getByRole('link', { name: 'Case aging report' }).click();
  await expect(page.locator('h1')).toHaveText('Case aging report');
  await expect(page.locator('h1')).toBeFocused();
  await expect(page).toHaveTitle('Case aging report · CaseTrack');
  await expect(page.getByRole('link', { name: 'Case aging report' })).toHaveAttribute('aria-current', 'page');
});

test('the demo banner is on every page', async ({ page }) => {
  for (const path of ['applications', 'reports/case-aging', 'about']) {
    await page.goto(path);
    await expect(page.getByRole('note')).toContainText('Demo data. Synthetic records answered in your browser');
  }
});

test('keyboard: filter, sort, open an application, fix a missing note, see the change announced', async ({ page }) => {
  await page.goto('applications');
  await expect(page.locator('tbody tr').first()).toBeVisible();

  // Filter: In review only.
  await page.getByLabel('Status').focus();
  await page.getByLabel('Status').selectOption('InReview');
  await page.getByRole('button', { name: 'Apply filters' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('status').filter({ hasText: /^Showing 1 to \d+ of \d+ applications/ })).toBeVisible();
  const statuses = await page.locator('tbody td:nth-child(5)').allInnerTexts();
  expect(new Set(statuses.map((s) => s.trim()))).toEqual(new Set(['In review']));

  // Sort by case number: aria-sort moves to that column only.
  const caseHeader = page.getByRole('columnheader', { name: /Case number/ });
  await expect(page.getByRole('columnheader', { name: /Submitted/ })).toHaveAttribute('aria-sort', 'descending');
  await caseHeader.getByRole('button').focus();
  await page.keyboard.press('Enter');
  await expect(caseHeader).toHaveAttribute('aria-sort', 'ascending');
  await expect(page.getByRole('columnheader', { name: /Submitted/ })).not.toHaveAttribute('aria-sort', /./);
  await expect(page.getByRole('status').filter({ hasText: /sorted by Case number ascending/ })).toBeVisible();
  await expect
    .poll(async () => {
      const numbers = (await page.locator('tbody td:nth-child(1)').allInnerTexts()).map((n) => n.trim());
      return numbers.join() === [...numbers].sort().join();
    })
    .toBe(true);

  // Open the first application.
  const firstLink = page.locator('tbody tr').first().getByRole('link');
  const caseNumber = (await firstLink.innerText()).trim();
  await firstLink.focus();
  await page.keyboard.press('Enter');
  await expect(page.locator('h1')).toContainText(caseNumber);
  await expect(page.locator('h1')).toBeFocused();

  // Denied needs a note: submit without one.
  await page.getByLabel(/^Denied/).focus();
  await page.keyboard.press('Space');
  await expect(page.getByLabel(/^Denied/)).toBeChecked();
  await page.getByRole('button', { name: 'Change status' }).focus();
  await page.keyboard.press('Enter');

  const summary = page.locator('.error-summary');
  await expect(summary).toBeFocused();
  await expect(summary).toHaveAttribute('role', 'alert');
  const note = page.getByLabel(/^Note/);
  await expect(note).toHaveAttribute('aria-invalid', 'true');
  await expect(note).toHaveAttribute('aria-describedby', 'note-hint note-error');

  // The summary link takes the keyboard to the field.
  await page.keyboard.press('Tab');
  await expect(summary.getByRole('link')).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(note).toBeFocused();
  await page.keyboard.type('Income is above the program limit for this household size.');
  await page.getByRole('button', { name: 'Change status' }).focus();
  await page.keyboard.press('Enter');

  await expect(page.getByRole('status').filter({ hasText: 'Status changed to Denied' })).toBeVisible();
  await expect(summary).toHaveCount(0);
  await expect(page.getByRole('table', { name: /Status changes/ })).toContainText('Income is above the program limit');
  await expect(page.getByRole('table', { name: /Status changes/ })).toContainText('Demo caseworker');
});

test('a note shorter than 10 characters is refused', async ({ page }) => {
  await page.goto(`applications/${await applicationId(page, 'InReview')}`);
  await page.getByLabel(/^Withdrawn/).check();
  await page.getByLabel(/^Note/).fill('too short');
  await page.getByRole('button', { name: 'Change status' }).click();
  await expect(page.locator('.error-summary')).toContainText('at least 10 characters');
});

test('only the allowed next statuses are offered, and a final status offers none', async ({ page }) => {
  await page.goto(`applications/${await applicationId(page, 'Submitted')}`);
  const options = page.getByRole('group', { name: 'New status' }).getByRole('radio');
  await expect(options).toHaveCount(2); // In review, Withdrawn
  await page.goto(`applications/${await applicationId(page, 'Approved')}`);
  await expect(page.getByText('is a final status')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Change status' })).toHaveCount(0);
});

test('a stale row version is refused with a Reload button that recovers', async ({ page }) => {
  await page.goto(`applications/${await applicationId(page, 'InReview')}`);
  await page.getByText('Demo: try the concurrency check').click();
  await page.getByRole('button', { name: 'Simulate another caseworker saving' }).click();
  await page.getByLabel(/^Approved/).check();
  await page.getByRole('button', { name: 'Change status' }).click();
  const summary = page.locator('.error-summary');
  await expect(summary).toBeFocused();
  await expect(summary).toContainText('changed by someone else');

  await summary.getByRole('button', { name: 'Reload application' }).click();
  await expect(summary).toHaveCount(0);
  await page.getByLabel(/^Approved/).check();
  await page.getByRole('button', { name: 'Change status' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Status changed to Approved' })).toBeVisible();
});

test('masked SSN is explained to screen reader users', async ({ page }) => {
  await page.goto(`applications/${await applicationId(page, 'InReview')}`);
  const ssn = page.locator('dd', { hasText: /XXX-XX-\d{4}/ });
  await expect(ssn).toContainText('SQL Server Dynamic Data Masking');
});

test('overdue filter shows only overdue applications, labelled in text', async ({ page }) => {
  await page.goto('applications');
  await page.getByLabel('Overdue only').check();
  await page.getByRole('button', { name: 'Apply filters' }).click();
  await expect(page.getByRole('status').filter({ hasText: /^Showing/ })).toBeVisible();
  const rows = page.locator('tbody tr');
  const count = await rows.count();
  expect(count).toBeGreaterThan(0);
  await expect(rows.filter({ hasText: 'Overdue' })).toHaveCount(count);
});

test('pagination has accessible names and moves through the results', async ({ page }) => {
  await page.goto('applications');
  const pager = page.getByRole('navigation', { name: 'Pagination, applications' });
  await expect(pager.getByRole('button', { name: 'Previous page' })).toBeDisabled();
  await pager.getByRole('button', { name: 'Next page' }).click();
  await expect(page.getByRole('status').filter({ hasText: /^Showing 26 to 50/ })).toBeVisible();
});

test('case aging report has a caption, row headers and a totals row', async ({ page }) => {
  await page.goto('reports/case-aging');
  const table = page.getByRole('table', { name: /Case aging for all offices/ });
  await expect(table).toBeVisible();
  await expect(table.locator('tbody th[scope="row"]').first()).toBeVisible();
  await expect(table.locator('tfoot th')).toHaveText('Total');

  await page.getByLabel('Office', { exact: true }).selectOption({ label: 'Harbor District Office' });
  await page.getByRole('button', { name: 'Run report' }).click();
  await expect(page.getByRole('table', { name: /Case aging for Harbor District Office/ })).toBeVisible();
  await expect(page.getByText('SQL Server Reporting Services and needs the local report server')).toBeVisible();
});
