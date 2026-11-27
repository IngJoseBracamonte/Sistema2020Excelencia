export interface SeguroConvenio {
  id?: number;
  nombre: string;
  rtn?: string;
  direccion?: string;
  telefono?: string;
  email?: string;
  activo: boolean;
}

export interface ConvenioTasaFijaConfig {
  convenioId: number;
  convenioNombre: string;
  rtn?: string;
  activoConvenio: boolean;
  usaTasaFija: boolean;
  convenioTasaFijaId?: string;
  tasaFijaBs?: number | null;
  fechaInicioVigencia?: string;
}

export interface ConvenioTasaFijaBatchItem {
  convenioId: number;
  tasaFijaBs: number;
}
