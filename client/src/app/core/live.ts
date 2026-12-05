import { Injectable, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';

export interface TicketChange {
  id: number;
  /** Increases with every message, so two changes to the same ticket are still two signal updates. */
  seq: number;
}

/**
 * Live updates over SignalR. The server only says "ticket #id changed";
 * pages then reload that data through the normal API, so the same access rules apply.
 */
@Injectable({ providedIn: 'root' })
export class Live {
  private hub?: HubConnection;
  private seq = 0;

  /** The latest change. Pages react to it with an effect. */
  readonly lastChange = signal<TicketChange | null>(null);
  readonly connected = signal(false);

  async start() {
    if (this.hub) return;
    const hub = new HubConnectionBuilder()
      .withUrl('/api/hubs/tickets')
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();
    this.hub = hub;

    hub.on('ticketChanged', (e: { id: number }) => this.lastChange.set({ id: e.id, seq: ++this.seq }));
    hub.onreconnecting(() => this.connected.set(false));
    hub.onreconnected(() => {
      this.connected.set(true);
      // Something may have changed while we were offline: ask every page to refresh.
      this.lastChange.set({ id: 0, seq: ++this.seq });
    });
    hub.onclose(() => this.connected.set(false));

    try {
      await hub.start();
      this.connected.set(true);
    } catch {
      // Live updates are a bonus: the app still works with manual refreshes.
      this.connected.set(false);
    }
  }

  async stop() {
    const hub = this.hub;
    this.hub = undefined;
    this.connected.set(false);
    if (hub && hub.state !== HubConnectionState.Disconnected) await hub.stop();
  }
}
