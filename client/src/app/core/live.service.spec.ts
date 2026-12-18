import { TestBed } from '@angular/core/testing';
import { HubConnection, HubConnectionState } from '@microsoft/signalr';
import { Shop, StockAlert } from './api.models';
import { DataChanged, LIVE_CONNECTION_FACTORY, LiveService, describeAlert, keepTrying } from './live.service';
import { ShopContext } from './shop-context.service';
import { ToastService } from './toast.service';

/** A stand-in for the SignalR connection: lets the test "send" server messages and drop the connection. */
class FakeConnection {
  state = HubConnectionState.Disconnected;
  failStart = false;
  readonly handlers = new Map<string, (payload: unknown) => void>();
  private reconnecting?: () => void;
  private reconnected?: () => void;

  on(event: string, handler: (payload: unknown) => void): void {
    this.handlers.set(event, handler);
  }
  onreconnecting(cb: () => void): void {
    this.reconnecting = cb;
  }
  onreconnected(cb: () => void): void {
    this.reconnected = cb;
  }
  onclose(): void {}
  async start(): Promise<void> {
    if (this.failStart) throw new Error('no server');
    this.state = HubConnectionState.Connected;
  }
  async stop(): Promise<void> {
    this.state = HubConnectionState.Disconnected;
  }

  serverSends(event: string, payload: unknown): void {
    this.handlers.get(event)?.(payload);
  }
  dropAndRecover(): void {
    this.reconnecting?.();
    this.reconnected?.();
  }
}

const alert: StockAlert = { itemType: 'Material', itemId: 7, name: 'Clasp', quantity: 2, threshold: 5, unit: 'piece', level: 'Low' };

describe('LiveService', () => {
  let fake: FakeConnection;
  let live: LiveService;
  let shops: ShopContext;

  beforeEach(() => {
    fake = new FakeConnection();
    shops = { shops: () => [{ id: 3, name: 'Jade & Hour' } as Shop], refresh: vi.fn().mockResolvedValue(undefined) } as unknown as ShopContext;
    TestBed.configureTestingModule({
      providers: [
        { provide: LIVE_CONNECTION_FACTORY, useValue: () => fake as unknown as HubConnection },
        { provide: ShopContext, useValue: shops },
      ],
    });
    live = TestBed.inject(LiveService);
  });

  it('goes live once connected, and offline when stopped (logout)', async () => {
    expect(live.status()).toBe('offline');
    await live.start();
    expect(live.status()).toBe('live');

    await live.stop();
    expect(live.status()).toBe('offline');
    expect(fake.state).toBe(HubConnectionState.Disconnected);
  });

  it('stays usable (offline) when the server cannot be reached', async () => {
    fake.failStart = true;
    await live.start();
    expect(live.status()).toBe('offline');
  });

  it('shows a warning toast for each stock alert, naming the shop', async () => {
    await live.start();
    fake.serverSends('stockAlerts', { shopId: 3, alerts: [alert] });

    const toasts = TestBed.inject(ToastService).toasts();
    expect(toasts).toHaveLength(1);
    expect(toasts[0].kind).toBe('warning');
    expect(toasts[0].message).toBe('Clasp is running low: 2 piece left (Jade & Hour).');
  });

  it('passes data changes on to pages, and refreshes the shop list when shops change', async () => {
    await live.start();
    const seen: (DataChanged | 'reconnected')[] = [];
    live.changes.subscribe((c) => seen.push(c));

    fake.serverSends('dataChanged', { shopId: 3, area: 'Orders' });
    fake.serverSends('dataChanged', { shopId: null, area: 'Shops' });

    expect(seen).toEqual([{ shopId: 3, area: 'Orders' }, { shopId: null, area: 'Shops' }]);
    expect(shops.refresh).toHaveBeenCalledTimes(1);
  });

  it('after a dropped connection comes back, asks pages to reload (they may have missed messages)', async () => {
    await live.start();
    const seen: unknown[] = [];
    live.changes.subscribe((c) => seen.push(c));

    fake.dropAndRecover();

    expect(live.status()).toBe('live');
    expect(seen).toEqual(['reconnected']);
  });
});

describe('describeAlert', () => {
  it('reads naturally for low and out of stock', () => {
    expect(describeAlert(alert)).toBe('Clasp is running low: 2 piece left.');
    expect(describeAlert({ ...alert, quantity: 0, level: 'Out' }, 'Shop A')).toBe('Clasp is out of stock (Shop A).');
  });
});

describe('keepTrying', () => {
  it('retries fast at first, then every 30 seconds, and never gives up', () => {
    const delay = (n: number) => keepTrying.nextRetryDelayInMilliseconds({ previousRetryCount: n, elapsedMilliseconds: 0, retryReason: new Error() });
    expect([0, 1, 2, 3].map(delay)).toEqual([0, 2000, 5000, 10000]);
    expect(delay(4)).toBe(30000);
    expect(delay(500)).toBe(30000);
  });
});
