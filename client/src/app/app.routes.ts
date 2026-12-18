import { Routes } from '@angular/router';
import { authGuard, guestGuard } from './core/auth.guard';

// Each page is loaded only when you first visit it ("lazy loading"), so the first page appears faster.
export const routes: Routes = [
  {
    path: 'login',
    canActivate: [guestGuard],
    title: 'Log in - MakerLedger',
    loadComponent: () => import('./features/auth/login.page').then((m) => m.LoginPage),
  },
  {
    path: 'register',
    canActivate: [guestGuard],
    title: 'Create account - MakerLedger',
    loadComponent: () => import('./features/auth/register.page').then((m) => m.RegisterPage),
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./layout/shell').then((m) => m.Shell),
    children: [
      { path: '', title: 'Dashboard - MakerLedger', loadComponent: () => import('./features/dashboard/dashboard.page').then((m) => m.DashboardPage) },
      { path: 'import', title: 'Import orders - MakerLedger', loadComponent: () => import('./features/import/import.page').then((m) => m.ImportPage) },
      { path: 'products', title: 'Products - MakerLedger', loadComponent: () => import('./features/products/products.page').then((m) => m.ProductsPage) },
      { path: 'materials', title: 'Materials - MakerLedger', loadComponent: () => import('./features/materials/materials.page').then((m) => m.MaterialsPage) },
      { path: 'fees', title: 'Fees - MakerLedger', loadComponent: () => import('./features/fees/fees.page').then((m) => m.FeesPage) },
      { path: 'shops', title: 'Shops - MakerLedger', loadComponent: () => import('./features/shops/shops.page').then((m) => m.ShopsPage) },
    ],
  },
  { path: '**', redirectTo: '' },
];
