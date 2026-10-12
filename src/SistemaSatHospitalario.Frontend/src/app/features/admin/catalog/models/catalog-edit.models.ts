export const CATALOG_EDITOR_TYPES = {
  SERVICIO: 'SERVICIO',
  CONSULTA: 'CONSULTA',
  MEDICAMENTO: 'MEDICAMENTO',
  TOMOGRAFIA: 'TOMOGRAFIA',
  PROCEDIMIENTO: 'PROCEDIMIENTO',
  CIRUGIA: 'CIRUGIA',
  LABORATORIO: 'LABORATORIO',
  HOSPITALARIO: 'HOSPITALARIO',
  RX: 'RX',
  INFORME: 'INFORME'
} as const;

export type CatalogEditorType = typeof CATALOG_EDITOR_TYPES[keyof typeof CATALOG_EDITOR_TYPES];

export interface CatalogItemPayload {
  descripcion: string;
  codigo: string;
  precioUsd: number;
  honorarioBase: number;
  tipo: CatalogEditorType;
  activo: boolean;
  honorariosMedicos: { medicoId: string; honorario: number }[];
  sugerenciasIds: string[];
  requiereInventario: boolean;
  recetaInsumos: { insumoId: string; cantidad: number; unidadMedidaConsumo: string }[];
  mostrarEnCompromiso?: boolean;
  [key: string]: any;
}

export function formatAndSanitizeCatalogItem(raw: {
  nombre?: string;
  descripcion?: string;
  codigo?: string;
  precioBaseUsd?: number;
  precioUsd?: number;
  honorarioBase?: number;
  tipo?: string;
  activo?: boolean;
  mostrarEnCompromiso?: boolean;
  honorariosMedicos?: any[];
  sugerenciasIds?: string[];
  bomLines?: any[];
  requiereInventario?: boolean;
  [key: string]: any;
}, defaultTipo: CatalogEditorType): CatalogItemPayload {
  return {
    ...raw,
    descripcion: (raw.descripcion || raw.nombre || '').trim(),
    codigo: (raw.codigo || '').trim().toUpperCase(),
    precioUsd: Math.max(0, Number(raw.precioUsd ?? raw.precioBaseUsd ?? 0) || 0),
    honorarioBase: Math.max(0, Number(raw.honorarioBase ?? 0) || 0),
    tipo: (raw.tipo as CatalogEditorType) || defaultTipo,
    activo: raw.activo ?? true,
    mostrarEnCompromiso: Boolean(raw.mostrarEnCompromiso),
    honorariosMedicos: (raw.honorariosMedicos || []).map((h: any) => ({
      medicoId: h.medicoId,
      honorario: Math.max(0, Number(h.honorario ?? h.honorarioUsd ?? 0) || 0)
    })),
    sugerenciasIds: (raw.sugerenciasIds || []).filter((id: any) => !!id),
    requiereInventario: (raw.bomLines?.length ?? 0) > 0 || Boolean(raw.requiereInventario),
    recetaInsumos: (raw.bomLines || []).map((b: any) => ({
      insumoId: b.insumoId,
      cantidad: Math.max(0.01, Number(b.cantidad) || 1),
      unidadMedidaConsumo: (b.unidadMedida || 'UNIDAD').trim()
    }))
  };
}

export type AreaHospitalaria = 'EMERGENCIA' | 'HOSPITALIZACION' | 'UCI';

export type ModalidadCobroHospitalario = 'POR_TRASLADO' | 'DIARIO_ESTANCIA' | 'FIJO';

export interface BOMLine {
  insumoId: string;
  insumoCodigo: string;
  insumoNombre: string;
  cantidad: number;
  unidadMedida: string;
}

export interface HonorarioMedico {
  medicoId: string;
  medicoNombre: string;
  honorarioUsd: number;
}

export interface EquipoQuirurgico {
  id: string;
  codigo: string;
  nombre: string;
  rol: string;
  honorarioUsd: number;
}

export interface MedicoOption {
  id: string;
  nombre: string;
  especialidad: string;
}

export interface FormOption {
  value: string;
  label: string;
}

export function getTipoColor(tipo?: string | null): string {
  switch (tipo?.toUpperCase()) {
    case 'SERVICIO':
      return 'bg-blue-500/10 text-blue-400 border-blue-500/20';
    case 'CONSULTA':
      return 'bg-rose-500/10 text-rose-500 border-rose-500/20';
    case 'MEDICINA':
    case 'MEDICAMENTO':
      return 'bg-violet-500/10 text-violet-400 border-violet-500/20';
    case 'LABORATORIO':
      return 'bg-emerald-500/10 text-emerald-400 border-emerald-500/20';
    case 'RX':
      return 'bg-sky-500/10 text-sky-400 border-sky-500/20';
    case 'TOMO':
    case 'TOMOGRAFIA':
      return 'bg-indigo-500/10 text-indigo-400 border-indigo-500/20';
    case 'PROCEDIMIENTO':
      return 'bg-amber-500/10 text-amber-400 border-amber-500/20';
    case 'CIRUGIA':
      return 'bg-red-500/10 text-red-400 border-red-500/20';
    case 'HOSPITALARIO':
    case 'HOSPITALIZACION':
    case 'TRASLADO':
      return 'bg-cyan-500/10 text-cyan-400 border-cyan-500/20';
    default:
      return 'bg-slate-500/10 text-slate-400 border-slate-500/20';
  }
}

export function getTipoBadgeStyle(tipo?: string | null): string {
  switch (tipo?.toUpperCase()?.trim()) {
    case 'SERVICIO':
      return 'bg-blue-500/10 text-blue-400 border-blue-500/30 shadow-blue-500/5';
    case 'CONSULTA':
      return 'bg-rose-500/10 text-rose-400 border-rose-500/30 shadow-rose-500/5';
    case 'MEDICINA':
    case 'MEDICAMENTO':
      return 'bg-violet-500/10 text-violet-400 border-violet-500/30 shadow-violet-500/5';
    case 'LABORATORIO':
      return 'bg-emerald-500/10 text-emerald-400 border-emerald-500/30 shadow-emerald-500/5';
    case 'RX':
      return 'bg-sky-500/10 text-sky-400 border-sky-500/30 shadow-sky-500/5';
    case 'TOMO':
    case 'TOMOGRAFIA':
      return 'bg-indigo-500/10 text-indigo-400 border-indigo-500/30 shadow-indigo-500/5';
    case 'PROCEDIMIENTO':
      return 'bg-amber-500/10 text-amber-400 border-amber-500/30 shadow-amber-500/5';
    case 'CIRUGIA':
      return 'bg-red-500/10 text-red-400 border-red-500/30 shadow-red-500/5';
    case 'HOSPITALARIO':
    case 'HOSPITALIZACION':
    case 'TRASLADO':
      return 'bg-cyan-500/10 text-cyan-400 border-cyan-500/30 shadow-cyan-500/5';
    default:
      return 'bg-slate-500/10 text-slate-400 border-slate-500/30 shadow-slate-500/5';
  }
}
