import { HttpInterceptorFn } from '@angular/common/http';
import { environment } from '../../../environments/environment';
import { generateSecureUuid } from '../utils/secure-id';

const MUTATING_METHODS = new Set(['POST', 'PUT', 'PATCH']);

function isPlainJsonObject(value: unknown): value is Record<string, unknown> {
  return (
    typeof value === 'object' &&
    value !== null &&
    Object.getPrototypeOf(value) === Object.prototype
  );
}

export const idempotencyInterceptor: HttpInterceptorFn = (req, next) => {
  const isApiUrl =
    req.url.startsWith(environment.apiUrl) ||
    req.url.includes('/api/') ||
    req.url.startsWith('api/');

  if (isApiUrl && MUTATING_METHODS.has(req.method.toUpperCase())) {
    const existingKey =
      req.headers.get('X-Idempotency-Key')?.trim() ||
      req.headers.get('Idempotency-Key')?.trim();
    const key = existingKey || generateSecureUuid();

    const setHeaders: Record<string, string> = {};
    if (!req.headers.get('X-Idempotency-Key')?.trim()) {
      setHeaders['X-Idempotency-Key'] = key;
    }
    if (!req.headers.get('Idempotency-Key')?.trim()) {
      setHeaders['Idempotency-Key'] = key;
    }

    const shouldAugmentBody =
      isPlainJsonObject(req.body) &&
      (typeof req.body['idempotencyKey'] !== 'string' || !req.body['idempotencyKey'].trim());

    req = req.clone({
      setHeaders,
      ...(shouldAugmentBody ? { body: { ...(req.body as Record<string, unknown>), idempotencyKey: key } } : {})
    });
  }

  return next(req);
};
