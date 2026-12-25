import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', loadComponent: () => import('./features/home/home').then(m => m.Home) },
  { path: 'book', loadComponent: () => import('./features/book/book').then(m => m.Book) },
  { path: 'booking/:token', loadComponent: () => import('./features/manage/manage').then(m => m.Manage) },
  { path: '**', redirectTo: '' }
];
