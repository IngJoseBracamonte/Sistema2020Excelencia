import { formatTelefonoVenezolano, buildCompromisoDto } from './compromiso-pdf.util';

describe('compromiso-pdf.util - Formateo de Teléfono Venezolano y DTO', () => {
  describe('formatTelefonoVenezolano', () => {
    it('debe concatenar código celular y número de 7 dígitos con guión (0414-3519889)', () => {
      const result = formatTelefonoVenezolano('0414', '3519889');
      expect(result).toBe('0414-3519889');
    });

    it('debe admitir otros prefijos venezolanos como 0416 y 0424', () => {
      expect(formatTelefonoVenezolano('0416', '3519889')).toBe('0416-3519889');
      expect(formatTelefonoVenezolano('0424', '3519889')).toBe('0424-3519889');
      expect(formatTelefonoVenezolano('0412', '7654321')).toBe('0412-7654321');
      expect(formatTelefonoVenezolano('0273', '5320000')).toBe('0273-5320000');
    });

    it('debe normalizar cadenas de 11 dígitos continuos sin guión (04143519889)', () => {
      const result = formatTelefonoVenezolano(undefined, '04143519889');
      expect(result).toBe('0414-3519889');
    });

    it('debe normalizar cadenas de 10 dígitos sin el cero inicial (4143519889)', () => {
      const result = formatTelefonoVenezolano(undefined, '4143519889');
      expect(result).toBe('0414-3519889');
    });

    it('debe respetar cadenas que ya tienen el formato correcto (0414-3519889)', () => {
      const result = formatTelefonoVenezolano(undefined, '0414-3519889');
      expect(result).toBe('0414-3519889');
    });

    it('debe anteponer el prefijo por defecto 0414 cuando solo se pasa un número local de 7 dígitos sin código', () => {
      const result = formatTelefonoVenezolano(undefined, '3519889');
      expect(result).toBe('0414-3519889');
    });

    it('debe retornar "No especificado" si no se envía código ni número', () => {
      expect(formatTelefonoVenezolano('', '')).toBe('No especificado');
      expect(formatTelefonoVenezolano(undefined, undefined)).toBe('No especificado');
    });
  });

  describe('buildCompromisoDto', () => {
    it('debe formatear el teléfono del paciente y titular con prefijo 0414-XXXXXXX en el DTO', () => {
      const dto = buildCompromisoDto({
        patient: {
          nombre: 'ALEXANDRA',
          apellidos: 'URBINA',
          cedula: '29885767',
          telefono: '3519889',
          codigoCelular: '0414'
        },
        conceptosTexto: 'INTERNISTA CONSULTA DE',
        montoTotal: 100,
        diasLiquidar: 21,
        cuotas: 1
      });

      expect(dto.telefonoPaciente).toBe('0414-3519889');
      expect(dto.telefonoResponsable).toBe('0414-3519889');
      expect(dto.nombrePaciente).toBe('ALEXANDRA URBINA');
    });

    it('debe respetar el código 0416 o 0424 si es el seleccionado para el paciente', () => {
      const dto = buildCompromisoDto({
        patient: {
          nombre: 'ALEXANDRA',
          apellidos: 'URBINA',
          cedula: '29885767',
          telefono: '3519889',
          codigoCelular: '0416'
        },
        conceptosTexto: 'INTERNISTA CONSULTA DE',
        montoTotal: 100
      });

      expect(dto.telefonoPaciente).toBe('0416-3519889');
    });
  });
});

