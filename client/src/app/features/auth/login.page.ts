import { Component, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { describeError } from '../../core/errors';

@Component({
  selector: 'app-login-page',
  imports: [FormsModule, RouterLink],
  template: `
    <main class="auth">
      <form class="card" (ngSubmit)="submit()" #form="ngForm">
        <div class="brand">MakerLedger</div>
        <p class="muted">True profit and inventory for your Etsy shops.</p>

        @if (error()) {
          <div class="notice error" role="alert">{{ error() }}</div>
        }

        <div class="field">
          <label for="email">Email</label>
          <input id="email" name="email" type="email" autocomplete="username" required [(ngModel)]="email" />
        </div>
        <div class="field">
          <label for="password">Password</label>
          <input id="password" name="password" type="password" autocomplete="current-password" required [(ngModel)]="password" />
        </div>

        <button type="submit" [disabled]="busy() || form.invalid">{{ busy() ? 'Logging in…' : 'Log in' }}</button>
        <p class="small muted" style="margin-top: 1rem">New here? <a routerLink="/register">Create an account</a></p>
      </form>
    </main>
  `,
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  /** Where to go after logging in (set by the guard when it sent you here). */
  readonly returnUrl = input<string>('/');

  protected email = '';
  protected password = '';
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async submit(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.login(this.email.trim(), this.password);
      await this.router.navigateByUrl(safeReturnUrl(this.returnUrl()));
    } catch (error) {
      // The API answers 401 for a wrong email OR password, on purpose: it doesn't reveal which emails exist.
      this.error.set(isUnauthorized(error) ? 'Wrong email or password. (After 5 tries the account is locked for 15 minutes.)' : describeError(error));
    } finally {
      this.busy.set(false);
      this.password = '';
    }
  }
}

function isUnauthorized(error: unknown): boolean {
  return typeof error === 'object' && error !== null && 'status' in error && (error as { status: number }).status === 401;
}

/** Only follow links inside this app ("/products"), never to another site ("//evil.example" or "https://…"). */
export function safeReturnUrl(url: string | null | undefined): string {
  return url && url.startsWith('/') && !url.startsWith('//') ? url : '/';
}
