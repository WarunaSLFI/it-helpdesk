import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api, CATEGORIES, Category, PRIORITIES, Priority, SLA_HOURS, errorMessage } from '../core/api';

@Component({
  selector: 'app-new-ticket',
  imports: [RouterLink],
  template: `
    <main class="page narrow">
      <a routerLink="/tickets" class="small">← Back to tickets</a>
      <h1 class="head">Report a problem</h1>

      <form class="card pad stack" (submit)="submit($event)" novalidate>
        <label class="field">
          <span>Short title</span>
          <input class="input" maxlength="150" placeholder="e.g. Laptop won't connect to Wi-Fi" [value]="title()" (input)="title.set(value($event))" />
        </label>

        <div class="two">
          <label class="field">
            <span>Category</span>
            <select class="input" (change)="category.set(value($event))">
              @for (c of categories; track c) { <option [value]="c" [selected]="c === category()">{{ c }}</option> }
            </select>
          </label>
          <label class="field">
            <span>Priority</span>
            <select class="input" (change)="priority.set(value($event))">
              @for (p of priorities; track p) { <option [value]="p" [selected]="p === priority()">{{ p }}</option> }
            </select>
            <small class="muted">We aim to fix {{ priority() }} tickets within {{ sla[priority()] }} hours.</small>
          </label>
        </div>

        <label class="field">
          <span>What happened?</span>
          <textarea class="input" rows="6" maxlength="5000"
            placeholder="What were you doing, what did you expect, and what happened instead? Any error message?"
            [value]="description()" (input)="description.set(value($event))"></textarea>
        </label>

        @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
        <div class="row">
          <button class="btn primary" [disabled]="busy()">{{ busy() ? 'Sending…' : 'Send ticket' }}</button>
          <a class="btn ghost" routerLink="/tickets">Cancel</a>
        </div>
      </form>
    </main>
  `,
  styles: `
    .narrow { max-width: 720px; }
    .head { margin: 8px 0 16px; }
    .two { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; }
    @media (max-width: 600px) { .two { grid-template-columns: 1fr; } }
  `,
})
export class NewTicketPage {
  private readonly api = inject(Api);
  private readonly router = inject(Router);

  protected readonly categories = CATEGORIES;
  protected readonly priorities = PRIORITIES;
  protected readonly sla = SLA_HOURS;

  protected readonly title = signal('');
  protected readonly description = signal('');
  protected readonly category = signal<Category>('Hardware');
  protected readonly priority = signal<Priority>('Medium');
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected value<T = string>(event: Event): T {
    return (event.target as HTMLInputElement).value as T;
  }

  protected async submit(event: Event) {
    event.preventDefault();
    this.busy.set(true);
    this.error.set('');
    try {
      const { id } = await this.api.createTicket({
        title: this.title(),
        description: this.description(),
        category: this.category(),
        priority: this.priority(),
      });
      await this.router.navigate(['/tickets', id]);
    } catch (err) {
      this.error.set(errorMessage(err));
    } finally {
      this.busy.set(false);
    }
  }
}
