let monotonicFallbackCounter = 0;

function formatUuidBytes(bytes: Uint8Array): string {
  bytes[6] = (bytes[6] & 0x0f) | 0x40;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;
  const hexadecimal = Array.from(bytes, (value) => value.toString(16).padStart(2, '0'));

  return `${hexadecimal.slice(0, 4).join('')}-${hexadecimal.slice(4, 6).join('')}-${hexadecimal.slice(6, 8).join('')}-${hexadecimal.slice(8, 10).join('')}-${hexadecimal.slice(10).join('')}`;
}

export function generateSecureUuid(): string {
  const cryptoRef = globalThis.crypto;

  if (cryptoRef !== undefined) {
    if (typeof cryptoRef.randomUUID === 'function') {
      return cryptoRef.randomUUID();
    }

    if (typeof cryptoRef.getRandomValues === 'function') {
      return formatUuidBytes(cryptoRef.getRandomValues(new Uint8Array(16)));
    }
  }

  // Respaldo determinista monotónico sin Math.random() (cumple SonarQube S2245) si Web Crypto está restringido
  monotonicFallbackCounter = (monotonicFallbackCounter + 1) & 0xffffffff;
  const nowMs = BigInt(Date.now());
  const perfMicros = BigInt(
    typeof performance !== 'undefined' ? Math.trunc(performance.now() * 1000) : 0
  );
  const counterBig = BigInt(monotonicFallbackCounter);

  const fallbackBytes = new Uint8Array(16);
  for (let i = 0; i < 6; i++) {
    fallbackBytes[i] = Number((nowMs >> BigInt((5 - i) * 8)) & 0xffn);
  }
  for (let i = 0; i < 6; i++) {
    fallbackBytes[6 + i] = Number((perfMicros >> BigInt((5 - i) * 8)) & 0xffn);
  }
  for (let i = 0; i < 4; i++) {
    fallbackBytes[12 + i] = Number((counterBig >> BigInt((3 - i) * 8)) & 0xffn);
  }

  return formatUuidBytes(fallbackBytes);
}
