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
  lotePagoProveedorId?: string | null;
  lotePagoMontoTotalUSD?: number | null;
  lotePagoCantidadFacturas?: number | null;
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
  tienePagosAgrupados?: boolean;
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

export interface ProveedorCxpAgrupado {
  proveedorId: string;
  proveedorNombre: string;
  proveedorRif: string;
  cantidadFacturasPendientes: number;
  montoTotalFacturadoUSD: number;
  totalAbonadoUSD: number;
  saldoPendienteTotalUSD: number;
  saldoPendienteTotalBs: number;
  fechaFacturaMasAntigua?: string | null;
  facturasPendientes: OrdenCompraInventario[];
}

export interface RegistrarPagoAgrupadoProveedorRequest {
  proveedorId: string;
  ordenCompraIds: string[];
  montoTotalUSD: number;
  tasaCambio: number;
  metodoPago: string;
  referencia: string;
  observaciones?: string;
}

export interface PagoAgrupadoAplicado {
  ordenCompraId: string;
  numeroFactura: string;
  montoAplicadoUSD: number;
  montoAplicadoBs: number;
  saldoRestanteUSD: number;
  estadoResultante: string;
}

export interface LotePagoProveedor {
  id: string;
  proveedorId: string;
  proveedorNombre: string;
  fechaPago: string;
  montoTotalUSD: number;
  tasaCambio: number;
  montoTotalBs: number;
  metodoPago: string;
  referencia: string;
  usuarioId: string;
  observaciones?: string | null;
  facturasAplicadas: PagoAgrupadoAplicado[];
}
