import { HttpInterceptorFn } from '@angular/common/http';
import { environment } from '../../../environments/environment';
import { generateSecureUuid } from '../utils/secure-id';

const MUTATING_METHODS = new Set(['POST', 'PUT', 'PATCH']);

export const idempotencyInterceptor: HttpInterceptorFn = (req, next) => {
  const isApiUrl =
    req.url.startsWith(environment.apiUrl) ||
    req.url.includes('/api/') ||
    req.url.startsWith('api/');

  if (
    isApiUrl &&
    MUTATING_METHODS.has(req.method.toUpperCase()) &&
    !req.headers.has('X-Idempotency-Key') &&
    !req.headers.has('Idempotency-Key')
  ) {
    req = req.clone({
      setHeaders: {
        'X-Idempotency-Key': generateSecureUuid()
      }
    });
  }

  return next(req);
};
