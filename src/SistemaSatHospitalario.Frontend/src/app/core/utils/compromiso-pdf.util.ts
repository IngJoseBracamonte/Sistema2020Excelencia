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
  celular?: string;
  codigoCelular?: string;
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

/**
 * Normaliza y formatea un número de teléfono en formato estándar venezolano:
 * Ejemplos: "0414-3519889", "0416-1234567", "0424-9876543", "0273-5321122"
 */
export function formatTelefonoVenezolano(codigo?: string, numero?: string): string {
  const numRaw = (numero || '').trim();
  const codRaw = (codigo || '').trim();

  if (!numRaw && !codRaw) {
    return 'No especificado';
  }

  // Si no hay número pero hay código
  if (!numRaw) {
    return codRaw;
  }

  // Si el número ya viene con guión y tiene formato código-número
  if (/^0(414|424|412|416|426|422|273|274|251|212|281|241)-\d{7}$/.test(numRaw)) {
    return numRaw;
  }

  // Extraer solo dígitos
  const cleanDigits = numRaw.replace(/\D/g, '');

  // 11 dígitos empezando por 04 o 02 (ej: 04143519889)
  if (cleanDigits.length === 11 && (cleanDigits.startsWith('04') || cleanDigits.startsWith('02'))) {
    return `${cleanDigits.slice(0, 4)}-${cleanDigits.slice(4)}`;
  }

  // 10 dígitos empezando por 4 o 2 (ej: 4143519889)
  if (cleanDigits.length === 10 && (cleanDigits.startsWith('4') || cleanDigits.startsWith('2'))) {
    return `0${cleanDigits.slice(0, 3)}-${cleanDigits.slice(3)}`;
  }

  // Si son 7 dígitos locales (ej: 3519889)
  if (cleanDigits.length === 7) {
    const cod = codRaw ? (codRaw.startsWith('0') ? codRaw : `0${codRaw}`) : '0414';
    return `${cod}-${cleanDigits}`;
  }

  // Si el código está presente y no está contenido en el número
  if (codRaw && !numRaw.includes(codRaw)) {
    const cod = codRaw.startsWith('0') ? codRaw : `0${codRaw}`;
    return `${cod}-${cleanDigits || numRaw}`;
  }

  return numRaw;
}

export function buildCompromisoDto(params: {
  cuentaPorCobrarId?: string | null;
  patient: PatientDocInfo;
  responsable?: ResponsableDocInfo;
  conceptosTexto: string;
  montoTotal: number;
  montoAbonado?: number;
  saldoPendiente?: number;
  abonosReconocidos?: Array<{ fechaPago?: string; metodoPago: string; referencia?: string; montoEquivalenteUSD: number }>;
  diasLiquidar?: number;
  cuotas?: number;
  quienAutorizo?: string | null;
  doctorProcedimiento?: string | null;
  informacionAdicional?: string | null;
  esPagoCompletado?: boolean;
  fechaCompromiso?: string;
  fechaVencimiento?: string | null;
  garantias?: GarantiaItemDoc[];
  anexarGarantia?: boolean;
}): any {
  const dias = params.diasLiquidar && params.diasLiquidar > 0 ? params.diasLiquidar : 21;
  const cuotas = params.cuotas && params.cuotas > 0 ? params.cuotas : 1;
  const p = params.patient;

  const telPaciente = formatTelefonoVenezolano(
    p.codigoCelular,
    p.telefono || p.celular
  );

  const r = params.responsable || {
    nombreResp: `${p.nombre} ${p.apellidos || ''}`.trim(),
    relacionResp: 'Titular',
    cedulaResp: p.cedula,
    direccionResp: p.direccion || 'No especificada',
    telefonoResp: telPaciente
  };

  const telResponsable = r.telefonoResp && r.telefonoResp !== 'No especificado'
    ? formatTelefonoVenezolano(undefined, r.telefonoResp)
    : telPaciente;

  const validGarantias = (params.garantias || []).filter(g => g.descripcion && g.descripcion.trim() !== '');
  const totalGarantias = validGarantias.reduce((acc, curr) => acc + (curr.valorEstimado || 0), 0);
  const descGarantias = validGarantias.map(g => g.descripcion).join(', ');

  const montoTotal = Math.max(0, Number((params.montoTotal ?? 0).toFixed(2)));
  const pagoCompletadoSinDesglose = params.esPagoCompletado === true &&
    (params.montoAbonado ?? 0) <= 0 &&
    (params.saldoPendiente === undefined || params.saldoPendiente <= 0);
  const montoAbonadoEntrada = pagoCompletadoSinDesglose
    ? montoTotal
    : params.montoAbonado !== undefined
      ? Math.min(montoTotal, Math.max(0, Number(params.montoAbonado.toFixed(2))))
      : params.saldoPendiente !== undefined
        ? Math.min(montoTotal, Math.max(0, Number((montoTotal - params.saldoPendiente).toFixed(2))))
        : 0;
  const diff = montoTotal - montoAbonadoEntrada;
  const saldoPendiente = params.esPagoCompletado ? 0 : (diff <= 0.005 ? 0 : Number(diff.toFixed(2)));
  const montoAbonado = params.esPagoCompletado && diff <= 0.005
    ? montoTotal
    : montoAbonadoEntrada;
  const fechaBase = params.fechaCompromiso ? new Date(params.fechaCompromiso) : new Date();
  const parsedVencimiento = params.fechaVencimiento ? new Date(params.fechaVencimiento) : null;
  const fechaVenc = parsedVencimiento && !Number.isNaN(parsedVencimiento.getTime())
    ? parsedVencimiento
    : new Date(fechaBase.getTime() + (dias * 24 * 60 * 60 * 1000));

  return {
    cuentaPorCobrarId: params.cuentaPorCobrarId || null,
    nombreResponsable: r.nombreResp,
    relacionResponsable: r.relacionResp,
    cedulaResponsable: r.cedulaResp,
    direccionResponsable: r.direccionResp || 'No especificada',
    telefonoResponsable: telResponsable,
    conceptos: params.conceptosTexto,
    nombrePaciente: `${p.nombre} ${p.apellidos || ''}`.trim(),
    edadPaciente: calcularEdad(p.fechaNacimiento),
    cedulaPaciente: p.cedula,
    direccionPaciente: p.direccion || 'No especificada',
    telefonoPaciente: telPaciente,
    montoTotal,
    montoAbonado,
    saldoPendiente,
    abonosReconocidos: params.abonosReconocidos || [],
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
    fechaVencimiento: fechaVenc.toISOString(),
    anexarGarantia: params.anexarGarantia ?? false,
    nombreFiador: '',
    cedulaFiador: '',
    telefonoFiador: '',
    direccionFiador: ''
  };
}
