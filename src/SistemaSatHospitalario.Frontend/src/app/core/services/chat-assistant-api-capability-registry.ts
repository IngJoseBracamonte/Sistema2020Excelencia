/**
 * Registro de capacidades de lectura del asistente.
 *
 * La existencia de un controlador no implica que el modelo pueda escribir en él.
 * Las mutaciones se exponen únicamente como herramientas tipadas que validan DTOs
 * y datos de catálogo antes de pedir confirmación al usuario.
 */
export interface ApiReadCapability {
  controller: string;
  domain: string;
  label: string;
}

const READ_CAPABILITIES: readonly ApiReadCapability[] = [
  { controller: 'AdminSettings', domain: 'configuracion', label: 'Configuración administrativa' },
  { controller: 'AdmisionSettings', domain: 'admision', label: 'Configuración de admisión' },
  { controller: 'AsignacionHonorarios', domain: 'honorarios', label: 'Asignación de honorarios' },
  { controller: 'HonorarioConfig', domain: 'honorarios', label: 'Configuración de honorarios' },
  { controller: 'HonorariumRules', domain: 'honorarios', label: 'Reglas de honorarios' },
  { controller: 'Inventory', domain: 'inventario', label: 'Inventario' },
  { controller: 'Appointments', domain: 'agenda', label: 'Agenda médica' },
  { controller: 'AreaClinica', domain: 'hospitalizacion', label: 'Hospitalización' },
  { controller: 'Billing', domain: 'facturacion', label: 'Facturación' },
  { controller: 'Caja', domain: 'caja', label: 'Caja' },
  { controller: 'Catalog', domain: 'catalogo', label: 'Catálogo de servicios' },
  { controller: 'Convenios', domain: 'convenios', label: 'Convenios' },
  { controller: 'CuentasPorPagar', domain: 'cxp', label: 'Cuentas por pagar' },
  { controller: 'Dashboard', domain: 'reportes', label: 'Dashboard' },
  { controller: 'Diagnostics', domain: 'diagnostico-tecnico', label: 'Diagnóstico técnico' },
  { controller: 'Enfermeria', domain: 'enfermeria', label: 'Enfermería' },
  { controller: 'Especialidades', domain: 'agenda', label: 'Especialidades' },
  { controller: 'GlobalSettings', domain: 'configuracion', label: 'Configuración global' },
  { controller: 'Imaging', domain: 'imagenes', label: 'Rayos X y tomografía' },
  { controller: 'Medicos', domain: 'agenda', label: 'Médicos' },
  { controller: 'PabellonFinanzas', domain: 'pabellon', label: 'Finanzas quirúrgicas' },
  { controller: 'PabellonInsumos', domain: 'pabellon', label: 'Insumos quirúrgicos' },
  { controller: 'PabellonOrdenes', domain: 'pabellon', label: 'Órdenes quirúrgicas' },
  { controller: 'PabellonRequisitos', domain: 'pabellon', label: 'Requisitos quirúrgicos' },
  { controller: 'PabellonTraslados', domain: 'pabellon', label: 'Traslados quirúrgicos' },
  { controller: 'PedidoInterSede', domain: 'multi-sede', label: 'Pedidos entre sedes' },
  { controller: 'Receivables', domain: 'cxc', label: 'Cuentas por cobrar' },
  { controller: 'ReciboFactura', domain: 'facturacion', label: 'Recibos y facturas' },
  { controller: 'Sede', domain: 'multi-sede', label: 'Sedes' },
  { controller: 'Seguros', domain: 'seguros', label: 'Seguros' },
  { controller: 'Notifications', domain: 'notificaciones', label: 'Notificaciones' },
  { controller: 'Reposicion', domain: 'inventario', label: 'Reposición' },
  { controller: 'Reports', domain: 'reportes', label: 'Reportes' },
  { controller: 'Security', domain: 'seguridad', label: 'Auditoría de seguridad' },
  { controller: 'Tickets', domain: 'soporte', label: 'Tickets de soporte' }
] as const;

const BLOCKED_CONTROLLERS = new Set([
  'auth',
  'chatassistant',
  'chatassistantdata',
  // Estos controladores pueden devolver información clínica o identificable.
  // Se habilitarán mediante consultas locales tipadas, sin enviar criterios al LLM.
  'patient',
  'validation',
  'triage',
  'expediente'
]);

const BLOCKED_ROUTE_SEGMENTS = new Set([
  'delete', 'softdelete', 'eliminar', 'desactivar', 'anular', 'cancelar',
  'cancel', 'baja', 'remove', 'purge', 'revert', 'revertir', 'void',
  'deactivate', 'annul'
]);

const SENSITIVE_QUERY_KEYS = /(?:cedula|documento|nombre|apellido|telefono|celular|phone|email|correo|direccion|historia|diagnostico|paciente|patient|token|secret|password|jwt|^(?:q|filter|search|searchterm|query)$)/i;

export class ApiCapabilityRegistry {
  static readonly capabilities = READ_CAPABILITIES;

  static validateRequest(
    method: string,
    path: string,
    body?: unknown,
    query?: Record<string, unknown>
  ): string | null {
    const normalizedMethod = method.trim().toUpperCase();

    if (normalizedMethod !== 'GET') {
      if (this.containsForbiddenMutation(body)) {
        return 'El cuerpo intenta anular, desactivar o eliminar información. La operación fue bloqueada.';
      }
      return 'Las mutaciones genéricas están bloqueadas. Usa un flujo tipado del asistente con confirmación explícita.';
    }

    if (body !== undefined && body !== null) {
      return 'Las consultas GET no pueden incluir un cuerpo JSON.';
    }

    if (!path.startsWith('/api/') ||
        path.includes('..') ||
        path.includes('//') ||
        path.includes('\\') ||
        path.includes('?') ||
        path.includes('#') ||
        path.includes('%') ||
        /[\u0000-\u001f]/.test(path)) {
      return 'La ruta debe ser relativa, segura y comenzar por /api/.';
    }

    const segments = path.split('/').filter(Boolean);
    if (segments.length < 2 || segments[0].toLowerCase() !== 'api') {
      return 'La ruta solicitada no es válida para el asistente.';
    }

    const controllerKey = this.normalizeSegment(segments[1]);
    if (BLOCKED_CONTROLLERS.has(controllerKey)) {
      return 'Este controlador requiere un flujo local tipado y no está disponible para consultas enviadas al proveedor de IA.';
    }

    const capability = READ_CAPABILITIES.find(
      item => this.normalizeSegment(item.controller) === controllerKey
    );
    if (!capability) {
      return 'El controlador solicitado no está registrado en ApiCapabilityRegistry.';
    }

    if (segments.slice(2).some(segment => {
      const normalized = this.normalizeSegment(segment);
      return [...BLOCKED_ROUTE_SEGMENTS].some(blocked => normalized.includes(blocked));
    })) {
      return 'Las rutas de eliminación, anulación, cancelación, reversión o desactivación están bloqueadas.';
    }

    if (query && Object.keys(query).some(key => SENSITIVE_QUERY_KEYS.test(key))) {
      return 'Los parámetros de consulta contienen datos identificables o sensibles que no pueden enviarse al proveedor de IA.';
    }

    return null;
  }

  static getDomainLabel(path: string): string {
    const controller = path.split('/').filter(Boolean)[1] ?? '';
    const capability = READ_CAPABILITIES.find(
      item => this.normalizeSegment(item.controller) === this.normalizeSegment(controller)
    );
    return capability?.label ?? 'Consulta de API';
  }

  private static containsForbiddenMutation(value: unknown): boolean {
    if (Array.isArray(value)) {
      return value.some(item => this.containsForbiddenMutation(item));
    }

    if (value === null || typeof value !== 'object') {
      return false;
    }

    for (const [key, nested] of Object.entries(value as Record<string, unknown>)) {
      const normalizedKey = this.normalizeSegment(key);
      if (['estadoid', 'statusid', 'deletedat', 'deletedby'].includes(normalizedKey)) {
        return true;
      }

      if (['activo', 'isactive', 'active', 'habilitado', 'enabled'].includes(normalizedKey) && nested === false) {
        return true;
      }

      if ([
        'anulado', 'esanulado', 'isvoid', 'cancelado', 'escancelado',
        'iscancelled', 'iscanceled', 'eliminado', 'iseliminado',
        'deleted', 'isdeleted', 'removed', 'isremoved'
      ].includes(normalizedKey) && nested === true) {
        return true;
      }

      if (['estado', 'status', 'situacion'].includes(normalizedKey) &&
          typeof nested === 'string' &&
          /anulad|cancel|elimin|desactiv|inactiv|baja|revert/i.test(nested)) {
        return true;
      }

      if (this.containsForbiddenMutation(nested)) {
        return true;
      }
    }

    return false;
  }

  private static normalizeSegment(value: string): string {
    return value
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .replace(/[^a-zA-Z0-9]/g, '')
      .toLowerCase();
  }
}
