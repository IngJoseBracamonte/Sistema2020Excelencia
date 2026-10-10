import { extractErrorMessage } from './error-handler.util';
import { HttpErrorResponse } from '@angular/common/http';

describe('extractErrorMessage Utility', () => {
  it('debe extraer el mensaje de "detail" en ProblemDetails estándar RFC 7807', () => {
    const errorResponse = new HttpErrorResponse({
      error: {
        type: 'https://tools.ietf.org/html/rfc7231#section-6.5.1',
        title: 'Bad Request',
        status: 400,
        detail: 'La tasa de cambio oficial debe ser estrictamente positiva.'
      },
      status: 400,
      statusText: 'Bad Request'
    });

    const result = extractErrorMessage(errorResponse);
    expect(result).toBe('La tasa de cambio oficial debe ser estrictamente positiva.');
  });

  it('debe extraer el mensaje de "message" si está presente en el cuerpo de error', () => {
    const errorResponse = new HttpErrorResponse({
      error: { message: 'Fallo de concurrencia al actualizar la cuenta por cobrar.' },
      status: 409
    });

    const result = extractErrorMessage(errorResponse);
    expect(result).toBe('Fallo de concurrencia al actualizar la cuenta por cobrar.');
  });

  it('debe extraer el mensaje de "error" si viene como string en err.error.error', () => {
    const errorResponse = new HttpErrorResponse({
      error: { error: 'Acceso denegado al módulo financiero.' },
      status: 403
    });

    const result = extractErrorMessage(errorResponse);
    expect(result).toBe('Acceso denegado al módulo financiero.');
  });

  it('debe concatenar los mensajes de ValidationProblemDetails cuando viene "errors" como diccionario', () => {
    const errorResponse = new HttpErrorResponse({
      error: {
        title: 'One or more validation errors occurred.',
        status: 400,
        errors: {
          Monto: ['El monto abonado no puede ser negativo.'],
          MetodoPago: ['El método de pago es requerido.']
        }
      },
      status: 400
    });

    const result = extractErrorMessage(errorResponse);
    expect(result).toContain('El monto abonado no puede ser negativo.');
    expect(result).toContain('El método de pago es requerido.');
  });

  it('debe soportar cuando err.error es una cadena de texto plana', () => {
    const errorResponse = new HttpErrorResponse({
      error: 'Error crítico interno de la base de datos MySQL.',
      status: 500
    });

    const result = extractErrorMessage(errorResponse);
    expect(result).toBe('Error crítico interno de la base de datos MySQL.');
  });

  it('debe extraer "title" si no hay detail, message ni errors', () => {
    const errorResponse = new HttpErrorResponse({
      error: { title: 'Recurso no encontrado en el servidor' },
      status: 404
    });

    const result = extractErrorMessage(errorResponse);
    expect(result).toBe('Recurso no encontrado en el servidor');
  });

  it('debe utilizar el fallback personalizado provisto si no se encuentra información en el error', () => {
    const errorResponse = new HttpErrorResponse({
      error: null,
      status: 503
    });

    const result = extractErrorMessage(errorResponse, 'Servicio temporalmente no disponible.');
    expect(result).toBe('Servicio temporalmente no disponible.');
  });

  it('debe ser defensivo ante entradas nulas o indefinidas devolviendo el fallback por defecto', () => {
    const result = extractErrorMessage(null);
    expect(result).toBe('Ha ocurrido un error inesperado al procesar la solicitud.');
  });
});
