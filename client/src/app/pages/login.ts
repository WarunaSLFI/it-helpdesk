import { Component, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Api, Role, errorMessage } from '../core/api';
import { Auth } from '../core/auth';

@Component({
  selector: 'app-login',
  template: `
    <main class="wrap">
      <section class="intro">
        <div class="logo"><span class="mark">H</span> IT Helpdesk</div>
        <h1>Report IT problems.<br />Track every fix.</h1>
        <p>
          Users open tickets, support agents pick them up, and every ticket has a deadline based on its
          priority. Internal notes, history and live stats included.
        </p>
        <ul>
          <li>Roles: user, support agent, admin</li>
          <li>Response deadlines (SLA) with overdue alerts</li>
          <li>Comments, internal notes and a full change log</li>
        </ul>
      </section>

      <section class="card pad panel">
        <div class="tabs" role="tablist">
          <button role="tab" [class.on]="mode() === 'login'" [attr.aria-selected]="mode() === 'login'" (click)="switchTo('login')">Sign in</button>
          <button role="tab" [class.on]="mode() === 'register'" [attr.aria-selected]="mode() === 'register'" (click)="switchTo('register')">Create account</button>
        </div>

        <form class="stack" (submit)="submit($event)" novalidate>
          @if (mode() === 'register') {
            <label class="field">
              <span>Name</span>
              <input class="input" autocomplete="name" [value]="name()" (input)="name.set(value($event))" />
            </label>
          }
          <label class="field">
            <span>Email</span>
            <input class="input" type="email" autocomplete="email" [value]="email()" (input)="email.set(value($event))" />
          </label>
          <label class="field">
            <span>Password</span>
            <input
              class="input" type="password"
              [attr.autocomplete]="mode() === 'login' ? 'current-password' : 'new-password'"
              [value]="password()" (input)="password.set(value($event))" />
            @if (mode() === 'register') { <small class="muted">At least 8 characters</small> }
          </label>
          @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
          <button class="btn primary full" [disabled]="busy()">
            {{ busy() ? 'Please wait…' : mode() === 'login' ? 'Sign in' : 'Create account' }}
          </button>
        </form>

        <div class="demo">
          <p class="muted small">Just looking? Try a demo account:</p>
          <div class="demo-grid">
            @for (d of demos; track d.role) {
              <button class="btn demo-btn" [disabled]="busy()" (click)="demo(d.role)">
                <b>{{ d.label }}</b>
                <span class="muted small">{{ d.text }}</span>
              </button>
            }
          </div>
        </div>
      </section>
    </main>
  `,
  styles: `
    .wrap { min-height: 100vh; display: grid; grid-template-columns: 1.1fr 1fr; gap: 48px; align-items: center; max-width: 1000px; margin: 0 auto; padding: 32px 16px; }
    .logo { display: flex; align-items: center; gap: 8px; font-weight: 900; font-size: 17px; margin-bottom: 28px; }
    .mark { display: grid; place-items: center; width: 34px; height: 34px; border-radius: 50%; background: var(--brand); color: #fff; font-size: 18px; }
    h1 { font-size: 34px; margin-bottom: 14px; }
    .intro p { color: var(--muted); font-size: 16px; max-width: 440px; }
    .intro ul { padding-left: 18px; color: var(--ink); }
    .intro li { margin: 6px 0; }
    .intro li::marker { color: var(--brand); }
    .tabs { display: flex; gap: 4px; background: #eef1f6; padding: 4px; border-radius: var(--radius); margin-bottom: 18px; }
    .tabs button { flex: 1; font: inherit; font-weight: 700; font-size: 14px; border: 0; background: transparent; padding: 8px; border-radius: 4px; cursor: pointer; color: var(--muted); }
    .tabs button.on { background: #fff; color: var(--ink); box-shadow: 0 1px 2px rgba(0,0,0,.08); }
    .full { width: 100%; padding: 10px; }
    .demo { margin-top: 22px; padding-top: 18px; border-top: 1px solid var(--line); }
    .demo p { margin: 0 0 8px; }
    .demo-grid { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; }
    .demo-btn { flex-direction: column; align-items: flex-start; gap: 2px; text-align: left; font-weight: 400; }
    @media (max-width: 800px) {
      .wrap { grid-template-columns: 1fr; gap: 24px; }
      h1 { font-size: 26px; }
      .intro ul { display: none; }
      .demo-grid { grid-template-columns: 1fr; }
    }
  `,
})
export class LoginPage {
  private readonly api = inject(Api);
  private readonly auth = inject(Auth);
  private readonly router = inject(Router);

  protected readonly mode = signal<'login' | 'register'>('login');
  protected readonly name = signal('');
  protected readonly email = signal('');
  protected readonly password = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected readonly demos: { role: Role; label: string; text: string }[] = [
    { role: 'User', label: 'User', text: 'Open and follow tickets' },
    { role: 'Agent', label: 'Support agent', text: 'Work the ticket queue' },
    { role: 'Admin', label: 'Admin', text: 'Everything + stats' },
  ];

  protected value(event: Event) {
    return (event.target as HTMLInputElement).value;
  }

  protected switchTo(mode: 'login' | 'register') {
    this.mode.set(mode);
    this.error.set('');
  }

  protected async submit(event: Event) {
    event.preventDefault();
    await this.run(() =>
      this.mode() === 'login'
        ? this.api.login(this.email(), this.password())
        : this.api.register(this.name(), this.email(), this.password()),
    );
  }

  protected demo(role: Role) {
    return this.run(() => this.api.demo(role));
  }

  private async run(action: () => Promise<import('../core/api').User>) {
    this.busy.set(true);
    this.error.set('');
    try {
      this.auth.signedIn(await action());
      await this.router.navigateByUrl('/tickets');
    } catch (err) {
      this.error.set(errorMessage(err));
    } finally {
      this.busy.set(false);
    }
  }
}
