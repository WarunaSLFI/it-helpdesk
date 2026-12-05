import { expect, test } from '@playwright/test';
import { signIn } from './helpers';

test.describe('reports', () => {
  test('staff see charts for the chosen period', async ({ browser }) => {
    const admin = await signIn(browser, 'Admin');
    await admin.getByRole('link', { name: 'Reports' }).click();

    await expect(admin.getByRole('heading', { name: 'Reports' })).toBeVisible();
    await expect(admin.getByText('SLA met', { exact: true })).toBeVisible();

    // One day column per day in the period.
    await expect(admin.locator('app-daily-chart .hit')).toHaveCount(14);
    await admin.getByRole('tab', { name: '7 days' }).click();
    await expect(admin.locator('app-daily-chart .hit')).toHaveCount(7);

    // The same numbers are available as a table.
    await admin.getByRole('button', { name: 'Show as table' }).click();
    await expect(admin.locator('table tbody tr')).toHaveCount(7);

    for (const section of ['SLA met by priority', 'Open tickets by category', 'Workload']) {
      await expect(admin.getByRole('heading', { name: section })).toBeVisible();
    }
  });

  test('users have no reports page', async ({ browser }) => {
    const user = await signIn(browser, 'User');
    await expect(user.getByRole('link', { name: 'Reports' })).toHaveCount(0);

    await user.goto('/reports');
    await expect(user).toHaveURL(/\/tickets$/);
  });
});
