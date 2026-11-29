import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { XsrfStore } from './xsrf.store';

export const credentialsInterceptor: HttpInterceptorFn = (request, next) => {
  const token = inject(XsrfStore).token();
  const headers = token && !['GET', 'HEAD', 'OPTIONS'].includes(request.method)
    ? request.headers.set('X-XSRF-TOKEN', token)
    : request.headers;
  return next(request.clone({ withCredentials: true, headers }));
};
