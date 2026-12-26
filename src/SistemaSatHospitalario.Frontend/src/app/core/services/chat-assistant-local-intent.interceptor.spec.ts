import { ChatAssistantLocalIntentInterceptor } from './chat-assistant-local-intent.interceptor';

describe('ChatAssistantLocalIntentInterceptor', () => {
  let interceptor: ChatAssistantLocalIntentInterceptor;

  beforeEach(() => {
    interceptor = new ChatAssistantLocalIntentInterceptor();
  });

  it('detects a patient billing request and extracts a cédula locally', () => {
    const result = interceptor.intercept('¿Cuál fue la facturación de la cédula V-12345678 hoy?');

    expect(result.stepper).toBe('patientBilling');
    expect(result.patientDocument).toBe('12345678');
    expect(result.containsSensitiveIdentifier).toBeTrue();
  });

  it('detects patient billing when the document prefix is present without the word cédula', () => {
    const result = interceptor.intercept('Consulta la facturación V-12345678 ayer');

    expect(result.stepper).toBe('patientBilling');
    expect(result.patientDocument).toBe('12345678');
  });

  it('detects invoice items and extracts a numeric invoice reference', () => {
    const result = interceptor.intercept('¿Qué ítems se metieron en la factura 00452?');

    expect(result.stepper).toBe('invoiceItems');
    expect(result.invoiceNumber).toBe('00452');
  });

  it('detects a prefixed invoice reference', () => {
    const result = interceptor.intercept('Consultar recibo REC-2026-00125');

    expect(result.stepper).toBe('invoiceItems');
    expect(result.invoiceNumber).toBe('REC-2026-00125');
  });

  it('opens the product day stepper without forwarding the natural-language request', () => {
    const result = interceptor.intercept('Quiero ver los movimientos de un producto hoy');

    expect(result.stepper).toBe('productDay');
    expect(result.containsSensitiveIdentifier).toBeFalse();
  });

  it('opens the doctor consultations stepper locally', () => {
    const result = interceptor.intercept('¿Qué consultas tuvo el médico hoy?');

    expect(result.stepper).toBe('doctorConsultations');
  });

  it('blocks an unmatched personal document instead of forwarding it to an LLM', () => {
    const result = interceptor.intercept('El documento 12345678 pertenece al registro');

    expect(result.stepper).toBeNull();
    expect(result.containsSensitiveIdentifier).toBeTrue();
  });

  it('allows a general administrative request with no sensitive identifier', () => {
    const result = interceptor.intercept('Resume los indicadores agregados del inventario');

    expect(result.stepper).toBeNull();
    expect(result.containsSensitiveIdentifier).toBeFalse();
  });
});
