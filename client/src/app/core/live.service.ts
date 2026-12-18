import { Injectable, InjectionToken, inject, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState, IRetryPolicy, LogLevel } from '@microsoft/signalr';
import { Subject } from 'rxjs';
import { StockAlert } from './api.models';
import { ShopContext } from './shop-context.service';
import { ToastService } from './toast.service';

/** Which part of the app changed (mirrors LiveArea in the API). */
export type LiveArea = 'Shops' | 'Orders' | 'Products' | 'Materials' | 'Fees';

export interface DataChanged {
  shopId: number | null;
  area: LiveArea;
}

export interface StockAlertsRaised {
  shopId: number;
  alerts: StockAlert[];
}

/** connecting -> live; if the network drops: reconnecting -> live (or offline if it gives up). */
export type LiveStatus = 'offline' | 'connecting' | 'live' | 'reconnecting';

/**
 * After a dropped connection, try again quickly at first, then every 30 seconds, and never give up.
 * (SignalR's built-in policy stops after 4 tries, so a dashboard left open through a longer outage would stay offline.)
 */
export const keepTrying: IRetryPolicy = {
  nextRetryDelayInMilliseconds: ({ previousRetryCount }) => [0, 2_000, 5_000, 10_000][previousRetryCount] ?? 30_000,
};

/** How to build the connection. Tests replace this with a fake, so they don't need a server. */
export const LIVE_CONNECTION_FACTORY = new InjectionToken<() => HubConnection>('LIVE_CONNECTION_FACTORY', {
  providedIn: 'root',
  factory: () => () =>
    new HubConnectionBuilder()
      .withUrl('/hubs/live') // the login cookie is sent automatically, same as for /api calls
      .withAutomaticReconnect(keepTrying)
      .configureLogging(LogLevel.Warning)
      .build(),
});

/**
 * The browser end of the live connection (SignalR).
 *
 * The server pushes two kinds of message:
 *  - "dataChanged": something was saved (an import, a stock count...). Pages listening to `changes` reload.
 *  - "stockAlerts": something just became low or ran out. We show a warning toast straight away.
 *
 * Messages go to every tab you have open, so an import in one tab updates the dashboard in another.
 */
@Injectable({ providedIn: 'root' })
export class LiveService {
  private readonly createConnection = inject(LIVE_CONNECTION_FACTORY);
  private readonly shops = inject(ShopContext);
  private readonly toasts = inject(ToastService);

  readonly status = signal<LiveStatus>('offline');

  /** Fires on every "dataChanged" message, and after a reconnect (we may have missed messages while away). */
  readonly changes = new Subject<DataChanged | 'reconnected'>();

  private connection: HubConnection | null = null;

  async start(): Promise<void> {
    if (this.connection) return;

    const connection = this.createConnection();
    this.connection = connection;

    connection.on('dataChanged', (change: DataChanged) => this.onDataChanged(change));
    connection.on('stockAlerts', (raised: StockAlertsRaised) => this.onStockAlerts(raised));
    connection.onreconnecting(() => this.status.set('reconnecting'));
    connection.onreconnected(() => {
      this.status.set('live');
      this.changes.next('reconnected');
    });
    connection.onclose(() => {
      if (this.connection === connection) this.status.set('offline');
    });

    this.status.set('connecting');
    try {
      await connection.start();
      if (this.connection === connection) this.status.set('live');
    } catch {
      // The app still works without live updates (pages load data normally); we just show "offline".
      if (this.connection === connection) {
        this.status.set('offline');
        this.connection = null;
      }
    }
  }

  /** On logout: close the connection so the next person on this browser doesn't get these messages. */
  async stop(): Promise<void> {
    const connection = this.connection;
    this.connection = null;
    this.status.set('offline');
    if (connection && connection.state !== HubConnectionState.Disconnected) {
      await connection.stop();
    }
  }

  private onDataChanged(change: DataChanged): void {
    if (change.area === 'Shops') {
      void this.shops.refresh().catch(() => undefined);
    }
    this.changes.next(change);
  }

  private onStockAlerts({ shopId, alerts }: StockAlertsRaised): void {
    const shopName = this.shops.shops().find((s) => s.id === shopId)?.name;
    for (const alert of alerts) {
      this.toasts.show(describeAlert(alert, shopName), 'warning', 10_000);
    }
  }
}

/** "Clasp is running low: 2 piece left (Jade & Hour)." */
export function describeAlert(alert: StockAlert, shopName?: string): string {
  const state = alert.level === 'Out' ? 'is out of stock' : 'is running low';
  const amount = alert.level === 'Out' ? '' : `: ${alert.quantity} ${alert.unit} left`;
  return `${alert.name} ${state}${amount}${shopName ? ` (${shopName})` : ''}.`;
}
