import { Browser, Page, expect } from '@playwright/test';

export type DemoRole = 'User' | 'Support agent' | 'Admin';

/** Opens a fresh browser window (own cookies) and signs in with a demo account. */
export async function signIn(browser: Browser, role: DemoRole): Promise<Page> {
  const context = await browser.newContext();
  const page = await context.newPage();
  await page.goto('/login');
  await page.getByRole('button', { name: new RegExp(`^${role}`) }).click();
  await expect(page).toHaveURL(/\/tickets$/);
  // Wait for the live connection, so no update is missed.
  await expect(page.locator('.live.on')).toBeVisible();
  return page;
}

/** A title no other test run uses, so runs don't see each other's tickets. */
export function uniqueTitle(text: string) {
  return `${text} ${Date.now().toString(36)}`;
}

export async function createTicket(page: Page, title: string, priority = 'High') {
  await page.getByRole('link', { name: '+ New ticket' }).click();
  await page.getByLabel('Short title').fill(title);
  await page.getByLabel('Priority').selectOption(priority);
  await page.getByLabel('What happened?').fill('Created by the end-to-end test. Please ignore.');
  await page.getByRole('button', { name: 'Send ticket' }).click();
  await expect(page).toHaveURL(/\/tickets\/\d+$/);
  return Number(page.url().split('/').pop());
}
