import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { ToastService } from './core/toast.service';

describe('App', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [App], providers: [provideRouter([])] }).compileComponents();
  });

  it('shows toasts and lets you dismiss them', async () => {
    const fixture = TestBed.createComponent(App);
    const toasts = TestBed.inject(ToastService);

    toasts.show('Saved.');
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;
    expect(element.querySelector('.toast')?.textContent).toContain('Saved.');

    (element.querySelector('.toast button') as HTMLButtonElement).click();
    await fixture.whenStable();
    expect(element.querySelector('.toast')).toBeNull();
  });
});
