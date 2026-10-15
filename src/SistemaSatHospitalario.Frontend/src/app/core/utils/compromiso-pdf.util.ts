/**
 * Utilidad unificada para construcción y normalización de DTOs de Compromiso,
 * Conformidad de Servicios y Garantías Mobiliarias / Inmobiliarias.
 * Reutilizada en Facturación, Receivables y Expediente.
 */

export interface PatientDocInfo {
  nombre: string;
  apellidos?: string;
  cedula: string;
  direccion?: string;
  telefono?: string;
  fechaNacimiento?: string;
}

export interface ResponsableDocInfo {
  nombreResp: string;
  relacionResp: string;
  cedulaResp: string;
  direccionResp?: string;
  telefonoResp?: string;
}

export interface GarantiaItemDoc {
  descripcion: string;
  valorEstimado?: number;
}

export function calcularEdad(fechaNacimiento?: string): number {
  if (!fechaNacimiento) return 0;
  const today = new Date();
  const birth = new Date(fechaNacimiento);
  let age = today.getFullYear() - birth.getFullYear();
  const m = today.getMonth() - birth.getMonth();
  if (m < 0 || (m === 0 && today.getDate() < birth.getDate())) {
    age--;
  }
  return age;
}

export function buildCompromisoDto(params: {
  cuentaPorCobrarId?: string | null;
  patient: PatientDocInfo;
  responsable?: ResponsableDocInfo;
  conceptosTexto: string;
  montoTotal: number;
  diasLiquidar?: number;
  cuotas?: number;
  quienAutorizo?: string | null;
  doctorProcedimiento?: string | null;
  informacionAdicional?: string | null;
  esPagoCompletado?: boolean;
  fechaCompromiso?: string;
  garantias?: GarantiaItemDoc[];
  anexarGarantia?: boolean;
}): any {
  const dias = params.diasLiquidar && params.diasLiquidar > 0 ? params.diasLiquidar : 21;
  const cuotas = params.cuotas && params.cuotas > 0 ? params.cuotas : 1;
  const p = params.patient;
  const r = params.responsable || {
    nombreResp: `${p.nombre} ${p.apellidos || ''}`.trim(),
    relacionResp: 'Titular',
    cedulaResp: p.cedula,
    direccionResp: p.direccion || 'No especificada',
    telefonoResp: p.telefono || 'No especificado'
  };

  const validGarantias = (params.garantias || []).filter(g => g.descripcion && g.descripcion.trim() !== '');
  const totalGarantias = validGarantias.reduce((acc, curr) => acc + (curr.valorEstimado || 0), 0);
  const descGarantias = validGarantias.map(g => g.descripcion).join(', ');

  const fechaBase = params.fechaCompromiso ? new Date(params.fechaCompromiso) : new Date();

  return {
    cuentaPorCobrarId: params.cuentaPorCobrarId || null,
    nombreResponsable: r.nombreResp,
    relacionResponsable: r.relacionResp,
    cedulaResponsable: r.cedulaResp,
    direccionResponsable: r.direccionResp || 'No especificada',
    telefonoResponsable: r.telefonoResp || 'No especificado',
    conceptos: params.conceptosTexto,
    nombrePaciente: `${p.nombre} ${p.apellidos || ''}`.trim(),
    edadPaciente: calcularEdad(p.fechaNacimiento),
    cedulaPaciente: p.cedula,
    direccionPaciente: p.direccion || 'No especificada',
    telefonoPaciente: p.telefono || 'No especificado',
    montoTotal: params.montoTotal,
    diasLiquidar: dias,
    cuotas: cuotas,
    montoGarantia: totalGarantias,
    descripcionGarantia: descGarantias,
    garantiasItems: validGarantias,
    quienAutorizo: params.quienAutorizo || null,
    doctorProcedimiento: params.doctorProcedimiento || null,
    informacionAdicional: params.informacionAdicional || null,
    esPagoCompletado: params.esPagoCompletado ?? false,
    fechaCompromiso: fechaBase.toISOString(),
    fechaVencimiento: new Date(fechaBase.getTime() + (dias * 24 * 60 * 60 * 1000)).toISOString(),
    anexarGarantia: params.anexarGarantia ?? false,
    nombreFiador: '',
    cedulaFiador: '',
    telefonoFiador: '',
    direccionFiador: ''
  };
}
