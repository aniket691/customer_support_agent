import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, map, of, switchMap, tap } from 'rxjs';
import { ApiService } from './api.service';
import { SessionService } from './session.service';
import { XsrfStore } from './xsrf.store';

export const authGuard: CanActivateFn = () => {
  const session = inject(SessionService);
  const api = inject(ApiService);
  const xsrf = inject(XsrfStore);
  const router = inject(Router);
  if (session.user() && xsrf.token()) {
    return true;
  }
  return api.me().pipe(
    tap((user) => session.set(user)),
    switchMap(() => api.xsrf()),
    tap((issued) => xsrf.set(issued.token)),
    map(() => true),
    catchError(() => of(router.createUrlTree(['/login']))),
  );
};

export const adminGuard: CanActivateFn = () => {
  const session = inject(SessionService);
  return session.user()?.role === 'Admin' ? true : inject(Router).createUrlTree(['/support']);
};
