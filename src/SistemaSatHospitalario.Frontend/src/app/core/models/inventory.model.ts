export interface CategoriaInsumo {
  id: string;
  nombre: string;
  codigo?: string;
  activo: boolean;
  fechaCreacion?: string;
}

export interface PrincipioActivo {
  id: string;
  nombre: string;
  activo: boolean;
}

export interface InsumoPrincipioActivo {
  id: string;
  insumoId: string;
  principioActivoId: string;
  nombre?: string;
  concentracion: string;
}

export interface Insumo {
  id: string;
  codigo: string;
  nombre: string;
  stockActual: number;
  stockMinimo?: number;
  unidadMedidaBase: string;
  costoUnitarioBaseUSD: number;
  permiteFraccionamiento?: boolean;
  categoria?: string;
  categoriaInsumoId?: string;
  servicioClinicoId?: string | null;
  servicioClinicoCodigo?: string | null;
  isDeleted?: boolean;
  fechaInactivacion?: string;
  ocultoEnTraslados?: boolean;
  principiosActivos?: InsumoPrincipioActivo[];
  reactivosCombinados?: string;
  indicaciones?: string;
  fechaVencimiento?: string;
}

export type TipoMovimientoInsumo = 
  | 'Ingreso'             // Compra a Proveedor -> Almacén Principal
  | 'Transferencia'       // Almacén Principal -> Emergencia / Hospitalización (Crea Stock Local)
  | 'ConsumoInterno'      // Almacén Principal -> Laboratorio (Nota de Entrega / Descarte Inmediato)
  | 'DespachoQuirurgico'  // Almacén Principal -> Quirófano (Tránsito / Kit)
  | 'DevolucionQuirurgica'// Quirófano -> Almacén Principal (Reingreso)
  | 'Descarte'            // Deterioro o Merma
  | 'AjusteCierre';       // Auditoría Física

export interface MovimientoInsumo {
  id: string;
  insumoId: string;
  insumo?: Insumo;
  insumoNombre?: string;
  insumoCodigo?: string;
  sedeId: string;
  tipoMovimiento: TipoMovimientoInsumo;
  cantidadBase: number;
  unidadMedidaOriginal: string;
  cantidadOriginal: number;
  usuario: string;
  fecha: string;
  motivo: string;
}

export interface CierreDetalleInput {
  insumoId: string;
  stockReal: number;
}

export interface CierreInventario {
  id: string;
  fechaCierre: string;
  usuario: string;
  observaciones: string;
  detalles?: CierreInventarioDetalle[];
}

export interface CierreInventarioDetalle {
  id: string;
  cierreInventarioId: string;
  insumoId: string;
  insumo?: Insumo;
  stockTeoricoBase: number;
  stockRealBase: number;
  costoBaseUSD: number;
}

export interface ServicioInsumoReceta {
  id: string;
  servicioClinicoId: string;
  servicioClinico?: any;
  insumoId: string;
  insumo?: Insumo;
  cantidad: number;
  unidadMedidaConsumo: string;
}

export interface CreateInsumo {
  codigo: string;
  nombre: string;
  stockInicial: number;
  stockMinimo?: number;
  unidadMedidaBase: string;
  costoUnitarioBaseUSD: number;
  permiteFraccionamiento?: boolean;
  categoria?: string;
  categoriaInsumoId?: string;
  reactivosCombinados?: string;
  indicaciones?: string;
  fechaVencimiento?: string;
}

export interface UpdateInsumo {
  nombre: string;
  unidadMedidaBase?: string;
  costoUnitarioBaseUSD: number;
  stockMinimo?: number;
  permiteFraccionamiento?: boolean;
  categoria?: string;
  categoriaInsumoId?: string;
  reactivosCombinados?: string;
  indicaciones?: string;
  fechaVencimiento?: string;
}

export interface RecordMovement {
  insumoId: string;
  sedeId: string;
  tipoMovimiento: string;
  cantidadOriginal: number;
  unidadMedidaOriginal: string;
  usuario?: string;
  motivo: string;
}

export interface DescarteRequest {
  insumoId: string;
  sedeId?: string;
  cantidad: number;
  motivo: string;
}

export interface PerformClosing {
  sedeId: string;
  usuario?: string;
  observaciones: string;
  detalles: CierreDetalleInput[];
}

export interface CreateRecipe {
  servicioClinicoId: string;
  insumoId: string;
  cantidad: number;
  unidadMedidaConsumo: string;
}

export interface Proveedor {
  id: string;
  rif: string;
  razonSocial: string;
  direccion?: string;
  telefono?: string;
  porcentajeRetencionIva?: number;
  activo?: boolean;
  fechaRegistro?: string;
}

export interface PurchaseItem {
  insumoId: string;
  cantidad: number;
  precioCostoUSD: number;
  subtotalUSD?: number;
  subtotalBs?: number;
  aplicaIva?: boolean;
  porcentajeIva?: number;
  presentacionCompra?: string;
}

export interface RecordPurchase {
  sedeId?: string;
  proveedorId?: string;
  proveedorNombre?: string;
  numeroFactura?: string;
  tasaCambio?: number;
  porcentajeRetencionIva?: number; // 0, 75 o 100
  baseImponibleUSD?: number;
  baseExentaUSD?: number;
  totalIvaUSD?: number;
  totalFacturaUSD?: number;
  montoDescuentoUSD?: number;
  porcentajeDescuento?: number;
  pagadoDeContado?: boolean;
  metodoPago?: string;
  referenciaPago?: string;
  observacionesPago?: string;
  items: PurchaseItem[];
}

export interface ItemTransferenciaReposicion {
  insumoId: string;
  insumoNombre: string;
  insumoCodigo: string;
  cantidad: number;
  observaciones?: string;
}

export interface TransferenciaReposicionItem {
  id: string;
  insumoId: string;
  insumoNombre: string;
  insumoCodigo: string;
  sedeOrigenId: string;
  sedeOrigenNombre: string;
  sedeDestinoId: string;
  sedeDestinoNombre: string;
  cantidad: number;
  motivo: string;
  fechaTransferencia: string;
  usuarioId: string;
  observaciones?: string;
  grupoOperacionId?: string;
}

export interface ProcesarReposicionRequest {
  sedeOrigenId: string;
  sedeDestinoId: string;
  motivo?: string;
  items?: ItemTransferenciaReposicion[];
  // Campos opcionales para compatibilidad hacia atrás
  insumoId?: string;
  cantidad?: number;
  observaciones?: string;
}

