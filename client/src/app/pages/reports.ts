import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject, resource, signal, untracked } from '@angular/core';
import { BarList, BarRow } from '../charts/bar-list';
import { DailyChart } from '../charts/daily-chart';
import { Api, ReportDays } from '../core/api';
import { Live } from '../core/live';

/** Reports for support staff: ticket flow, SLA results and who is carrying the work. */
@Component({
  selector: 'app-reports',
  imports: [DatePipe, DailyChart, BarList],
  template: `
    <main class="page stack">
      <div class="row wrap">
        <div>
          <h1>Reports</h1>
          <p class="muted">How the support team is doing. Updates live.</p>
        </div>
        <span class="spacer"></span>
        <div class="seg" role="tablist" aria-label="Period">
          @for (d of periods; track d) {
            <button role="tab" [class.on]="days() === d" [attr.aria-selected]="days() === d" (click)="days.set(d)">
              {{ d }} days
            </button>
          }
        </div>
      </div>

      @if (report.error()) {
        <p class="error">Could not load the report.</p>
      } @else if (report.value(); as r) {
        <div class="stats">
          <div class="card stat" [class.alert]="r.slaMetPercent !== null && r.slaMetPercent < 80">
            <span class="muted small">SLA met</span>
            <b>{{ r.slaMetPercent ?? '–' }}<small>%</small></b>
            <span class="muted small">of tickets fixed in time</span>
          </div>
          <div class="card stat">
            <span class="muted small">Resolved</span>
            <b>{{ r.resolvedInPeriod }}</b>
            <span class="muted small">in the last {{ r.days }} days</span>
          </div>
          <div class="card stat">
            <span class="muted small">Avg. fix time</span>
            <b>{{ r.avgResolutionHours ?? '–' }}<small> h</small></b>
            <span class="muted small">from opened to resolved</span>
          </div>
          <div class="card stat">
            <span class="muted small">Open now</span>
            <b>{{ openNow() }}</b>
            <span class="muted small">across all categories</span>
          </div>
        </div>

        <section class="card pad">
          <div class="row wrap head">
            <h2>Created vs resolved</h2>
            <span class="spacer"></span>
            <button class="btn ghost small" (click)="asTable.set(!asTable())">{{ asTable() ? 'Show chart' : 'Show as table' }}</button>
          </div>
          @if (asTable()) {
            <table class="table small">
              <thead><tr><th>Day</th><th>Created</th><th>Resolved</th></tr></thead>
              <tbody>
                @for (d of r.daily; track d.date) {
                  <tr><td>{{ d.date | date: 'EEE d MMM' }}</td><td>{{ d.created }}</td><td>{{ d.resolved }}</td></tr>
                }
              </tbody>
            </table>
          } @else {
            <app-daily-chart [data]="r.daily" />
          }
        </section>

        <div class="grid">
          <section class="card pad">
            <h2>SLA met by priority</h2>
            <p class="muted small">Tickets resolved in the period, and how many were fixed before the deadline.</p>
            <app-bar-list [data]="sla()" [max]="100" label="SLA met by priority" />
          </section>

          <section class="card pad">
            <h2>Open tickets by category</h2>
            <p class="muted small">Where the work is right now.</p>
            <app-bar-list [data]="categories()" label="Open tickets by category" />
          </section>

          <section class="card pad wide">
            <h2>Workload</h2>
            <p class="muted small">Open tickets per person. Overdue tickets are flagged.</p>
            <app-bar-list [data]="workload()" label="Open tickets per agent" />
          </section>
        </div>
      } @else {
        <p class="muted">Loading…</p>
      }
    </main>
  `,
  styles: `
    .stats { display: grid; grid-template-columns: repeat(4, 1fr); gap: 12px; }
    .stat { padding: 14px 16px; display: flex; flex-direction: column; }
    .stat b { font-size: 26px; font-weight: 900; }
    .stat b small { font-size: 14px; color: var(--muted); font-weight: 400; }
    .stat.alert { border-color: #f3b4b4; background: var(--danger-soft); }
    .stat.alert b { color: var(--danger); }
    .head { margin-bottom: 12px; }
    .grid { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; }
    .grid h2 { margin-bottom: 2px; }
    .grid p { margin: 0 0 12px; }
    .wide { grid-column: 1 / -1; }
    .seg { display: flex; gap: 2px; background: #eef1f6; padding: 3px; border-radius: var(--radius); }
    .seg button { font: inherit; font-size: 14px; font-weight: 700; border: 0; background: transparent; padding: 6px 12px; border-radius: 4px; cursor: pointer; color: var(--muted); }
    .seg button.on { background: #fff; color: var(--ink); box-shadow: 0 1px 2px rgba(0,0,0,.08); }
    .table { width: 100%; border-collapse: collapse; }
    .table th, .table td { text-align: left; padding: 6px 8px; border-top: 1px solid var(--line); }
    .table th { color: var(--muted); border-top: 0; }
    @media (max-width: 860px) {
      .stats { grid-template-columns: repeat(2, 1fr); }
      .grid { grid-template-columns: 1fr; }
    }
  `,
})
export class ReportsPage {
  private readonly api = inject(Api);
  private readonly live = inject(Live);

  protected readonly periods: ReportDays[] = [7, 14, 30];
  protected readonly days = signal<ReportDays>(14);
  protected readonly asTable = signal(false);

  protected readonly report = resource({
    params: () => this.days(),
    loader: ({ params }) => this.api.report(params),
  });

  protected readonly openNow = computed(() =>
    (this.report.value()?.activeByCategory ?? []).reduce((n, c) => n + c.active, 0),
  );

  protected readonly sla = computed<BarRow[]>(() =>
    (this.report.value()?.slaByPriority ?? []).map((p) => {
      const percent = p.resolved ? Math.round((100 * p.onTime) / p.resolved) : 0;
      return {
        label: p.priority,
        value: percent,
        text: p.resolved ? `${percent}% · ${p.onTime}/${p.resolved}` : 'no tickets',
      };
    }),
  );

  protected readonly categories = computed<BarRow[]>(() =>
    (this.report.value()?.activeByCategory ?? []).map((c) => ({ label: c.category, value: c.active })),
  );

  protected readonly workload = computed<BarRow[]>(() =>
    (this.report.value()?.agentLoad ?? []).map((a) => ({
      label: a.agent.name,
      value: a.active,
      alert: a.overdue ? `${a.overdue} overdue` : undefined,
    })),
  );

  private refreshTimer?: ReturnType<typeof setTimeout>;

  constructor() {
    // Any ticket change can move these numbers: reload, at most once per second.
    effect(() => {
      if (!this.live.lastChange()) return;
      untracked(() => {
        clearTimeout(this.refreshTimer);
        this.refreshTimer = setTimeout(() => this.report.reload(), 1000);
      });
    });
  }
}
