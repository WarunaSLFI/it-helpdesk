import { Routes } from '@angular/router';
import { authGuard, guestGuard, staffGuard } from './core/auth';

export const routes: Routes = [
  {
    path: 'login',
    canActivate: [guestGuard],
    title: 'Sign in · IT Helpdesk',
    loadComponent: () => import('./pages/login').then((m) => m.LoginPage),
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./pages/shell').then((m) => m.Shell),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'tickets' },
      {
        path: 'tickets',
        title: 'Tickets · IT Helpdesk',
        loadComponent: () => import('./pages/tickets').then((m) => m.TicketsPage),
      },
      {
        path: 'tickets/new',
        title: 'New ticket · IT Helpdesk',
        loadComponent: () => import('./pages/new-ticket').then((m) => m.NewTicketPage),
      },
      {
        path: 'reports',
        canActivate: [staffGuard],
        title: 'Reports · IT Helpdesk',
        loadComponent: () => import('./pages/reports').then((m) => m.ReportsPage),
      },
      {
        path: 'tickets/:id',
        title: 'Ticket · IT Helpdesk',
        loadComponent: () => import('./pages/ticket-detail').then((m) => m.TicketDetailPage),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
