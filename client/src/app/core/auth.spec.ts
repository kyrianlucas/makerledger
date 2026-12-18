import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { authGuard } from './auth.guard';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

describe('auth', () => {
  let http: HttpTestingController;
  let auth: AuthService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
  });

  afterEach(() => http.verify());

  function runGuard(url: string): Promise<boolean | UrlTree> {
    return TestBed.runInInjectionContext(
      () => authGuard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot) as Promise<boolean | UrlTree>,
    );
  }

  it('remembers the user when the session cookie is still valid', async () => {
    const loaded = auth.ensureLoaded();
    http.expectOne('/api/auth/manage/info').flush({ email: 'demo@makerledger.test' });

    expect(await loaded).toBe(true);
    expect(auth.userEmail()).toBe('demo@makerledger.test');
  });

  it('asks the server only once', async () => {
    const first = auth.ensureLoaded();
    http.expectOne('/api/auth/manage/info').flush({ email: 'a@b.test' });
    await first;

    expect(await auth.ensureLoaded()).toBe(true);
    http.expectNone('/api/auth/manage/info');
  });

  it('sends logged-out visitors to /login and remembers where they were going', async () => {
    const result = runGuard('/products');
    http.expectOne('/api/auth/manage/info').flush(null, { status: 401, statusText: 'Unauthorized' });

    const tree = (await result) as UrlTree;
    expect(TestBed.inject(Router).serializeUrl(tree)).toBe('/login?returnUrl=%2Fproducts');
  });

  it('logs in with a cookie, not a token', async () => {
    const login = auth.login('demo@makerledger.test', 'secret-password-1');
    const request = http.expectOne('/api/auth/login?useCookies=true');
    expect(request.request.body).toEqual({ email: 'demo@makerledger.test', password: 'secret-password-1' });
    request.flush(null);

    await login;
    expect(auth.isLoggedIn()).toBe(true);
  });

  it('forgets the user when any API call answers 401', async () => {
    const loaded = auth.ensureLoaded();
    http.expectOne('/api/auth/manage/info').flush({ email: 'a@b.test' });
    await loaded;
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    const call = firstValueFrom(TestBed.inject(HttpClient).get('/api/shops'));
    http.expectOne('/api/shops').flush(null, { status: 401, statusText: 'Unauthorized' });

    await expect(call).rejects.toBeTruthy();
    expect(auth.isLoggedIn()).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/login'], expect.anything());
  });
});
