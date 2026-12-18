import { Component, OnInit, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { describeError } from '../core/errors';
import { ShopContext } from '../core/shop-context.service';
import { ToastService } from '../core/toast.service';

/** The frame around every logged-in page: top bar, navigation, shop switcher, and the page itself. */
@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <header class="topbar">
      <div class="topbar__inner">
        <a routerLink="/" class="brand">MakerLedger</a>

        <nav aria-label="Main">
          @for (link of links; track link.path) {
            <a [routerLink]="link.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: link.path === '/' }">{{ link.label }}</a>
          }
        </nav>

        <span class="spacer"></span>

        @if (shops.shops().length > 0) {
          <label class="switcher">
            <span class="visually-hidden">Shop</span>
            <select [value]="shops.selected()?.id" (change)="selectShop($event)" aria-label="Shop">
              @for (shop of shops.shops(); track shop.id) {
                <option [value]="shop.id">{{ shop.name }} ({{ shop.currencyCode }})</option>
              }
            </select>
          </label>
        }

        <span class="user small" [title]="auth.userEmail() ?? ''">{{ auth.userEmail() }}</span>
        <button type="button" class="secondary small" (click)="logout()" [title]="'Logged in as ' + (auth.userEmail() ?? '')">Log out</button>
      </div>
    </header>

    @if (loadError()) {
      <div class="page"><div class="notice error">{{ loadError() }}</div></div>
    } @else if (shops.loaded()) {
      <router-outlet />
    }
  `,
  styles: `
    .topbar {
      background: var(--jade-900);
      color: #fff;
      position: sticky;
      top: 0;
      z-index: 10;
    }
    .topbar__inner {
      max-width: 1120px;
      margin: 0 auto;
      padding: 0.6rem 1.25rem;
      display: flex;
      flex-wrap: wrap;
      gap: 0.75rem;
      align-items: center;
    }
    .brand {
      color: #fff;
      font-weight: 800;
      text-decoration: none;
      margin-right: 0.5rem;
    }
    nav {
      display: flex;
      flex-wrap: wrap;
      gap: 0.15rem;
    }
    nav a {
      color: #cfe6de;
      text-decoration: none;
      padding: 0.35rem 0.6rem;
      border-radius: 6px;
      font-weight: 500;
    }
    nav a:hover,
    nav a.active {
      background: rgb(255 255 255 / 12%);
      color: #fff;
    }
    .switcher select {
      width: auto;
      max-width: 260px;
      padding: 0.3rem 0.5rem;
    }
    .user {
      color: #cfe6de;
      max-width: 180px;
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }
    /* On narrower screens, drop the email so the bar stays on one line (it's still in the tooltip of Log out). */
    @media (max-width: 1180px) {
      .user {
        display: none;
      }
      .switcher select {
        max-width: 190px;
      }
    }
    .visually-hidden {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip-path: inset(50%);
    }
  `,
})
export class Shell implements OnInit {
  protected readonly auth = inject(AuthService);
  protected readonly shops = inject(ShopContext);
  private readonly router = inject(Router);
  private readonly toasts = inject(ToastService);

  protected readonly loadError = signal<string | null>(null);

  protected readonly links = [
    { path: '/', label: 'Dashboard' },
    { path: '/import', label: 'Import' },
    { path: '/products', label: 'Products' },
    { path: '/materials', label: 'Materials' },
    { path: '/fees', label: 'Fees' },
    { path: '/shops', label: 'Shops' },
  ];

  async ngOnInit(): Promise<void> {
    try {
      await this.shops.refresh();
    } catch (error) {
      this.loadError.set(describeError(error));
    }
  }

  protected selectShop(event: Event): void {
    this.shops.select(Number((event.target as HTMLSelectElement).value));
  }

  protected async logout(): Promise<void> {
    try {
      await this.auth.logout();
    } catch {
      // Logged out locally anyway; the cookie expires on its own.
    }
    this.shops.clear();
    this.toasts.show('Logged out.');
    await this.router.navigateByUrl('/login');
  }
}
