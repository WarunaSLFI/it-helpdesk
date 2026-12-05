import { expect, test } from '@playwright/test';
import { createTicket, signIn, uniqueTitle } from './helpers';

test.describe('ticket lifecycle', () => {
  test('a user reports a problem, support fixes it, both see changes live', async ({ browser }) => {
    const user = await signIn(browser, 'User');
    const agent = await signIn(browser, 'Support agent');
    const title = uniqueTitle('Monitor flickers');

    // 1. The user opens a ticket.
    const id = await createTicket(user, title, 'Urgent');
    await expect(user.locator('.badge.status-Open')).toBeVisible();

    // 2. It appears in the agent's queue without a page reload.
    const row = agent.getByRole('link', { name: new RegExp(title) });
    await expect(row).toBeVisible();
    await expect(row.locator('.badge.prio-Urgent')).toBeVisible();

    // 3. The agent takes it and replies.
    await row.click();
    await agent.getByRole('button', { name: 'Assign to me' }).click();
    await agent.getByLabel('Reply or add a note').fill('On my way with a new cable.');
    await agent.getByRole('button', { name: 'Send' }).click();

    // 4. The user sees the reply and the assignee live.
    await expect(user.getByText('On my way with a new cable.')).toBeVisible();
    await expect(user.getByText('Alex Korhonen').first()).toBeVisible();

    // 5. The agent resolves it; the user's page follows.
    await agent.getByLabel('Status').selectOption('Resolved');
    await expect(user.locator('.badge.status-Resolved')).toBeVisible();
    await expect(user.getByRole('button', { name: 'Reopen ticket' })).toBeVisible();

    // 6. The history log tells the whole story.
    const history = agent.locator('.history');
    await expect(history).toContainText('changed assignee');
    await expect(history).toContainText('to Resolved');

    expect(id).toBeGreaterThan(0);
  });

  test('internal notes stay hidden from the user', async ({ browser }) => {
    const user = await signIn(browser, 'User');
    const agent = await signIn(browser, 'Support agent');
    const title = uniqueTitle('Cannot print');

    const id = await createTicket(user, title, 'Low');
    await agent.goto(`/tickets/${id}`);
    await agent.getByLabel('Reply or add a note').fill('Secret: printer driver is broken company-wide.');
    await agent.getByLabel('Internal note (only support can see it)').check();
    await agent.getByRole('button', { name: 'Send' }).click();
    await expect(agent.getByText('Internal note', { exact: true })).toBeVisible();

    await user.reload();
    await expect(user.getByRole('heading', { name: new RegExp(title) })).toBeVisible();
    await expect(user.getByText('Secret: printer driver')).toHaveCount(0);
  });

  test('a user cannot open somebody else’s ticket', async ({ browser }) => {
    const agent = await signIn(browser, 'Support agent');
    const id = await createTicket(agent, uniqueTitle('Agent-only ticket'));

    const user = await signIn(browser, 'User');
    await user.goto(`/tickets/${id}`);
    await expect(user.getByText("This ticket doesn't exist or you can't see it.")).toBeVisible();
  });
});
