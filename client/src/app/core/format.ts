import { Pipe, PipeTransform } from '@angular/core';
import { STATUS_LABEL, Status } from './api';

function duration(ms: number): string {
  const minutes = Math.round(Math.abs(ms) / 60_000);
  if (minutes < 60) return `${Math.max(minutes, 1)} min`;
  const hours = Math.round(minutes / 60);
  if (hours < 48) return `${hours} h`;
  return `${Math.round(hours / 24)} days`;
}

/** "5 min ago", "3 h ago", "2 days ago" */
export function timeAgo(iso: string, now = Date.now()): string {
  const ms = now - new Date(iso).getTime();
  return ms < 60_000 ? 'just now' : `${duration(ms)} ago`;
}

/** "due in 3 h" or "2 h overdue" */
export function dueText(iso: string, now = Date.now()): string {
  const ms = new Date(iso).getTime() - now;
  return ms >= 0 ? `due in ${duration(ms)}` : `${duration(ms)} overdue`;
}

@Pipe({ name: 'ago' })
export class AgoPipe implements PipeTransform {
  transform(iso: string): string { return timeAgo(iso); }
}

@Pipe({ name: 'due' })
export class DuePipe implements PipeTransform {
  transform(iso: string): string { return dueText(iso); }
}

@Pipe({ name: 'status' })
export class StatusPipe implements PipeTransform {
  transform(status: Status | string | null): string {
    return status ? (STATUS_LABEL[status as Status] ?? status) : '—';
  }
}

@Pipe({ name: 'initials' })
export class InitialsPipe implements PipeTransform {
  transform(name: string): string {
    return name.split(' ').filter(Boolean).slice(0, 2).map((p) => p[0].toUpperCase()).join('');
  }
}
