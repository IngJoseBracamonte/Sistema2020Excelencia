import { TipoServicioEnum } from '../models/tipo-servicio.enum';
import { resolverDetallesInformeServicio, esEstudioTecnico, permiteRepeticionEnCarrito } from './servicio-informe.resolver';

describe('ServicioInformeResolver Tests (TDD First)', () => {
  it('debe clasificar RX (3) y TOMO (4) como estudios técnicos de imagenología', () => {
    expect(esEstudioTecnico(TipoServicioEnum.RX)).toBeTrue();
    expect(esEstudioTecnico(TipoServicioEnum.Tomo)).toBeTrue();
    expect(esEstudioTecnico(TipoServicioEnum.RayosX)).toBeTrue();
    expect(esEstudioTecnico(TipoServicioEnum.Tomografia)).toBeTrue();
  });

  it('NO debe clasificar Medico (1) (incluido ECO), Laboratorio (2) ni Insumo (5) como estudios técnicos', () => {
    expect(esEstudioTecnico(TipoServicioEnum.Medico)).toBeFalse();
    expect(esEstudioTecnico(TipoServicioEnum.Laboratorio)).toBeFalse();
    expect(esEstudioTecnico(TipoServicioEnum.Insumo)).toBeFalse();
    expect(esEstudioTecnico(undefined)).toBeFalse();
  });

  it('debe clasificar como estudio técnico si tiene servicioInformeId asignado independientemente del tipo', () => {
    expect(esEstudioTecnico(undefined, 'INF-001')).toBeTrue();
    expect(esEstudioTecnico(TipoServicioEnum.Medico, 'INF-001')).toBeTrue();
  });

  it('debe resolver requiereInforme como true para RX o TOMO cuando se configuran como estudios', () => {
    const rxItem = { tipoServicioId: TipoServicioEnum.RX };
    const resultadoRx = resolverDetallesInformeServicio(rxItem);
    expect(resultadoRx.isImaging).toBeTrue();
    expect(resultadoRx.reqInforme).toBeTrue();

    const tomoItem = { tipoServicioId: TipoServicioEnum.Tomo };
    const resultadoTomo = resolverDetallesInformeServicio(tomoItem);
    expect(resultadoTomo.isImaging).toBeTrue();
    expect(resultadoTomo.reqInforme).toBeTrue();
  });

  it('debe resolver requiereInforme como undefined para procedimientos médicos directos como ECO', () => {
    const ecoItem = { tipoServicioId: TipoServicioEnum.Medico };
    const resultado = resolverDetallesInformeServicio(ecoItem);
    expect(resultado.isImaging).toBeFalse();
    expect(resultado.reqInforme).toBeUndefined();
    expect(resultado.interprete).toBeUndefined();
  });

  it('debe asignar medicoInterpreteId si viene explícito o si es un servicio de informe con médico seleccionado', () => {
    const informeItem = { tipoServicioId: TipoServicioEnum.Informe, esServicioInforme: true };
    const resultado = resolverDetallesInformeServicio(informeItem, 'MED-123');
    expect(resultado.reqInforme).toBeTrue();
    expect(resultado.interprete).toBe('MED-123');
  });

  it('debe permitir repetición en carrito únicamente si es el Informe Médico Especializado', () => {
    const informe = { tipoServicioId: TipoServicioEnum.Informe, descripcion: 'INFORME MÉDICO ESPECIALIZADO' };
    expect(permiteRepeticionEnCarrito(informe)).toBeTrue();

    const rx = { tipoServicioId: TipoServicioEnum.RX, descripcion: 'RX TORAX AP' };
    expect(permiteRepeticionEnCarrito(rx)).toBeFalse();

    const tomo = { tipoServicioId: TipoServicioEnum.Tomo, descripcion: 'TOMOGRAFIA AXIAL' };
    expect(permiteRepeticionEnCarrito(tomo)).toBeFalse();

    const consulta = { tipoServicioId: TipoServicioEnum.Medico, descripcion: 'CONSULTA CARDIOLOGIA' };
    expect(permiteRepeticionEnCarrito(consulta)).toBeFalse();
  });
});
