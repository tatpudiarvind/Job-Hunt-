import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { AuthService } from './auth.service';
import { environment } from '../../environments/environment';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const token = auth.token();
  const isApi = req.url.startsWith(environment.apiBaseUrl);
  const request = token && isApi ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;
  return next(request).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status === 401 && isApi && !req.url.includes('/api/auth/')) auth.clear();
      return throwError(() => error);
    })
  );
};

export function describeError(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) return 'The local API is unavailable. Start the API and try again.';
    const body = error.error;
    if (body && typeof body === 'object') {
      if (typeof body['error'] === 'string') return body['error'];
      if (typeof body['detail'] === 'string') return body['detail'];
      // A validation answer carries a general title and the reasons. The reasons are what the user can act on.
      const reasons = validationReasons(body['errors']);
      if (reasons) return reasons;
      if (typeof body['title'] === 'string') return body['title'];
    }
    return `${error.status} ${error.statusText}`;
  }
  return 'Unexpected error.';
}

function validationReasons(errors: unknown): string {
  if (!errors || typeof errors !== 'object') return '';
  return Object.values(errors as Record<string, unknown>)
    .flatMap(value => (Array.isArray(value) ? value : [value]))
    .filter((reason): reason is string => typeof reason === 'string' && reason.trim().length > 0)
    .join(' ');
}
