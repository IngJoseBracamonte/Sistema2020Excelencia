import { HttpErrorResponse } from '@angular/common/http';

/**
 * Utilidad universal y resiliente para la extracción de mensajes de error de HTTP y excepciones.
 * Soporta estándares RFC 7807 (ProblemDetails / ValidationProblemDetails), respuestas de ASP.NET Core,
 * texto plano y fallbacks defensivos para evitar alertas genéricas o [object Object].
 */
export function extractErrorMessage(
  err: unknown,
  fallbackMessage: string = 'Ha ocurrido un error inesperado al procesar la solicitud.'
): string {
  if (!err) {
    return fallbackMessage;
  }

  if (typeof err === 'string') {
    return err.trim().length > 0 ? err.trim() : fallbackMessage;
  }

  const anyErr = err as Record<string, any>;
  const body = anyErr['error'] !== undefined ? anyErr['error'] : anyErr;

  if (typeof body === 'string') {
    return body.trim().length > 0 ? body.trim() : fallbackMessage;
  }

  if (body && typeof body === 'object') {
    // 1. ProblemDetails RFC 7807: 'detail'
    if (typeof body.detail === 'string' && body.detail.trim().length > 0) {
      return body.detail.trim();
    }

    // 2. Propiedad común 'message'
    if (typeof body.message === 'string' && body.message.trim().length > 0) {
      return body.message.trim();
    }

    // 3. Propiedad 'error' si es string
    if (typeof body.error === 'string' && body.error.trim().length > 0) {
      return body.error.trim();
    }

    // 4. ValidationProblemDetails: 'errors' (mapa de campos a arreglo de mensajes)
    if (body.errors && typeof body.errors === 'object') {
      const messages: string[] = [];
      const errorKeys = Object.keys(body.errors);
      for (const key of errorKeys) {
        const val = body.errors[key];
        if (Array.isArray(val)) {
          for (const item of val) {
            if (typeof item === 'string' && item.trim().length > 0) {
              messages.push(item.trim());
            }
          }
        } else if (typeof val === 'string' && val.trim().length > 0) {
          messages.push(val.trim());
        }
      }
      if (messages.length > 0) {
        return messages.join(' ');
      }
    }

    // 5. 'title' de RFC 7807 como último recurso del cuerpo
    if (typeof body.title === 'string' && body.title.trim().length > 0) {
      return body.title.trim();
    }
  }

  // 6. Si el objeto raíz tiene 'message' (ej. Error de JavaScript o HttpErrorResponse)
  if (typeof anyErr['message'] === 'string' && anyErr['message'].trim().length > 0) {
    return anyErr['message'].trim();
  }

  return fallbackMessage;
}
