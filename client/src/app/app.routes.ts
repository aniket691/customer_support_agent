import { Routes } from '@angular/router';
import { adminGuard, authGuard } from './core/auth.guard';

export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./features/login/login').then((m) => m.LoginPage) },
  { path: 'support', canActivate: [authGuard], loadComponent: () => import('./features/support/support').then((m) => m.SupportPage) },
  { path: 'admin', canActivate: [authGuard, adminGuard], loadComponent: () => import('./features/admin/admin').then((m) => m.AdminPage) },
  { path: '', pathMatch: 'full', redirectTo: 'support' },
];
