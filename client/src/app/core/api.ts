import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type Role = 'User' | 'Agent' | 'Admin';
export type Status = 'Open' | 'InProgress' | 'Waiting' | 'Resolved' | 'Closed';
export type Priority = 'Low' | 'Medium' | 'High' | 'Urgent';
export type Category = 'Hardware' | 'Software' | 'Network' | 'Account' | 'Other';

export const STATUSES: Status[] = ['Open', 'InProgress', 'Waiting', 'Resolved', 'Closed'];
export const PRIORITIES: Priority[] = ['Low', 'Medium', 'High', 'Urgent'];
export const CATEGORIES: Category[] = ['Hardware', 'Software', 'Network', 'Account', 'Other'];

export const STATUS_LABEL: Record<Status, string> = {
  Open: 'Open',
  InProgress: 'In progress',
  Waiting: 'Waiting for user',
  Resolved: 'Resolved',
  Closed: 'Closed',
};

/** Same SLA as the API: how many hours each priority has to be resolved. */
export const SLA_HOURS: Record<Priority, number> = { Urgent: 4, High: 8, Medium: 24, Low: 72 };

export interface Person { id: number; name: string; }
export interface User { id: number; name: string; email: string; role: Role; }

export interface TicketSummary {
  id: number; title: string; category: Category; priority: Priority; status: Status;
  createdBy: Person; assignee: Person | null;
  createdAt: string; updatedAt: string; dueAt: string; isOverdue: boolean; commentCount: number;
}

export interface Comment { id: number; author: Person; body: string; isInternal: boolean; createdAt: string; }
export interface TicketEvent { id: number; actor: Person; field: string; oldValue: string | null; newValue: string | null; createdAt: string; }

export interface TicketDetail extends Omit<TicketSummary, 'commentCount'> {
  description: string; resolvedAt: string | null; comments: Comment[]; events: TicketEvent[];
}

export interface Stats {
  active: number; overdue: number; unassigned: number; assignedToMe: number;
  resolvedLast7Days: number; avgResolutionHours: number | null;
  byStatus: Record<Status, number>; activeByPriority: Record<Priority, number>;
}

export interface DayCount { date: string; created: number; resolved: number; }
export interface Report {
  days: number;
  daily: DayCount[];
  slaMetPercent: number | null;
  resolvedInPeriod: number;
  avgResolutionHours: number | null;
  slaByPriority: { priority: Priority; resolved: number; onTime: number }[];
  activeByCategory: { category: Category; active: number }[];
  agentLoad: { agent: Person; active: number; overdue: number }[];
}
export type ReportDays = 7 | 14 | 30;

export interface TicketFilters {
  view: 'active' | 'overdue' | 'all';
  priority: Priority | '';
  assignee: 'me' | 'unassigned' | '';
  q: string;
}

export interface NewTicket { title: string; description: string; category: Category; priority: Priority; }
export interface TicketUpdate { status?: Status; priority?: Priority; assigneeId?: number; unassign?: boolean; }

/** Thin typed wrapper around the REST API. Returns promises, which pair nicely with signals. */
@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);

  me() { return firstValueFrom(this.http.get<User>('/api/auth/me')); }
  login(email: string, password: string) { return firstValueFrom(this.http.post<User>('/api/auth/login', { email, password })); }
  register(name: string, email: string, password: string) {
    return firstValueFrom(this.http.post<User>('/api/auth/register', { name, email, password }));
  }
  demo(role: Role) { return firstValueFrom(this.http.post<User>('/api/auth/demo', { role })); }
  logout() { return firstValueFrom(this.http.post<void>('/api/auth/logout', {})); }

  tickets(filters: TicketFilters) {
    let params = new HttpParams();
    if (filters.view !== 'all') params = params.set('view', filters.view);
    if (filters.priority) params = params.set('priority', filters.priority);
    if (filters.assignee) params = params.set('assignee', filters.assignee);
    if (filters.q.trim()) params = params.set('q', filters.q.trim());
    return firstValueFrom(this.http.get<TicketSummary[]>('/api/tickets', { params }));
  }
  ticket(id: number) { return firstValueFrom(this.http.get<TicketDetail>(`/api/tickets/${id}`)); }
  createTicket(ticket: NewTicket) { return firstValueFrom(this.http.post<{ id: number }>('/api/tickets', ticket)); }
  updateTicket(id: number, update: TicketUpdate) {
    return firstValueFrom(this.http.patch<TicketDetail>(`/api/tickets/${id}`, update));
  }
  addComment(id: number, body: string, isInternal: boolean) {
    return firstValueFrom(this.http.post<TicketDetail>(`/api/tickets/${id}/comments`, { body, isInternal }));
  }
  agents() { return firstValueFrom(this.http.get<Person[]>('/api/agents')); }
  stats() { return firstValueFrom(this.http.get<Stats>('/api/stats')); }
  report(days: ReportDays) {
    return firstValueFrom(this.http.get<Report>('/api/reports', { params: { days } }));
  }
}

/** Turns an API error into one short sentence for the user. */
export function errorMessage(err: unknown): string {
  if (err instanceof HttpErrorResponse) {
    if (err.status === 0) return "Can't reach the server. Check your connection.";
    if (err.status === 429) return 'Too many tries. Wait a minute and try again.';
    const body = err.error as { errors?: Record<string, string[]>; detail?: string } | null;
    const first = body?.errors && Object.values(body.errors)[0]?.[0];
    if (first) return first;
    if (body?.detail) return body.detail;
    if (err.status === 403) return "You don't have permission to do that.";
    if (err.status === 404) return 'Not found.';
  }
  return 'Something went wrong. Please try again.';
}
