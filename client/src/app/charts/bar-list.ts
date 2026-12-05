import { Component, computed, input } from '@angular/core';

export interface BarRow {
  label: string;
  value: number;
  /** Shown at the end of the row, e.g. "8 / 10 on time". Defaults to the value. */
  text?: string;
  /** Extra note in the status color, e.g. "2 overdue". */
  alert?: string;
}

/**
 * Horizontal bars with the label and number written next to each bar,
 * so the chart reads without hovering and without relying on color.
 */
@Component({
  selector: 'app-bar-list',
  template: `
    <ul class="bars" [attr.aria-label]="label()">
      @for (r of rows(); track r.label) {
        <li [title]="r.label + ': ' + (r.text ?? r.value)">
          <span class="name">{{ r.label }}</span>
          <span class="track">
            <span class="fill" [style.width.%]="r.percent"></span>
          </span>
          <span class="value">
            {{ r.text ?? r.value }}
            @if (r.alert) { <span class="alert">⚠ {{ r.alert }}</span> }
          </span>
        </li>
      }
    </ul>
  `,
  styles: `
    .bars { list-style: none; margin: 0; padding: 0; }
    li { display: grid; grid-template-columns: 110px minmax(0, 1fr) 150px; gap: 10px; align-items: center; padding: 5px 0; font-size: 14px; }
    .name { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .track { height: 10px; background: #eef1f6; border-radius: 4px; overflow: hidden; }
    .fill { display: block; height: 100%; background: var(--series-1); border-radius: 0 4px 4px 0; min-width: 0; transition: width .3s; }
    .value { font-weight: 700; white-space: nowrap; text-align: right; }
    .alert { color: var(--danger); font-size: 12px; margin-left: 6px; }
  `,
})
export class BarList {
  readonly data = input.required<BarRow[]>();
  readonly label = input('');
  /** Scale end. Leave out to use the biggest value. Use 100 for percentages. */
  readonly max = input<number | undefined>(undefined);

  protected readonly rows = computed(() => {
    const max = this.max() ?? Math.max(1, ...this.data().map((r) => r.value));
    return this.data().map((r) => ({ ...r, percent: (r.value / max) * 100 }));
  });
}
