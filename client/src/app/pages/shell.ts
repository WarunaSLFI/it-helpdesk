import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Auth } from '../core/auth';
import { InitialsPipe } from '../core/format';
import { Live } from '../core/live';

/** Top bar + page content for signed-in users. */
@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, InitialsPipe],
  template: `
    <header class="bar">
      <div class="bar-inner">
        <a routerLink="/tickets" class="logo">
          <span class="mark">H</span>
          <span>IT Helpdesk</span>
        </a>
        <nav class="row">
          <a routerLink="/tickets" routerLinkActive="on" [routerLinkActiveOptions]="{ exact: true }" class="nav">Tickets</a>
          <a routerLink="/tickets/new" routerLinkActive="on" class="nav hide-sm">New ticket</a>
          @if (auth.isStaff()) {
            <a routerLink="/reports" routerLinkActive="on" class="nav">Reports</a>
          }
        </nav>
        <span class="spacer"></span>
        <span class="live small" [class.on]="live.connected()" [title]="live.connected() ? 'Updates appear by themselves' : 'Offline: refresh to see changes'">
          <span class="dot"></span><span class="hide-sm">{{ live.connected() ? 'Live' : 'Offline' }}</span>
        </span>
        @if (auth.user(); as user) {
          <div class="row who">
            <span class="avatar">{{ user.name | initials }}</span>
            <span class="name">{{ user.name }}</span>
            <span class="badge role">{{ user.role }}</span>
          </div>
        }
        <button class="btn ghost" (click)="logout()">Log out</button>
      </div>
    </header>
    <router-outlet />
  `,
  styles: `
    .bar { background: #fff; border-bottom: 1px solid var(--line); position: sticky; top: 0; z-index: 10; }
    .bar-inner { max-width: 1100px; margin: 0 auto; padding: 10px 16px; display: flex; align-items: center; gap: 16px; }
    .logo { display: flex; align-items: center; gap: 8px; font-weight: 900; color: var(--ink); font-size: 16px; }
    .logo:hover { text-decoration: none; }
    .mark { display: grid; place-items: center; width: 32px; height: 32px; border-radius: 50%; background: var(--brand); color: #fff; font-size: 17px; }
    .nav { padding: 6px 10px; border-radius: var(--radius); color: var(--muted); font-weight: 700; font-size: 14px; }
    .nav:hover { background: #f0f3f8; text-decoration: none; }
    .nav.on { color: var(--brand); background: var(--brand-soft); }
    .role { background: #eef1f6; color: var(--muted); }
    .live { display: flex; align-items: center; gap: 6px; color: var(--muted); font-weight: 700; }
    .live .dot { width: 8px; height: 8px; border-radius: 50%; background: #b8bfcc; }
    .live.on { color: #1d7a45; }
    .live.on .dot { background: #22a35a; box-shadow: 0 0 0 3px #22a35a33; }
    @media (max-width: 720px) {
      .bar-inner { gap: 8px; }
      .name, .role, .hide-sm { display: none; }
      .btn { padding: 8px 10px; }
    }
  `,
})
export class Shell implements OnInit, OnDestroy {
  protected readonly auth = inject(Auth);
  protected readonly live = inject(Live);
  private readonly router = inject(Router);

  ngOnInit() {
    this.live.start();
  }

  ngOnDestroy() {
    this.live.stop();
  }

  async logout() {
    await this.live.stop();
    await this.auth.logout();
    this.router.navigateByUrl('/login');
  }
}
