import { expect, test, type Page } from '@playwright/test';

async function newFindingId(page: Page): Promise<number> {
  const data = await (await page.request.get('demo-data.json')).json();
  return data.findings.find((f: { summary: { status: string } }) => f.summary.status === 'New').summary.id;
}

test('skip link moves keyboard focus to the main content', async ({ page }) => {
  await page.goto('');
  await expect(page.locator('h1')).toBeVisible();
  await page.keyboard.press('Tab');
  await expect(page.getByRole('link', { name: 'Skip to main content' })).toBeFocused();
  await page.keyboard.press('Enter');
  await expect(page.locator('#main')).toBeFocused();
});

test('navigating moves focus to the new page heading', async ({ page }) => {
  await page.goto('');
  await expect(page.locator('h1')).toBeVisible();
  await page.getByRole('link', { name: 'Findings', exact: true }).click();
  await expect(page.locator('h1')).toHaveText('Findings');
  await expect(page.locator('h1')).toBeFocused();
});

test('findings table sorts from the keyboard and reports it with aria-sort', async ({ page }) => {
  await page.goto('findings');
  const cvss = page.getByRole('columnheader', { name: /CVSS/ });
  // Only the sorted column carries aria-sort (ARIA practice); the default sort is Priority.
  await expect(page.getByRole('columnheader', { name: /Priority/ })).toHaveAttribute('aria-sort', 'descending');
  await expect(cvss).not.toHaveAttribute('aria-sort', /./);
  await cvss.getByRole('button').focus();
  await page.keyboard.press('Enter');
  await expect(cvss).toHaveAttribute('aria-sort', /descending|ascending/);
  await expect(page.getByRole('status').filter({ hasText: /sorted by CVSS/i })).toBeVisible();
});

test('the default sort puts priority level first, so a floored High is never below a Medium', async ({ page }) => {
  await page.goto('findings');
  await expect(page.locator('tbody tr').first()).toBeVisible();
  const order = { Critical: 4, High: 3, Medium: 2, Low: 1 } as Record<string, number>;
  const levels = await page.locator('tbody tr td:nth-child(5) .badge').allInnerTexts();
  const ranks = levels.map((l) => order[l.trim()]);
  expect(ranks).toEqual([...ranks].sort((a, b) => b - a));
});

test('validate a new finding, then create its ticket', async ({ page }) => {
  await page.goto(`findings/${await newFindingId(page)}`);
  await page.getByRole('button', { name: 'Validate (true positive)' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('textbox').fill('Reproduced: input reaches the sink unencoded.');
  await dialog.getByRole('button', { name: 'Validate (true positive)' }).click();

  await expect(page.getByText('Status is now Validated')).toBeVisible();
  await expect(page.locator('aside')).toContainText('New → Validated');

  await page.getByRole('button', { name: 'Create ticket' }).click();
  await expect(page.getByRole('heading', { name: /^Ticket WI-\d+/ })).toBeVisible();
});

test('a false positive needs a real justification', async ({ page }) => {
  await page.goto(`findings/${await newFindingId(page)}`);
  await page.getByRole('button', { name: 'Mark false positive' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('textbox').fill('not real');
  await dialog.getByRole('button', { name: 'Mark false positive' }).click();
  await expect(dialog.getByText(/at least 20 characters/)).toBeVisible();
  await expect(dialog.getByRole('textbox')).toHaveAttribute('aria-invalid', 'true');

  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
  await expect(page.getByRole('button', { name: 'Mark false positive' })).toBeFocused();
});
