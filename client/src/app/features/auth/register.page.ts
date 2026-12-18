import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { describeError } from '../../core/errors';

@Component({
  selector: 'app-register-page',
  imports: [FormsModule, RouterLink],
  template: `
    <main class="auth">
      <form class="card" (ngSubmit)="submit()" #form="ngForm">
        <div class="brand">MakerLedger</div>
        <p class="muted">Create your account. Your shops and numbers are visible only to you.</p>

        @if (error()) {
          <div class="notice error" role="alert">{{ error() }}</div>
        }

        <div class="field">
          <label for="email">Email</label>
          <input id="email" name="email" type="email" autocomplete="username" required [(ngModel)]="email" />
        </div>
        <div class="field">
          <label for="password">Password</label>
          <input id="password" name="password" type="password" autocomplete="new-password" required minlength="10"
            [(ngModel)]="password" />
          <div class="hint">At least 10 characters, with an uppercase letter, a lowercase letter and a number.</div>
        </div>
        <div class="field">
          <label for="confirm">Confirm password</label>
          <input id="confirm" name="confirm" type="password" autocomplete="new-password" required [(ngModel)]="confirm" />
        </div>

        <button type="submit" [disabled]="busy() || form.invalid">{{ busy() ? 'Creating…' : 'Create account' }}</button>
        <p class="small muted" style="margin-top: 1rem">Already have an account? <a routerLink="/login">Log in</a></p>
      </form>
    </main>
  `,
})
export class RegisterPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected email = '';
  protected password = '';
  protected confirm = '';
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async submit(): Promise<void> {
    if (this.password !== this.confirm) {
      this.error.set("The two passwords don't match.");
      return;
    }

    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.register(this.email.trim(), this.password);
      await this.router.navigateByUrl('/shops');
    } catch (error) {
      this.error.set(describeError(error));
    } finally {
      this.busy.set(false);
    }
  }
}
