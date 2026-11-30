function extractString(value: unknown): string | null {
  if (typeof value === 'string') {
    const trimmed = value.trim();
    return trimmed.length > 0 ? trimmed : null;
  }
  return null;
}

function extractValidationErrors(errors: unknown): string | null {
  if (!errors || typeof errors !== 'object') {
    return null;
  }

  const messages: string[] = [];
  for (const val of Object.values(errors as Record<string, unknown>)) {
    if (Array.isArray(val)) {
      for (const item of val) {
        const str = extractString(item);
        if (str) {
          messages.push(str);
        }
      }
    } else {
      const str = extractString(val);
      if (str) {
        messages.push(str);
      }
    }
  }

  return messages.length > 0 ? messages.join(' ') : null;
}

function extractFromBodyObject(body: Record<string, unknown>): string | null {
  return (
    extractString(body['detail']) ??
    extractString(body['Detail']) ??
    extractString(body['message']) ??
    extractString(body['Message']) ??
    extractString(body['error']) ??
    extractString(body['Error']) ??
    extractValidationErrors(body['errors']) ??
    extractValidationErrors(body['Errors']) ??
    extractString(body['title']) ??
    extractString(body['Title'])
  );
}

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

  const directString = extractString(err);
  if (directString) {
    return directString;
  }

  const anyErr = err as Record<string, unknown>;
  const body = anyErr['error'] !== undefined ? anyErr['error'] : anyErr;

  const bodyString = extractString(body);
  if (bodyString) {
    return bodyString;
  }

  if (body && typeof body === 'object') {
    const extractedFromBody = extractFromBodyObject(body as Record<string, unknown>);
    if (extractedFromBody) {
      return extractedFromBody;
    }
  }

  return extractString(anyErr['message']) ?? fallbackMessage;
}
