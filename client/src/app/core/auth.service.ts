import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/**
 * Who is logged in.
 *
 * The login itself is a cookie the API sets ("HttpOnly", so this code can't read or steal it).
 * The browser sends it automatically. All we keep here is the email, to show in the header.
 * We ask the API "who am I?" (/api/auth/manage/info) when the app starts, so a page refresh keeps you logged in.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);

  /** undefined = haven't asked the server yet; null = not logged in. */
  private readonly email = signal<string | null | undefined>(undefined);

  readonly userEmail = computed(() => this.email() ?? null);
  readonly isLoggedIn = computed(() => !!this.email());
  readonly isKnown = computed(() => this.email() !== undefined);

  /** Asks the server once. Safe to call many times: later calls reuse the answer. */
  async ensureLoaded(): Promise<boolean> {
    if (this.email() === undefined) {
      try {
        const info = await firstValueFrom(this.http.get<{ email: string }>('/api/auth/manage/info'));
        this.email.set(info.email);
      } catch {
        this.email.set(null);
      }
    }
    return this.isLoggedIn();
  }

  async login(email: string, password: string): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/login?useCookies=true', { email, password }));
    this.email.set(email);
  }

  async register(email: string, password: string): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/register', { email, password }));
    await this.login(email, password);
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post('/api/auth/logout', {}));
    } finally {
      this.forget();
    }
  }

  /** Called when the server says 401 (e.g. the cookie expired). */
  forget(): void {
    this.email.set(null);
  }
}
