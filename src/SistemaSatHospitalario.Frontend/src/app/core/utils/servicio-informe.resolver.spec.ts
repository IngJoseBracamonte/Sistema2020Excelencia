import { TipoServicioEnum } from '../models/tipo-servicio.enum';
import { resolverDetallesInformeServicio, esEstudioTecnico, permiteRepeticionEnCarrito, hayInformeEnCuenta } from './servicio-informe.resolver';

describe('ServicioInformeResolver Tests (TDD First)', () => {
  it('debe clasificar RX (3) y TOMO (4) como estudios técnicos de imagenología', () => {
    expect(esEstudioTecnico(TipoServicioEnum.RX)).toBeTrue();
    expect(esEstudioTecnico(TipoServicioEnum.Tomo)).toBeTrue();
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

  it('debe resolver requiereInforme como false para RX o TOMO cuando NO hay informe médico en la cuenta', () => {
    const rxItem = { tipoServicioId: TipoServicioEnum.RX };
    const resultadoRxSinInforme = resolverDetallesInformeServicio(rxItem, null, false);
    expect(resultadoRxSinInforme.isImaging).toBeTrue();
    expect(resultadoRxSinInforme.reqInforme).toBeFalse();

    const tomoItem = { tipoServicioId: TipoServicioEnum.Tomo };
    const resultadoTomoSinInforme = resolverDetallesInformeServicio(tomoItem, null, false);
    expect(resultadoTomoSinInforme.isImaging).toBeTrue();
    expect(resultadoTomoSinInforme.reqInforme).toBeFalse();
  });

  it('debe resolver requiereInforme como true para RX o TOMO cuando SÍ hay informe médico especializado en la cuenta', () => {
    const rxItem = { tipoServicioId: TipoServicioEnum.RX };
    const resultadoRxConInforme = resolverDetallesInformeServicio(rxItem, null, true);
    expect(resultadoRxConInforme.isImaging).toBeTrue();
    expect(resultadoRxConInforme.reqInforme).toBeTrue();

    const tomoItem = { tipoServicioId: TipoServicioEnum.Tomo };
    const resultadoTomoConInforme = resolverDetallesInformeServicio(tomoItem, null, true);
    expect(resultadoTomoConInforme.isImaging).toBeTrue();
    expect(resultadoTomoConInforme.reqInforme).toBeTrue();
  });

  it('debe detectar correctamente si hayInformeEnCuenta en una lista de servicios', () => {
    const listaSinInforme = [
      { tipoServicioId: TipoServicioEnum.RX, descripcion: 'RADIOGRAFÍA TÓRAX' },
      { tipoServicioId: TipoServicioEnum.Medico, descripcion: 'CONSULTA CARDIOLOGIA' }
    ];
    expect(hayInformeEnCuenta(listaSinInforme)).toBeFalse();

    const listaConInforme = [
      { tipoServicioId: TipoServicioEnum.RX, descripcion: 'RADIOGRAFÍA TÓRAX' },
      { tipoServicioId: TipoServicioEnum.Informe, descripcion: 'INFORME MÉDICO ESPECIALIZADO', esServicioInforme: true }
    ];
    expect(hayInformeEnCuenta(listaConInforme)).toBeTrue();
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

  it('debe permitir repetición en carrito para Informe Médico, RX y Tomografía, pero no para consultas o procedimientos estándar', () => {
    const informe = { tipoServicioId: TipoServicioEnum.Informe, descripcion: 'INFORME MÉDICO ESPECIALIZADO' };
    expect(permiteRepeticionEnCarrito(informe)).toBeTrue();

    const rx = { tipoServicioId: TipoServicioEnum.RX, descripcion: 'RX TORAX AP' };
    expect(permiteRepeticionEnCarrito(rx)).toBeTrue();

    const tomo = { tipoServicioId: TipoServicioEnum.Tomo, descripcion: 'TOMOGRAFIA AXIAL' };
    expect(permiteRepeticionEnCarrito(tomo)).toBeTrue();

    const consulta = { tipoServicioId: TipoServicioEnum.Medico, descripcion: 'CONSULTA CARDIOLOGIA' };
    expect(permiteRepeticionEnCarrito(consulta)).toBeFalse();
  });
});
