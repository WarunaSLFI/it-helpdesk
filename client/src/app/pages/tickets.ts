import { Component, computed, effect, inject, resource, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, PRIORITIES, TicketFilters } from '../core/api';
import { Auth } from '../core/auth';
import { AgoPipe, DuePipe, StatusPipe } from '../core/format';
import { Live } from '../core/live';

/** Dashboard: numbers at the top, then the ticket queue with filters. */
@Component({
  selector: 'app-tickets',
  imports: [RouterLink, AgoPipe, DuePipe, StatusPipe],
  template: `
    <main class="page stack">
      <div class="row wrap">
        <div>
          <h1>{{ auth.isStaff() ? 'Ticket queue' : 'My tickets' }}</h1>
          <p class="muted">{{ auth.isStaff() ? 'All tickets, the most urgent first.' : 'Everything you have reported to IT.' }}</p>
        </div>
        <span class="spacer"></span>
        <a class="btn primary" routerLink="/tickets/new">+ New ticket</a>
      </div>

      @if (stats.value(); as s) {
        <div class="stats">
          <div class="card stat"><span class="muted small">Active</span><b>{{ s.active }}</b></div>
          <div class="card stat" [class.alert]="s.overdue > 0"><span class="muted small">Overdue</span><b>{{ s.overdue }}</b></div>
          @if (auth.isStaff()) {
            <div class="card stat"><span class="muted small">Unassigned</span><b>{{ s.unassigned }}</b></div>
            <div class="card stat"><span class="muted small">Assigned to me</span><b>{{ s.assignedToMe }}</b></div>
          } @else {
            <div class="card stat"><span class="muted small">Resolved (7 days)</span><b>{{ s.resolvedLast7Days }}</b></div>
            <div class="card stat"><span class="muted small">Avg. fix time</span><b>{{ s.avgResolutionHours ?? '–' }}<small> h</small></b></div>
          }
        </div>
      }

      <section class="card">
        <div class="filters">
          <div class="seg" role="tablist" aria-label="Show">
            @for (v of views; track v.value) {
              <button role="tab" [class.on]="filters().view === v.value" [attr.aria-selected]="filters().view === v.value" (click)="set({ view: v.value })">
                {{ v.label }}
              </button>
            }
          </div>
          <input class="input search" type="search" placeholder="Search title or #id" [value]="search()" (input)="onSearch($event)" />
          <select class="input" aria-label="Priority" (change)="set({ priority: pick($event) })">
            <option value="">All priorities</option>
            @for (p of priorities; track p) { <option [value]="p" [selected]="p === filters().priority">{{ p }}</option> }
          </select>
          @if (auth.isStaff()) {
            <select class="input" aria-label="Assignee" (change)="set({ assignee: pick($event) })">
              <option value="">Anyone</option>
              <option value="me">Assigned to me</option>
              <option value="unassigned">Unassigned</option>
            </select>
          }
        </div>

        @if (tickets.isLoading() && !tickets.hasValue()) {
          <p class="empty muted">Loading tickets…</p>
        } @else if (tickets.error()) {
          <p class="empty error">Could not load tickets.</p>
        } @else if (list().length === 0) {
          <p class="empty muted">No tickets here. 🎉</p>
        } @else {
          <ul class="list">
            @for (t of list(); track t.id) {
              <li>
                <a [routerLink]="['/tickets', t.id]" class="item">
                  <div class="main">
                    <div class="row wrap title-row">
                      <span class="id">#{{ t.id }}</span>
                      <span class="title">{{ t.title }}</span>
                    </div>
                    <div class="meta muted small">
                      {{ t.category }} · by {{ t.createdBy.name }} · updated {{ t.updatedAt | ago }}
                      @if (t.commentCount) { · 💬 {{ t.commentCount }} }
                    </div>
                  </div>
                  <div class="side">
                    <span class="badge prio-{{ t.priority }}">{{ t.priority }}</span>
                    <span class="badge status-{{ t.status }}">{{ t.status | status }}</span>
                    <span class="small due" [class.overdue]="t.isOverdue">
                      @if (t.status === 'Resolved' || t.status === 'Closed') { done } @else { {{ t.dueAt | due }} }
                    </span>
                    <span class="small muted who">{{ t.assignee?.name ?? 'Unassigned' }}</span>
                  </div>
                </a>
              </li>
            }
          </ul>
        }
      </section>
    </main>
  `,
  styles: `
    .stats { display: grid; grid-template-columns: repeat(4, 1fr); gap: 12px; }
    .stat { padding: 14px 16px; display: flex; flex-direction: column; }
    .stat b { font-size: 26px; font-weight: 900; }
    .stat small { font-size: 14px; color: var(--muted); font-weight: 400; }
    .stat.alert { border-color: #f3b4b4; background: var(--danger-soft); }
    .stat.alert b { color: var(--danger); }
    .filters { display: flex; flex-wrap: wrap; gap: 8px; padding: 12px; border-bottom: 1px solid var(--line); }
    .filters .input { width: auto; padding-top: 7px; padding-bottom: 7px; font-size: 14px; }
    .search { flex: 1; min-width: 180px; }
    .seg { display: flex; gap: 2px; background: #eef1f6; padding: 3px; border-radius: var(--radius); }
    .seg button { font: inherit; font-size: 14px; font-weight: 700; border: 0; background: transparent; padding: 6px 12px; border-radius: 4px; cursor: pointer; color: var(--muted); }
    .seg button.on { background: #fff; color: var(--ink); box-shadow: 0 1px 2px rgba(0,0,0,.08); }
    .list { list-style: none; margin: 0; padding: 0; }
    .list li + li { border-top: 1px solid var(--line); }
    .item { display: flex; gap: 16px; align-items: center; padding: 14px 16px; color: var(--ink); }
    .item:hover { background: #f8f9fc; text-decoration: none; }
    .main { flex: 1; min-width: 0; }
    .id { color: var(--muted); font-weight: 700; }
    .title { font-weight: 700; }
    .meta { margin-top: 2px; }
    .side { display: grid; grid-template-columns: 70px 120px 110px 120px; gap: 10px; align-items: center; justify-items: start; }
    .due, .who { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 100%; }
    .empty { padding: 32px; text-align: center; margin: 0; }
    .empty.error { margin: 16px; }
    @media (max-width: 860px) {
      .stats { grid-template-columns: repeat(2, 1fr); }
      .item { flex-direction: column; align-items: stretch; gap: 8px; }
      .side { grid-template-columns: auto auto 1fr; }
      .who { display: none; }
    }
  `,
})
export class TicketsPage {
  private readonly api = inject(Api);
  protected readonly auth = inject(Auth);

  protected readonly priorities = PRIORITIES;
  protected readonly views: { value: TicketFilters['view']; label: string }[] = [
    { value: 'active', label: 'Active' },
    { value: 'overdue', label: 'Overdue' },
    { value: 'all', label: 'All' },
  ];

  protected readonly filters = signal<TicketFilters>({ view: 'active', priority: '', assignee: '', q: '' });
  protected readonly search = signal('');
  private searchTimer?: ReturnType<typeof setTimeout>;

  /** Reloads by itself whenever the filters change. */
  protected readonly tickets = resource({
    params: () => this.filters(),
    loader: ({ params }) => this.api.tickets(params),
  });
  protected readonly list = computed(() => this.tickets.value() ?? []);
  protected readonly stats = resource({ loader: () => this.api.stats() });

  private readonly live = inject(Live);
  private refreshTimer?: ReturnType<typeof setTimeout>;

  constructor() {
    // A ticket changed somewhere: refresh the queue and the numbers.
    // Short wait, so a burst of changes means one reload, not ten.
    effect(() => {
      if (!this.live.lastChange()) return;
      untracked(() => {
        clearTimeout(this.refreshTimer);
        this.refreshTimer = setTimeout(() => {
          this.tickets.reload();
          this.stats.reload();
        }, 250);
      });
    });
  }

  protected set(change: Partial<TicketFilters>) {
    this.filters.update((f) => ({ ...f, ...change }));
  }

  protected pick<T>(event: Event): T {
    return (event.target as HTMLSelectElement).value as T;
  }

  protected onSearch(event: Event) {
    const q = (event.target as HTMLInputElement).value;
    this.search.set(q);
    // Wait until the user stops typing for a moment before searching.
    clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.set({ q }), 300);
  }
}
