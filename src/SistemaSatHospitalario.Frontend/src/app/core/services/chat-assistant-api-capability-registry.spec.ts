import { ApiCapabilityRegistry } from './chat-assistant-api-capability-registry';

describe('ApiCapabilityRegistry', () => {
  it('permite únicamente GET sobre controladores registrados', () => {
    expect(ApiCapabilityRegistry.validateRequest('GET', '/api/Inventory/stock')).toBeNull();
    expect(ApiCapabilityRegistry.validateRequest('GET', '/api/global-settings')).toBeNull();
    expect(ApiCapabilityRegistry.validateRequest('GET', '/api/PabellonOrdenes')).toBeNull();
  });

  it('bloquea escrituras genéricas aunque el método no sea DELETE', () => {
    expect(ApiCapabilityRegistry.validateRequest('POST', '/api/Medicos', { nombre: 'Dr. Demo' }))
      .toContain('mutaciones genéricas');
    expect(ApiCapabilityRegistry.validateRequest('PUT', '/api/AreaClinica/1', { activo: true }))
      .toContain('mutaciones genéricas');
    expect(ApiCapabilityRegistry.validateRequest('PATCH', '/api/Catalog/1', { precio: 5 }))
      .toContain('mutaciones genéricas');
  });

  it('detecta soft-delete anidado antes de rechazar una mutación genérica', () => {
    expect(ApiCapabilityRegistry.validateRequest('PATCH', '/api/AreaClinica/1', {
      metadata: { isActive: false }
    })).toContain('desactivar');
    expect(ApiCapabilityRegistry.validateRequest('POST', '/api/Billing/1', {
      estado: 'Anulada'
    })).toContain('anular');
  });

  it('rechaza rutas de autenticación, datos clínicos identificables y controladores desconocidos', () => {
    expect(ApiCapabilityRegistry.validateRequest('GET', '/api/Auth/login')).toContain('no está disponible');
    expect(ApiCapabilityRegistry.validateRequest('GET', '/api/Patient/search')).toContain('flujo local');
    expect(ApiCapabilityRegistry.validateRequest('GET', '/api/Validation/cedula')).toContain('flujo local');
    expect(ApiCapabilityRegistry.validateRequest('GET', '/api/NoExiste')).toContain('no está registrado');
  });

  it('rechaza path traversal, query embebida y rutas destructivas disfrazadas', () => {
    expect(ApiCapabilityRegistry.validateRequest('GET', '/api/Inventory/../../Auth/login')).not.toBeNull();
    expect(ApiCapabilityRegistry.validateRequest('GET', '/api/Inventory/stock?x=1')).not.toBeNull();
    expect(ApiCapabilityRegistry.validateRequest('GET', '/api/Inventory/stock/anular')).toContain('bloqueadas');
    expect(ApiCapabilityRegistry.validateRequest('GET', '//evil.example/api/Inventory')).not.toBeNull();
  });

  it('no permite enviar filtros personales al proveedor de IA', () => {
    expect(ApiCapabilityRegistry.validateRequest('GET', '/api/Inventory/stock', undefined, {
      cedula: '123456'
    })).toContain('sensibles');
  });
});
