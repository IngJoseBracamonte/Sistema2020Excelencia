using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class ExportCierreGuardiaQuery : IRequest<byte[]>
    {
        public Guid? CajaId { get; set; }
        public DateTime? FechaDesde { get; set; }
        public TimeSpan? HoraDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        public TimeSpan? HoraHasta { get; set; }
        public Guid? UsuarioId { get; set; }
        public string? ResponsableGuardia { get; set; }
    }

    public class ExportCierreGuardiaQueryHandler : IRequestHandler<ExportCierreGuardiaQuery, byte[]>
    {
        private readonly IApplicationDbContext _context;
        private readonly IExcelService _excelService;
        private readonly IUserResolverService _userResolver;

        public ExportCierreGuardiaQueryHandler(
            IApplicationDbContext context,
            IExcelService excelService,
            IUserResolverService userResolver)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _excelService = excelService ?? throw new ArgumentNullException(nameof(excelService));
            _userResolver = userResolver ?? throw new ArgumentNullException(nameof(userResolver));
        }

        public async Task<byte[]> Handle(ExportCierreGuardiaQuery request, CancellationToken cancellationToken)
        {
            DateTime desdeUtc;
            DateTime hastaUtc;
            DateTime desdeLocal;
            DateTime hastaLocal;
            CajaDiaria? caja = null;
            var cajasCerradasGuardia = new List<CajaDiaria>();

            if (request.CajaId.HasValue)
            {
                caja = await _context.CajasDiarias
                    .AsNoTracking()
                    .Include(c => c.DeclaracionesPorMetodo)
                        .ThenInclude(d => d.MetodoPago)
                    .FirstOrDefaultAsync(c => c.Id == request.CajaId.Value, cancellationToken);

                if (caja == null)
                    throw new KeyNotFoundException("No se encontró el turno de caja solicitado.");

                // Una caja enviada por un cajero debe pertenecer al usuario autenticado.
                if (request.UsuarioId.HasValue && caja.UsuarioIdentityId != request.UsuarioId.Value)
                    throw new UnauthorizedAccessException("No tiene permiso para exportar el cierre de este turno.");

                desdeUtc = DateTime.SpecifyKind(caja.FechaApertura, DateTimeKind.Utc);
                hastaUtc = DateTime.SpecifyKind(caja.FechaCierre ?? DateTime.UtcNow, DateTimeKind.Utc);
                if (hastaUtc < desdeUtc)
                    hastaUtc = DateTime.UtcNow > desdeUtc ? DateTime.UtcNow : desdeUtc;

                desdeLocal = CierreGuardiaDateRange.ToVenezuelaTime(desdeUtc);
                hastaLocal = CierreGuardiaDateRange.ToVenezuelaTime(hastaUtc);

                if (caja.EstadoId == EstadoCajaConstants.CerradaPorAsistenteId
                    || caja.EstadoId == EstadoCajaConstants.CerradaId)
                {
                    cajasCerradasGuardia.Add(caja);
                }
            }
            else
            {
                if (!request.FechaDesde.HasValue || !request.FechaHasta.HasValue)
                    throw new ArgumentException("Debe indicar la fecha inicial y final de la guardia.");

                var fechaDesde = request.FechaDesde.Value.Date;
                var fechaHasta = request.FechaHasta.Value.Date;
                var rango = CierreGuardiaDateRange.FromVenezuela(
                    fechaDesde,
                    request.HoraDesde ?? TimeSpan.Zero,
                    fechaHasta,
                    request.HoraHasta ?? new TimeSpan(23, 59, 59));

                desdeLocal = rango.DesdeLocal;
                hastaLocal = rango.HastaLocal;
                desdeUtc = rango.DesdeUtc;
                hastaUtc = rango.HastaUtc;

                // Consultar turnos cerrados que solapen con esta guardia para trasladar sus declaraciones de cierre.
                var margenInicioUtc = desdeUtc.AddHours(-4);
                var margenFinUtc = hastaUtc.AddHours(4);
                var cajasCandidatasQuery = _context.CajasDiarias
                    .AsNoTracking()
                    .Include(c => c.DeclaracionesPorMetodo)
                        .ThenInclude(d => d.MetodoPago)
                    .Where(c => (c.EstadoId == EstadoCajaConstants.CerradaPorAsistenteId
                              || c.EstadoId == EstadoCajaConstants.CerradaId)
                             && c.FechaCierre.HasValue
                             && c.FechaApertura <= margenFinUtc
                             && c.FechaCierre.Value >= margenInicioUtc);

                if (request.UsuarioId.HasValue)
                    cajasCandidatasQuery = cajasCandidatasQuery.Where(c => c.UsuarioIdentityId == request.UsuarioId.Value);

                var candidatas = await cajasCandidatasQuery.ToListAsync(cancellationToken);
                cajasCerradasGuardia = candidatas
                    .Where(c => PerteneceAGuardia(c, desdeUtc, hastaUtc))
                    .ToList();
            }

            var cajasCerradasIds = cajasCerradasGuardia.Select(c => c.Id).ToList();

            var recibosQuery = _context.RecibosFactura
                .AsNoTracking()
                .Where(r => r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                .Include(r => r.DetallesPago)
                    .ThenInclude(p => p.MetodoPagoNav)
                .Include(r => r.CuentaServicio)
                    .ThenInclude(c => c.Paciente)
                .Include(r => r.CuentaServicio)
                    .ThenInclude(c => c.Medico)
                .Include(r => r.CuentaServicio)
                    .ThenInclude(c => c.Convenio)
                .Include(r => r.CuentaServicio)
                    .ThenInclude(c => c.TipoIngresoNav)
                .Include(r => r.CuentaServicio)
                    .ThenInclude(c => c.Detalles)
                        .ThenInclude(d => d.TipoServicioNav)
                .AsSplitQuery();

            if (request.CajaId.HasValue)
            {
                // Por CajaId se exportan todos los recibos vinculados al turno sin recortar por reloj.
                recibosQuery = recibosQuery.Where(r => r.CajaDiariaId == request.CajaId.Value);
            }
            else
            {
                if (cajasCerradasIds.Count > 0)
                {
                    recibosQuery = recibosQuery.Where(r =>
                        (r.FechaEmision >= desdeUtc && r.FechaEmision <= hastaUtc)
                        || (r.CajaDiariaId.HasValue && cajasCerradasIds.Contains(r.CajaDiariaId.Value)));
                }
                else
                {
                    recibosQuery = recibosQuery.Where(r => r.FechaEmision >= desdeUtc && r.FechaEmision <= hastaUtc);
                }

                if (request.UsuarioId.HasValue)
                {
                    recibosQuery = recibosQuery.Where(r =>
                        r.CajaDiariaId.HasValue &&
                        r.CajaDiaria.UsuarioIdentityId == request.UsuarioId.Value);
                }
            }

            var recibos = await recibosQuery
                .OrderBy(r => r.FechaEmision)
                .ToListAsync(cancellationToken);

            var cuentasIds = recibos.Select(r => r.CuentaServicioId).Distinct().ToList();
            var cuentasPorCobrarQuery = _context.CuentasPorCobrar
                .AsNoTracking()
                .Include(c => c.Cuenta)
                    .ThenInclude(c => c.Convenio)
                .AsQueryable();

            if (request.CajaId.HasValue)
            {
                // En exportación por turno se incluyen las CxC de las cuentas atendidas en ese turno.
                cuentasPorCobrarQuery = cuentasIds.Count > 0
                    ? cuentasPorCobrarQuery.Where(c => cuentasIds.Contains(c.CuentaServicioId))
                    : cuentasPorCobrarQuery.Where(c => false);
            }
            else
            {
                cuentasPorCobrarQuery = cuentasPorCobrarQuery.Where(c => c.FechaCreacion >= desdeUtc && c.FechaCreacion <= hastaUtc);
                if (request.UsuarioId.HasValue)
                {
                    cuentasPorCobrarQuery = cuentasIds.Count > 0
                        ? cuentasPorCobrarQuery.Where(c => cuentasIds.Contains(c.CuentaServicioId))
                        : cuentasPorCobrarQuery.Where(c => false);
                }
            }

            var cuentasPorCobrar = await cuentasPorCobrarQuery.ToListAsync(cancellationToken);

            var tasaActual = caja?.TasaReferenciaCierre ?? 0m;
            if (tasaActual <= 0m)
                tasaActual = cajasCerradasGuardia.Select(c => c.TasaReferenciaCierre).FirstOrDefault(t => t > 0m);
            if (tasaActual <= 0m)
            {
                tasaActual = await _context.TasaCambio
                    .AsNoTracking()
                    .OrderByDescending(t => t.Fecha)
                    .Select(t => t.Monto)
                    .FirstOrDefaultAsync(cancellationToken);
            }
            if (tasaActual <= 0m)
                tasaActual = recibos.Select(r => r.TasaCambioDia).FirstOrDefault(t => t > 0m);
            if (tasaActual <= 0m)
                tasaActual = 1m;

            var movimientosPorMetodo = new Dictionary<string, CierreGuardiaMetodoTotalDto>(StringComparer.OrdinalIgnoreCase);
            var clasificadoPorCajaMetodo = new Dictionary<(Guid CajaId, Guid MetodoPagoId), decimal>();
            var reporte = new CierreGuardiaReportDto
            {
                FechaReporte = hastaLocal.Date,
                Ventana = $"{desdeLocal:dd/MM/yyyy HH:mm} - {hastaLocal:dd/MM/yyyy HH:mm}"
            };

            foreach (var recibo in recibos)
            {
                var cuenta = recibo.CuentaServicio;
                var paciente = cuenta?.Paciente;
                var convenio = cuenta?.Convenio?.Nombre ?? string.Empty;
                var servicios = cuenta?.Detalles?
                    .Where(d => !d.IncluidoEnTarifaBase)
                    .Select(d => d.Descripcion)
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct()
                    .ToList() ?? new List<string>();
                var servicioTexto = servicios.Count > 0
                    ? string.Join(" / ", servicios)
                    : (cuenta?.TipoIngresoNav?.Nombre ?? "SERVICIO NO ESPECIFICADO");
                var medico = cuenta?.Medico?.Nombre ?? string.Empty;
                var fechaLocal = CierreGuardiaDateRange.ToVenezuelaTime(recibo.FechaEmision);

                if (recibo.DetallesPago == null || recibo.DetallesPago.Count == 0)
                {
                    reporte.Detalles.Add(new CierreGuardiaDetalleDto
                    {
                        Hora = fechaLocal,
                        NombrePaciente = paciente?.NombreCorto ?? "PACIENTE NO REGISTRADO",
                        Cedula = paciente?.CedulaPasaporte ?? "N/A",
                        Servicio = servicioTexto,
                        Medico = medico,
                        MetodoConvenio = string.IsNullOrWhiteSpace(convenio) ? "CRÉDITO / COMPROMISO" : convenio,
                        ReferenciaObservacion = recibo.NumeroComprobante ?? recibo.NumeroRecibo
                    });
                    continue;
                }

                foreach (var pago in recibo.DetallesPago.Where(p => !p.Anulado))
                {
                    var metodo = pago.MetodoPagoNav;
                    var nombreMetodo = metodo?.Nombre ?? "PAGO";
                    var moneda = metodo != null
                        ? CajaBolsillosCalculator.ObtenerMonedaCodigo(metodo)
                        : "VES";
                    var signo = metodo?.EsVuelto == true ? -1m : 1m;
                    var montoOriginal = Math.Abs(pago.MontoAbonadoMoneda) * signo;
                    var montoBaseUsd = Math.Abs(pago.EquivalenteAbonadoBase) * signo;
                    var tasaRecibo = recibo.TasaCambioDia > 0m ? recibo.TasaCambioDia : tasaActual;
                    var montoUsd = moneda == "USD" ? montoOriginal : montoBaseUsd;
                    var montoBs = moneda == "USD" ? montoOriginal * tasaRecibo : montoOriginal;

                    CierreGuardiaClassifier.ClasificarMetodo(
                        reporte,
                        movimientosPorMetodo,
                        nombreMetodo,
                        moneda,
                        montoOriginal,
                        metodo?.EsVuelto == true);

                    if (recibo.CajaDiariaId.HasValue && pago.MetodoPagoId.HasValue)
                    {
                        var clave = (recibo.CajaDiariaId.Value, pago.MetodoPagoId.Value);
                        clasificadoPorCajaMetodo.TryGetValue(clave, out var acumulado);
                        clasificadoPorCajaMetodo[clave] = acumulado + montoOriginal;
                    }

                    var metodoConvenio = string.IsNullOrWhiteSpace(convenio)
                        ? nombreMetodo
                        : $"{nombreMetodo} / {convenio}";

                    reporte.Detalles.Add(new CierreGuardiaDetalleDto
                    {
                        Hora = fechaLocal,
                        NombrePaciente = paciente?.NombreCorto ?? "PACIENTE NO REGISTRADO",
                        Cedula = paciente?.CedulaPasaporte ?? "N/A",
                        Servicio = servicioTexto,
                        Medico = medico,
                        MetodoConvenio = metodoConvenio,
                        MontoUsd = montoUsd,
                        MontoBs = montoBs,
                        ReferenciaObservacion = pago.ReferenciaBancaria ?? recibo.NumeroComprobante ?? recibo.NumeroRecibo
                    });
                }
            }

            // Conciliar montos declarados en los arqueos cerrados de la guardia para que cualquier monto
            // declarado al confirmar el cierre de turno se traslade fielmente al Excel de Guardia.
            foreach (var cajaCerrada in cajasCerradasGuardia)
            {
                var tasaCaja = cajaCerrada.TasaReferenciaCierre > 0m ? cajaCerrada.TasaReferenciaCierre : tasaActual;
                var horaCierreLocal = CierreGuardiaDateRange.ToVenezuelaTime(
                    DateTime.SpecifyKind(cajaCerrada.FechaCierre ?? cajaCerrada.FechaApertura, DateTimeKind.Utc));

                foreach (var decl in cajaCerrada.DeclaracionesPorMetodo)
                {
                    var declaradoNeto = decl.MontoIngresado - decl.MontoVueltos;
                    clasificadoPorCajaMetodo.TryGetValue((cajaCerrada.Id, decl.MetodoPagoId), out var yaClasificado);
                    var diferenciaNoReflejada = declaradoNeto - yaClasificado;

                    if (Math.Abs(diferenciaNoReflejada) <= 0.005m)
                        continue;

                    var nombreMetodo = decl.MetodoPago?.Nombre ?? decl.MetodoPago?.Valor ?? "ARQUEO DE CAJA";
                    var moneda = string.Equals(decl.MonedaCodigo, "USD", StringComparison.OrdinalIgnoreCase)
                        ? "USD"
                        : "VES";

                    CierreGuardiaClassifier.ClasificarMetodo(
                        reporte,
                        movimientosPorMetodo,
                        nombreMetodo,
                        moneda,
                        Math.Abs(diferenciaNoReflejada),
                        esVuelto: diferenciaNoReflejada < 0m);

                    var montoUsd = moneda == "USD"
                        ? diferenciaNoReflejada
                        : Math.Round(diferenciaNoReflejada / tasaCaja, 2);
                    var montoBs = moneda == "USD"
                        ? Math.Round(diferenciaNoReflejada * tasaCaja, 2)
                        : diferenciaNoReflejada;

                    reporte.Detalles.Add(new CierreGuardiaDetalleDto
                    {
                        Hora = horaCierreLocal,
                        NombrePaciente = "ARQUEO / CIERRE DE CAJA",
                        Cedula = "TURNO",
                        Servicio = diferenciaNoReflejada > 0m ? "MONTO DECLARADO EN CIERRE DE TURNO" : "AJUSTE / SALIDA EN CIERRE DE TURNO",
                        Medico = string.Empty,
                        MetodoConvenio = nombreMetodo,
                        MontoUsd = montoUsd,
                        MontoBs = montoBs,
                        ReferenciaObservacion = decl.NumeroLoteReferencia ?? decl.Observacion ?? cajaCerrada.ObservacionesCierre ?? "CIERRE DE CAJA"
                    });
                }
            }

            var compromisos = cuentasPorCobrar
                .Where(c => c.CompromisoGenerado && c.Cuenta != null && !c.Cuenta.ConvenioId.HasValue)
                .Sum(c => c.MontoTotalBase);
            reporte.TotalCompromisoPagoBs = compromisos * tasaActual;

            var cxcPersonal = cuentasPorCobrar
                .Where(c => c.Cuenta != null && CierreGuardiaClassifier.EsConvenioPersonal(c.Cuenta.Convenio?.Nombre))
                .Sum(c => c.MontoTotalBase);
            var recibosPersonal = recibos
                .Where(r => CierreGuardiaClassifier.EsConvenioPersonal(r.CuentaServicio?.Convenio?.Nombre))
                .Sum(r => r.TotalFacturadoUSD);
            reporte.TotalConsumoPersonalBs = (cxcPersonal > 0m ? cxcPersonal : recibosPersonal) * tasaActual;

            var cxcSeguro = cuentasPorCobrar
                .Where(c => c.Cuenta != null &&
                            c.Cuenta.ConvenioId.HasValue &&
                            !CierreGuardiaClassifier.EsConvenioPersonal(c.Cuenta.Convenio?.Nombre))
                .Sum(c => c.MontoTotalBase);
            var recibosSeguro = recibos
                .Where(r => r.CuentaServicio?.ConvenioId.HasValue == true &&
                            !CierreGuardiaClassifier.EsConvenioPersonal(r.CuentaServicio.Convenio?.Nombre))
                .Sum(r => r.TotalFacturadoUSD);
            reporte.TotalFacturadoSeguroBs = (cxcSeguro > 0m ? cxcSeguro : recibosSeguro) * tasaActual;

            var usuarioResponsable = caja?.UsuarioIdentityId ?? request.UsuarioId;
            if (usuarioResponsable.HasValue)
            {
                var nombres = await _userResolver.GetDisplayNameMapAsync(
                    new List<Guid> { usuarioResponsable.Value },
                    cancellationToken);
                if (nombres.TryGetValue(usuarioResponsable.Value, out var nombre))
                    reporte.ResponsableGuardia = nombre;
            }

            if (!string.IsNullOrWhiteSpace(request.ResponsableGuardia))
                reporte.ResponsableGuardia = request.ResponsableGuardia.Trim();

            if (string.IsNullOrWhiteSpace(reporte.ResponsableGuardia))
                reporte.ResponsableGuardia = "ADMINISTRACIÓN";

            reporte.MetodosDinamicos = movimientosPorMetodo.Values
                .Where(m => m.Total != 0m)
                .OrderBy(m => m.Nombre)
                .ToList();

            return _excelService.GenerateCierreGuardiaReport(reporte);
        }

        private static bool PerteneceAGuardia(CajaDiaria caja, DateTime desdeUtc, DateTime hastaUtc)
        {
            if (!caja.FechaCierre.HasValue)
                return false;

            var inicio = DateTime.SpecifyKind(caja.FechaApertura, DateTimeKind.Utc);
            var fin = DateTime.SpecifyKind(caja.FechaCierre.Value, DateTimeKind.Utc);
            if (fin < inicio)
                return false;

            var solapeInicio = inicio > desdeUtc ? inicio : desdeUtc;
            var solapeFin = fin < hastaUtc ? fin : hastaUtc;
            if (solapeFin < solapeInicio)
                return false;

            var duracionTurno = fin - inicio;
            if (duracionTurno <= TimeSpan.FromMinutes(1))
                return inicio >= desdeUtc && inicio <= hastaUtc;

            var duracionSolape = solapeFin - solapeInicio;
            return duracionSolape.TotalSeconds >= (duracionTurno.TotalSeconds * 0.5);
        }
    }
}
