export interface ChatAssistantServerDate {
  fechaServidor: string;
  zonaHoraria: string;
}

export interface PatientBillingItem {
  hora: string;
  descripcion: string;
  tipoServicio: string;
  cantidad: number;
  precioUnitarioUsd: number;
  honorarioUsd: number;
  subtotalUsd: number;
  medicoResponsable: string | null;
}

export interface PatientBillingReceipt {
  numeroRecibo: string;
  numeroComprobante: string | null;
  fechaEmision: string;
  totalFacturadoUsd: number;
}

export interface PatientBillingAccount {
  cuentaServicioId: string;
  estadoId: number;
  estaActivo: boolean;
  estado: string;
  fechaIngreso: string;
  fechaAlta: string | null;
  diasEstancia: number;
  tipoIngreso: string;
  ubicacion: string;
  esConvenio: boolean;
  modalidadPago: string;
  titularResponsable: {
    nombre: string;
    cedula: string;
    parentesco: string;
  } | null;
  totalFacturadoDiaUsd: number;
  totalAcumuladoCuentaUsd: number;
  totalPagadoCuentaUsd: number;
  saldoPendienteUsd: number;
  itemsTotalesCuenta: number;
  itemsDelDia: PatientBillingItem[];
  recibosDelDia: PatientBillingReceipt[];
}

export interface PatientBillingResponse {
  encontrado: boolean;
  fecha: string;
  paciente?: {
    pacienteId: string;
    cedula: string;
    nombreCompleto: string;
    telefono: string | null;
  };
  cuentas: PatientBillingAccount[];
  mensaje?: string;
  ambiguo?: boolean;
}

export interface ProductSearchOption {
  id: string;
  codigo: string;
  nombre: string;
  unidadMedida: string;
  simbolo?: string;
}

export interface InventoryDayMovement {
  movimientoId: string;
  hora: string;
  tipoMovimiento: string;
  cantidad: number;
  cantidadFirmada: number;
  unidadMedida: string;
  sede: string;
  usuario: string;
  motivo: string;
  numeroFactura: string | null;
  proveedor: string | null;
}

export interface InventoryProductConsumption {
  hora: string;
  pacienteNombre: string;
  pacienteCedula: string;
  tipoIngreso: string;
  sede: string | null;
  servicioDescripcion: string;
  cantidadConsumidaBase: number;
  unidadMedida: string;
  costoTotalUsd: number;
}

export interface InventoryProductDayResponse {
  insumo: {
    id: string;
    codigo: string;
    nombre: string;
    unidadMedida: string;
  };
  fecha: string;
  sedeId: string | null;
  saldoInicialDia: number;
  totalEntradasDia: number;
  totalSalidasDia: number;
  saldoFinalDia: number;
  totalUnidadesFacturadas: number;
  costoTotalFacturadoUsd: number;
  entradas: InventoryDayMovement[];
  salidas: InventoryDayMovement[];
  facturacionesProducto: InventoryProductConsumption[];
  notaSaldo: string;
}

export interface InvoiceMatchOption {
  id: string;
  tipo: 'paciente' | 'compra';
  numero: string;
  numeroComprobante: string | null;
  fecha: string;
  tercero: string;
  estado: string;
  totalUsd: number;
}

export interface PatientInvoiceLine {
  descripcion: string;
  tipoServicio: string;
  cantidad: number;
  precioUnitarioUsd: number;
  honorarioUsd: number;
  subtotalUsd: number;
  medicoResponsable: string | null;
}

export interface PurchaseInvoiceLine {
  insumoId: string;
  codigo: string;
  producto: string;
  cantidadRecibida: number;
  unidad: string;
  almacenSede: string;
  costoUnitarioReferenciaUsd: number;
  fechaRecepcion: string;
  referenciaCosto: string;
}

export interface PatientInvoiceDocument {
  id: string;
  tipo: 'paciente';
  origen: string;
  numeroRecibo: string;
  numeroComprobante: string | null;
  fechaEmision: string;
  estadoFiscal: string;
  paciente: string | null;
  cedula: string | null;
  tipoIngreso: string;
  convenio: string | null;
  totalFacturadoUsd: number;
  items: PatientInvoiceLine[];
}

export interface PurchaseInvoiceDocument {
  id: string;
  tipo: 'compra';
  origen: string;
  numeroFactura: string;
  fechaEmision: string;
  proveedor: string | null;
  rifProveedor: string | null;
  estado: string;
  totalFacturaUsd: number;
  totalAbonadoUsd: number;
  saldoPendienteUsd: number;
  totalNetoPagarUsd: number;
  montoIvaUsd: number;
  montoRetenidoUsd: number;
  items: PurchaseInvoiceLine[];
  notaCostos: string;
}

export interface InvoiceItemsResponse {
  encontrado: boolean;
  requiereSeleccion?: boolean;
  coincidencias?: InvoiceMatchOption[];
  documento?: PatientInvoiceDocument | PurchaseInvoiceDocument | null;
  mensaje?: string;
}

export interface ActiveDoctorOption {
  id: string;
  nombre: string;
  especialidad: string;
  honorarioBaseUsd: number;
}

export interface DoctorConsultationItem {
  id: string;
  cuentaServicioId: string;
  hora: string;
  turno: number | null;
  estadoCita: string;
  pacienteNombre: string;
  pacienteCedula: string;
  modalidadPago: string;
  convenio: string | null;
  servicioDescripcion: string;
  montoCobradoUsd: number;
  honorarioColocadoUsd: number;
  origenHonorario: string;
}

export interface DoctorConsultationsResponse {
  medico: {
    id: string;
    nombre: string;
    especialidad: string;
    honorarioBaseUsd: number;
  };
  fechaDesde: string;
  fechaHasta: string;
  totalConsultas: number;
  atendidas: number;
  pendientes: number;
  canceladas: number;
  totalHonorariosAtendidasUsd: number;
  totalHonorariosPendientesUsd: number;
  totalFacturadoClinicaUsd: number;
  serviciosAdicionales: number;
  consultas: DoctorConsultationItem[];
}
