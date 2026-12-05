import { DatePipe } from '@angular/common';
import { Component, computed, input, signal } from '@angular/core';
import { DayCount } from '../core/api';

const WIDTH = 720;
const HEIGHT = 220;
const PAD = { top: 12, right: 8, bottom: 26, left: 32 };

/** Grouped bars: tickets created vs resolved per day. Plain SVG, no chart library. */
@Component({
  selector: 'app-daily-chart',
  imports: [DatePipe],
  template: `
    <div class="legend small" aria-hidden="true">
      <span><i class="key created"></i>Created</span>
      <span><i class="key resolved"></i>Resolved</span>
    </div>
    <div class="plot" (mouseleave)="hover.set(null)">
      <svg [attr.viewBox]="'0 0 ' + width + ' ' + height" role="img" [attr.aria-label]="summary()">
        @for (t of ticks(); track t.value) {
          <line class="grid" [attr.x1]="pad.left" [attr.x2]="width - pad.right" [attr.y1]="t.y" [attr.y2]="t.y" />
          <text class="axis" [attr.x]="pad.left - 8" [attr.y]="t.y + 4" text-anchor="end">{{ t.value }}</text>
        }
        @for (d of bars(); track d.date; let i = $index) {
          @if (hover() === i) {
            <rect class="hover-band" [attr.x]="d.x" [attr.y]="pad.top" [attr.width]="d.slot" [attr.height]="plotHeight" />
          }
          <path class="bar created" [attr.d]="d.createdPath" />
          <path class="bar resolved" [attr.d]="d.resolvedPath" />
          @if (d.showLabel) {
            <text class="axis" [attr.x]="d.x + d.slot / 2" [attr.y]="height - 8" text-anchor="middle">{{ d.date | date: 'd.M.' }}</text>
          }
          <!-- Hit target: the whole day column, bigger than the bars. -->
          <rect class="hit" [attr.x]="d.x" [attr.y]="pad.top" [attr.width]="d.slot" [attr.height]="plotHeight" (mouseenter)="hover.set(i)" />
        }
        <line class="baseline" [attr.x1]="pad.left" [attr.x2]="width - pad.right" [attr.y1]="baseY" [attr.y2]="baseY" />
      </svg>
      @if (hovered(); as h) {
        <div class="tip small" [style.left.%]="h.leftPercent">
          <b>{{ h.date | date: 'EEE d MMM' }}</b>
          <div><i class="key created"></i>Created <b>{{ h.created }}</b></div>
          <div><i class="key resolved"></i>Resolved <b>{{ h.resolved }}</b></div>
        </div>
      }
    </div>
  `,
  styles: `
    :host { display: block; }
    .legend { display: flex; gap: 16px; color: var(--muted); margin-bottom: 6px; }
    .key { display: inline-block; width: 10px; height: 10px; border-radius: 2px; margin-right: 6px; vertical-align: -1px; }
    .key.created, .bar.created { background: var(--series-1); fill: var(--series-1); }
    .key.resolved, .bar.resolved { background: var(--series-2); fill: var(--series-2); }
    .plot { position: relative; }
    svg { width: 100%; height: auto; display: block; overflow: visible; }
    .grid { stroke: var(--line); stroke-width: 1; }
    .baseline { stroke: #b8bfcc; stroke-width: 1; }
    .axis { font-size: 11px; fill: var(--muted); }
    .hover-band { fill: #eef1f6; }
    .hit { fill: transparent; cursor: default; }
    .tip {
      position: absolute; top: 0; transform: translateX(-50%); pointer-events: none;
      background: #fff; border: 1px solid var(--line); border-radius: var(--radius);
      box-shadow: 0 4px 14px rgba(29, 36, 51, .12); padding: 8px 10px; white-space: nowrap;
    }
    .tip div { margin-top: 2px; color: var(--muted); }
    .tip div b { color: var(--ink); margin-left: 4px; }
  `,
})
export class DailyChart {
  readonly data = input.required<DayCount[]>();

  protected readonly width = WIDTH;
  protected readonly height = HEIGHT;
  protected readonly pad = PAD;
  protected readonly plotHeight = HEIGHT - PAD.top - PAD.bottom;
  protected readonly baseY = HEIGHT - PAD.bottom;
  protected readonly hover = signal<number | null>(null);

  /** A "nice" top of the scale, so grid lines land on round numbers. */
  private readonly max = computed(() => {
    const top = Math.max(1, ...this.data().flatMap((d) => [d.created, d.resolved]));
    const step = top <= 5 ? 1 : top <= 10 ? 2 : 5;
    return Math.ceil(top / step) * step;
  });

  protected readonly ticks = computed(() => {
    const max = this.max();
    const step = max <= 5 ? 1 : max <= 10 ? 2 : 5;
    const ticks = [];
    for (let v = 0; v <= max; v += step) ticks.push({ value: v, y: this.y(v) });
    return ticks;
  });

  protected readonly bars = computed(() => {
    const days = this.data();
    const slot = (WIDTH - PAD.left - PAD.right) / days.length;
    // Two bars per day with a 2px gap between them, thinner as the period gets longer.
    const barWidth = Math.min(14, (slot - 8) / 2 - 1);
    const labelEvery = days.length > 14 ? 5 : days.length > 7 ? 2 : 1;
    return days.map((d, i) => {
      const x = PAD.left + i * slot;
      const mid = x + slot / 2;
      return {
        ...d,
        x,
        slot,
        createdPath: this.bar(mid - 1 - barWidth, barWidth, d.created),
        resolvedPath: this.bar(mid + 1, barWidth, d.resolved),
        showLabel: (days.length - 1 - i) % labelEvery === 0,
      };
    });
  });

  protected readonly hovered = computed(() => {
    const i = this.hover();
    if (i === null) return null;
    const d = this.bars()[i];
    const leftPercent = ((d.x + d.slot / 2) / WIDTH) * 100;
    return { ...d, leftPercent: Math.min(85, Math.max(15, leftPercent)) };
  });

  protected readonly summary = computed(() => {
    const created = this.data().reduce((n, d) => n + d.created, 0);
    const resolved = this.data().reduce((n, d) => n + d.resolved, 0);
    return `Last ${this.data().length} days: ${created} tickets created, ${resolved} resolved.`;
  });

  private y(value: number) {
    return this.baseY - (value / this.max()) * this.plotHeight;
  }

  /** A bar with 4px rounded top corners, sitting flat on the baseline. Zero draws nothing. */
  private bar(x: number, w: number, value: number) {
    if (value <= 0) return '';
    const top = this.y(value);
    const r = Math.min(4, w / 2, this.baseY - top);
    return `M${x},${this.baseY} V${top + r} Q${x},${top} ${x + r},${top} H${x + w - r} Q${x + w},${top} ${x + w},${top + r} V${this.baseY} Z`;
  }
}
