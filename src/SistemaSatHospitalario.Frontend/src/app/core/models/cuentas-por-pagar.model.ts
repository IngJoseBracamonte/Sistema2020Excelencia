export interface PagoProveedor {
  id: string;
  ordenCompraId: string;
  numeroFactura: string;
  proveedorNombre: string;
  fechaPago: string;
  montoAbonadoUSD: number;
  tasaCambio: number;
  montoAbonadoBs: number;
  metodoPago: string;
  referencia: string;
  usuarioId: string;
  observaciones?: string;
  anulado?: boolean;
  fechaAnulacion?: string;
  usuarioAnulacionId?: string;
  usuarioAnulacionNombre?: string;
  motivoAnulacion?: string;
  estadoOrden?: string;
  saldoPendienteOrdenUSD?: number;
  esPosibleDuplicado?: boolean;
}

export interface OrdenCompraInventario {
  id: string;
  numeroFactura: string;
  proveedorId?: string;
  proveedorNombre: string;
  fechaEmision: string;
  montoTotalUSD: number; // Monto a pagar al proveedor tras retención
  montoTotalFacturaUSD?: number; // Total bruto de la factura
  montoBaseImponibleUSD?: number;
  montoExentoUSD?: number;
  montoIvaUSD?: number;
  porcentajeRetencionIva?: number; // 0, 75 o 100
  montoIvaRetenidoUSD?: number;
  tasaCambio?: number;
  montoTotalFacturaBs?: number;
  montoTotalBs?: number;
  saldoPendienteBs?: number;
  totalAbonadoUSD: number;
  saldoPendienteUSD: number;
  estado: 'PorPagar' | 'Pagado' | 'Anulada';
  observaciones?: string;
  anulada?: boolean;
  fechaAnulacion?: string;
  usuarioAnulacionId?: string;
  motivoAnulacion?: string;
  estadoPrevioAnulacion?: string;
  pagos: PagoProveedor[];
}

export interface RegistrarPagoRequest {
  ordenCompraId: string;
  montoAbonadoUSD: number;
  tasaCambio: number;
  metodoPago: string;
  referencia: string;
  observaciones?: string;
}

export interface CatalogoMetodoPagoDto {
  id: string;
  nombre: string;
  monedaId: number; // 1 = USD, 2 = VES / Bs
  activo: boolean;
}

export const MONEDA_USD_ID = 1;
export const MONEDA_BS_ID = 2;

export interface EntradaInventarioDetalle {
  movimientoId: string;
  insumoId: string;
  codigo: string;
  producto: string;
  cantidadRecibida: number;
  unidad: string;
  almacen: string;
  fecha: string;
  motivo: string;
}

export interface EntradaInventarioGrupo {
  identificadorEntrada: string;
  fechaRecepcion: string;
  sedeId: string;
  sedeNombre: string;
  estadoEntrada: string;
  cantidadLineas: number;
  usuarioResponsable: string;
  productos: EntradaInventarioDetalle[];
}

export interface ResumenProductoRecibido {
  insumoId: string;
  codigo: string;
  producto: string;
  unidad: string;
  cantidadTotalRecibida: number;
  cantidadEntregas: number;
}

export interface TrazabilidadOrdenCompra {
  ordenCompraId: string;
  numeroFactura: string;
  proveedorId?: string;
  proveedorNombre: string;
  fechaFactura: string;
  montoTotalFacturaUSD: number;
  montoTotalPagarUSD: number;
  saldoPendienteUSD: number;
  estadoCuenta: string;
  anulada: boolean;
  tieneEntradas: boolean;
  totalEntradas: number;
  totalLineasRecibidas: number;
  mensajeEstado: string;
  entradas: EntradaInventarioGrupo[];
  resumenProductos: ResumenProductoRecibido[];
}
