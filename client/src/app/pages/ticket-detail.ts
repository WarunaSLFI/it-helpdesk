import { DatePipe } from '@angular/common';
import { Component, effect, inject, input, numberAttribute, resource, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, PRIORITIES, Priority, STATUSES, Status, TicketDetail, TicketUpdate, errorMessage } from '../core/api';
import { Auth } from '../core/auth';
import { AgoPipe, DuePipe, InitialsPipe, StatusPipe } from '../core/format';
import { Live } from '../core/live';

@Component({
  selector: 'app-ticket-detail',
  imports: [RouterLink, DatePipe, AgoPipe, DuePipe, StatusPipe, InitialsPipe],
  template: `
    <main class="page">
      <a routerLink="/tickets" class="small">← Back to tickets</a>

      @if (ticket.error()) {
        <p class="error top">This ticket doesn't exist or you can't see it.</p>
      } @else if (ticket.value(); as t) {
        <header class="head">
          <div class="row wrap">
            <span class="badge status-{{ t.status }}">{{ t.status | status }}</span>
            <span class="badge prio-{{ t.priority }}">{{ t.priority }}</span>
            <span class="muted small">{{ t.category }}</span>
          </div>
          <h1><span class="muted">#{{ t.id }}</span> {{ t.title }}</h1>
          <p class="muted small">
            Opened by {{ t.createdBy.name }} · {{ t.createdAt | ago }} ·
            @if (t.status === 'Resolved' || t.status === 'Closed') {
              done {{ t.resolvedAt ? (t.resolvedAt | ago) : '' }}
            } @else {
              <span [class.overdue]="t.isOverdue">{{ t.dueAt | due }}</span>
            }
          </p>
        </header>

        <div class="grid">
          <section class="stack">
            <article class="card pad">
              <p class="desc">{{ t.description }}</p>
            </article>

            <h2>Conversation</h2>
            @if (t.comments.length === 0) {
              <p class="muted small">No replies yet.</p>
            }
            @for (c of t.comments; track c.id) {
              <article class="card comment" [class.internal]="c.isInternal">
                <span class="avatar">{{ c.author.name | initials }}</span>
                <div class="body">
                  <div class="row wrap small">
                    <b>{{ c.author.name }}</b>
                    <span class="muted">{{ c.createdAt | ago }}</span>
                    @if (c.isInternal) { <span class="badge note">Internal note</span> }
                  </div>
                  <p>{{ c.body }}</p>
                </div>
              </article>
            }

            <form class="card pad stack" (submit)="reply($event)" novalidate>
              <label class="field">
                <span>{{ auth.isStaff() ? 'Reply or add a note' : 'Add a reply' }}</span>
                <textarea class="input" rows="3" maxlength="5000" [value]="draft()" (input)="draft.set(value($event))"></textarea>
              </label>
              <div class="row wrap">
                <button class="btn primary" [disabled]="busy() || !draft().trim()">Send</button>
                @if (auth.isStaff()) {
                  <label class="row small check">
                    <input type="checkbox" [checked]="internal()" (change)="internal.set(checked($event))" />
                    Internal note (only support can see it)
                  </label>
                }
              </div>
            </form>
            @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
          </section>

          <aside class="stack">
            <section class="card pad stack">
              @if (auth.isStaff()) {
                <label class="field">
                  <span>Status</span>
                  <select class="input" [disabled]="busy()" (change)="update({ status: value($event) })">
                    @for (s of statuses; track s) { <option [value]="s" [selected]="s === t.status">{{ s | status }}</option> }
                  </select>
                </label>
                <label class="field">
                  <span>Priority</span>
                  <select class="input" [disabled]="busy()" (change)="update({ priority: value($event) })">
                    @for (p of priorities; track p) { <option [value]="p" [selected]="p === t.priority">{{ p }}</option> }
                  </select>
                </label>
                <label class="field">
                  <span>Assignee</span>
                  <select class="input" [disabled]="busy()" (change)="assign(value($event))">
                    <option value="" [selected]="!t.assignee">Unassigned</option>
                    @for (a of agents.value() ?? []; track a.id) { <option [value]="a.id" [selected]="a.id === t.assignee?.id">{{ a.name }}</option> }
                  </select>
                </label>
                @if (t.assignee?.id !== auth.user()?.id) {
                  <button class="btn" [disabled]="busy()" (click)="update({ assigneeId: auth.user()!.id })">Assign to me</button>
                }
              } @else {
                <div class="small">
                  <div class="muted">Handled by</div>
                  <b>{{ t.assignee?.name ?? 'Not assigned yet' }}</b>
                </div>
                @if (t.status === 'Resolved' || t.status === 'Closed') {
                  <button class="btn" [disabled]="busy()" (click)="update({ status: 'Open' })">Reopen ticket</button>
                } @else {
                  <button class="btn danger" [disabled]="busy()" (click)="update({ status: 'Closed' })">Close — it's fixed</button>
                }
              }
              <div class="small muted">Due {{ t.dueAt | date: 'd MMM, HH:mm' }}</div>
            </section>

            <section class="card pad">
              <h2>History</h2>
              <ul class="history small">
                <li><b>{{ t.createdBy.name }}</b> opened the ticket <span class="muted">· {{ t.createdAt | ago }}</span></li>
                @for (e of t.events; track e.id) {
                  <li>
                    <b>{{ e.actor.name }}</b> changed {{ e.field.toLowerCase() }}
                    @if (e.oldValue) { from {{ label(e.field, e.oldValue) }} }
                    to {{ e.newValue ? label(e.field, e.newValue) : 'nobody' }}
                    <span class="muted">· {{ e.createdAt | ago }}</span>
                  </li>
                }
              </ul>
            </section>
          </aside>
        </div>
      } @else {
        <p class="muted top">Loading…</p>
      }
    </main>
  `,
  styles: `
    .top { margin-top: 16px; }
    .head { margin: 12px 0 20px; }
    .head h1 { margin: 8px 0 4px; }
    .grid { display: grid; grid-template-columns: 1fr 300px; gap: 20px; align-items: start; }
    .desc { margin: 0; white-space: pre-wrap; }
    .comment { display: flex; gap: 12px; padding: 14px 16px; }
    .comment p { margin: 4px 0 0; white-space: pre-wrap; }
    .comment .body { min-width: 0; flex: 1; }
    .comment.internal { background: #fffaeb; border-color: #f3dc9b; }
    .note { background: #f8e8b0; color: #7a5a00; }
    .check { color: var(--muted); cursor: pointer; }
    .history { list-style: none; padding: 0; margin: 10px 0 0; }
    .history li { padding: 6px 0; border-top: 1px solid var(--line); }
    @media (max-width: 860px) { .grid { grid-template-columns: 1fr; } aside { order: -1; } }
  `,
})
export class TicketDetailPage {
  private readonly api = inject(Api);
  protected readonly auth = inject(Auth);

  /** From the route: /tickets/:id */
  readonly id = input.required({ transform: numberAttribute });

  protected readonly statuses = STATUSES;
  protected readonly priorities = PRIORITIES;
  protected readonly draft = signal('');
  protected readonly internal = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected readonly ticket = resource({
    params: () => this.id(),
    loader: ({ params }) => this.api.ticket(params),
  });
  protected readonly agents = resource({
    params: () => (this.auth.isStaff() ? true : undefined),
    loader: () => this.api.agents(),
  });

  private readonly live = inject(Live);

  constructor() {
    // Someone else changed this ticket (a reply, a new status): show it without a page refresh.
    effect(() => {
      const change = this.live.lastChange();
      if (!change || (change.id !== 0 && change.id !== untracked(() => this.id()))) return;
      untracked(() => {
        if (!this.busy()) this.ticket.reload();
      });
    });
  }

  protected value<T = string>(event: Event): T {
    return (event.target as HTMLInputElement).value as T;
  }

  protected checked(event: Event) {
    return (event.target as HTMLInputElement).checked;
  }

  protected label(field: string, value: string) {
    return field === 'Status' ? new StatusPipe().transform(value as Status) : value;
  }

  protected assign(value: string) {
    return this.update(value ? { assigneeId: Number(value) } : { unassign: true });
  }

  protected update(change: TicketUpdate & { priority?: Priority }) {
    return this.save(() => this.api.updateTicket(this.id(), change));
  }

  protected async reply(event: Event) {
    event.preventDefault();
    const ok = await this.save(() => this.api.addComment(this.id(), this.draft(), this.internal()));
    if (ok) {
      this.draft.set('');
      this.internal.set(false);
    }
  }

  private async save(action: () => Promise<TicketDetail>): Promise<boolean> {
    this.busy.set(true);
    this.error.set('');
    try {
      this.ticket.set(await action());
      return true;
    } catch (err) {
      this.error.set(errorMessage(err));
      this.ticket.reload();
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}
