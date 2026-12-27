import { Routes } from '@angular/router';
import { adminGuard } from './core/admin-api';
import { authGuard, guestGuard } from './core/auth';

export const routes: Routes = [
  { path: '', loadComponent: () => import('./features/home/home').then(m => m.Home) },

  // Accounts
  { path: 'login', canActivate: [guestGuard], loadComponent: () => import('./features/auth/login').then(m => m.Login) },
  { path: 'register', canActivate: [guestGuard], loadComponent: () => import('./features/auth/register').then(m => m.Register) },
  { path: 'confirm-email', loadComponent: () => import('./features/auth/confirm-email').then(m => m.ConfirmEmail) },
  { path: 'forgot-password', loadComponent: () => import('./features/auth/forgot-password').then(m => m.ForgotPassword) },
  { path: 'reset-password', loadComponent: () => import('./features/auth/reset-password').then(m => m.ResetPassword) },

  // Signed-in clients
  { path: 'book', canActivate: [authGuard], loadComponent: () => import('./features/book/book').then(m => m.Book) },
  { path: 'my-bookings', canActivate: [authGuard], loadComponent: () => import('./features/my-bookings/my-bookings').then(m => m.MyBookings) },
  { path: 'booking/:token', canActivate: [authGuard], loadComponent: () => import('./features/manage/manage').then(m => m.Manage) },

  // The coach's portal
  {
    path: 'admin',
    canActivate: [adminGuard],
    loadComponent: () => import('./features/admin/admin-layout').then(m => m.AdminLayout),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'bookings' },
      { path: 'bookings', loadComponent: () => import('./features/admin/admin-bookings').then(m => m.AdminBookings) },
      { path: 'availability', loadComponent: () => import('./features/admin/admin-availability').then(m => m.AdminAvailability) },
      { path: 'clients', loadComponent: () => import('./features/admin/admin-clients').then(m => m.AdminClients) },
      { path: 'settings', loadComponent: () => import('./features/admin/admin-settings').then(m => m.AdminSettingsPage) },
    ]
  },

  { path: '**', redirectTo: '' }
];
