import { generateSecureUuid } from './secure-id';

describe('generateSecureUuid', () => {
  const uuidV4Regex = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i;

  it('debe generar un UUID v4 válido y único en condiciones normales', () => {
    const first = generateSecureUuid();
    const second = generateSecureUuid();

    expect(uuidV4Regex.test(first)).toBeTrue();
    expect(uuidV4Regex.test(second)).toBeTrue();
    expect(first).not.toBe(second);
  });

  it('debe generar un UUID v4 válido sin lanzar excepción cuando randomUUID no está disponible en contextos HTTP', () => {
    const originalRandomUUID = globalThis.crypto?.randomUUID;

    try {
      if (globalThis.crypto) {
        Object.defineProperty(globalThis.crypto, 'randomUUID', {
          value: undefined,
          configurable: true
        });
      }

      const generated = generateSecureUuid();
      expect(uuidV4Regex.test(generated)).toBeTrue();
    } finally {
      if (globalThis.crypto && originalRandomUUID) {
        Object.defineProperty(globalThis.crypto, 'randomUUID', {
          value: originalRandomUUID,
          configurable: true
        });
      }
    }
  });
});
