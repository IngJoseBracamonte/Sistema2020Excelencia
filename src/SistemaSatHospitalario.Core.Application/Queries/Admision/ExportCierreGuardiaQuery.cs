using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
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

            if (request.CajaId.HasValue)
            {
                caja = await _context.CajasDiarias
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.Id == request.CajaId.Value, cancellationToken);

                if (caja == null)
                    throw new KeyNotFoundException("No se encontró el turno de caja solicitado.");

                // Una caja enviada por un cajero debe pertenecer al usuario autenticado.
                if (request.UsuarioId.HasValue && caja.UsuarioIdentityId != request.UsuarioId.Value)
                    throw new UnauthorizedAccessException("No tiene permiso para exportar el cierre de este turno.");

                desdeUtc = DateTime.SpecifyKind(caja.FechaApertura, DateTimeKind.Utc);
                hastaUtc = DateTime.SpecifyKind(caja.FechaCierre ?? DateTime.UtcNow, DateTimeKind.Utc);
                if (hastaUtc < desdeUtc)
                    throw new InvalidOperationException("La ventana del turno de caja es inválida.");

                desdeLocal = ToVenezuelaTime(desdeUtc);
                hastaLocal = ToVenezuelaTime(hastaUtc);
            }
            else
            {
                if (!request.FechaDesde.HasValue || !request.FechaHasta.HasValue)
                    throw new ArgumentException("Debe indicar la fecha inicial y final de la guardia.");

                var fechaDesde = request.FechaDesde.Value.Date;
                var fechaHasta = request.FechaHasta.Value.Date;
                var horaDesde = request.HoraDesde ?? TimeSpan.Zero;
                var horaHasta = request.HoraHasta ?? new TimeSpan(23, 59, 59);

                desdeLocal = DateTime.SpecifyKind(fechaDesde.Add(horaDesde), DateTimeKind.Unspecified);
                hastaLocal = DateTime.SpecifyKind(fechaHasta.Add(horaHasta), DateTimeKind.Unspecified);

                // Permite una guardia nocturna introducida con la misma fecha en ambos extremos.
                if (hastaLocal <= desdeLocal && fechaHasta == fechaDesde && horaHasta < horaDesde)
                    hastaLocal = hastaLocal.AddDays(1);

                if (hastaLocal < desdeLocal)
                    throw new ArgumentException("El rango de fechas y horas de la guardia es inválido.");

                // Medianoche venezolana (UTC-4) equivale a las 04:00 UTC.
                desdeUtc = DateTime.SpecifyKind(desdeLocal, DateTimeKind.Utc).AddHours(4);
                hastaUtc = DateTime.SpecifyKind(hastaLocal, DateTimeKind.Utc).AddHours(4);
            }

            var recibosQuery = _context.RecibosFactura
                .AsNoTracking()
                .Where(r => r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                .Where(r => r.FechaEmision >= desdeUtc && r.FechaEmision <= hastaUtc)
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
                recibosQuery = recibosQuery.Where(r => r.CajaDiariaId == request.CajaId.Value);
            }
            else if (request.UsuarioId.HasValue)
            {
                recibosQuery = recibosQuery.Where(r =>
                    r.CajaDiariaId.HasValue &&
                    r.CajaDiaria.UsuarioIdentityId == request.UsuarioId.Value);
            }

            var recibos = await recibosQuery
                .OrderBy(r => r.FechaEmision)
                .ToListAsync(cancellationToken);

            var cuentasIds = recibos.Select(r => r.CuentaServicioId).Distinct().ToList();
            var cuentasPorCobrarQuery = _context.CuentasPorCobrar
                .AsNoTracking()
                .Include(c => c.Cuenta)
                    .ThenInclude(c => c.Convenio)
                .Where(c => c.FechaCreacion >= desdeUtc && c.FechaCreacion <= hastaUtc);

            if (request.CajaId.HasValue || request.UsuarioId.HasValue)
            {
                // Nunca abrir el alcance al resto de cuentas cuando un turno no tiene recibos.
                cuentasPorCobrarQuery = cuentasIds.Count > 0
                    ? cuentasPorCobrarQuery.Where(c => cuentasIds.Contains(c.CuentaServicioId))
                    : cuentasPorCobrarQuery.Where(c => false);
            }

            var cuentasPorCobrar = await cuentasPorCobrarQuery.ToListAsync(cancellationToken);

            var tasaActual = caja?.TasaReferenciaCierre ?? 0m;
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
                var fechaLocal = ToVenezuelaTime(recibo.FechaEmision);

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
                    var moneda = metodo?.EsUSD == true ? "USD" : "VES";
                    var signo = metodo?.EsVuelto == true ? -1m : 1m;
                    var montoOriginal = Math.Abs(pago.MontoAbonadoMoneda) * signo;
                    var montoBaseUsd = Math.Abs(pago.EquivalenteAbonadoBase) * signo;
                    var tasaRecibo = recibo.TasaCambioDia > 0m ? recibo.TasaCambioDia : tasaActual;
                    var montoUsd = moneda == "USD" ? montoOriginal : montoBaseUsd;
                    var montoBs = moneda == "USD" ? montoOriginal * tasaRecibo : montoOriginal;

                    ClasificarMetodo(
                        reporte,
                        movimientosPorMetodo,
                        nombreMetodo,
                        moneda,
                        montoOriginal,
                        metodo?.EsVuelto == true);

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

            var compromisos = cuentasPorCobrar
                .Where(c => c.CompromisoGenerado && c.Cuenta != null && !c.Cuenta.ConvenioId.HasValue)
                .Sum(c => c.MontoTotalBase);
            reporte.TotalCompromisoPagoBs = compromisos * tasaActual;

            var cxcPersonal = cuentasPorCobrar
                .Where(c => c.Cuenta != null && EsConvenioPersonal(c.Cuenta.Convenio?.Nombre))
                .Sum(c => c.MontoTotalBase);
            var recibosPersonal = recibos
                .Where(r => EsConvenioPersonal(r.CuentaServicio?.Convenio?.Nombre))
                .Sum(r => r.TotalFacturadoUSD);
            reporte.TotalConsumoPersonalBs = (cxcPersonal > 0m ? cxcPersonal : recibosPersonal) * tasaActual;

            var cxcSeguro = cuentasPorCobrar
                .Where(c => c.Cuenta != null &&
                            c.Cuenta.ConvenioId.HasValue &&
                            !EsConvenioPersonal(c.Cuenta.Convenio?.Nombre))
                .Sum(c => c.MontoTotalBase);
            var recibosSeguro = recibos
                .Where(r => r.CuentaServicio?.ConvenioId.HasValue == true &&
                            !EsConvenioPersonal(r.CuentaServicio.Convenio?.Nombre))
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

        private static DateTime ToVenezuelaTime(DateTime value)
        {
            if (value.Kind == DateTimeKind.Utc)
                return DateTime.SpecifyKind(value.AddHours(-4), DateTimeKind.Unspecified);

            return DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
        }

        private static bool EsConvenioPersonal(string? convenio)
        {
            if (string.IsNullOrWhiteSpace(convenio))
                return false;

            var nombre = convenio.Trim().ToUpperInvariant();
            return nombre.Contains("PERSONAL") ||
                   nombre.Contains("TRABAJADOR") ||
                   nombre.Contains("NOMINA") ||
                   nombre.Contains("NÓMINA") ||
                   nombre.Contains("LA EXCELENCIA");
        }

        private static void ClasificarMetodo(
            CierreGuardiaReportDto reporte,
            IDictionary<string, CierreGuardiaMetodoTotalDto> dinamicos,
            string nombreMetodo,
            string moneda,
            decimal monto,
            bool esVuelto)
        {
            var nombre = (nombreMetodo ?? string.Empty).Trim().ToUpperInvariant();
            var total = esVuelto ? -Math.Abs(monto) : Math.Abs(monto);

            if (moneda == "USD" && (nombre.Contains("EFECTIVO") || nombre.Contains("DIVISA")))
            {
                reporte.TotalDivisasUsd += total;
                return;
            }
            if (moneda == "VES" && (nombre.Contains("PUNTO DE VENTA") || nombre.Contains("PUNTO VENTA") || nombre.Contains("POS")))
            {
                reporte.TotalPuntoVentaBs += total;
                return;
            }
            if (moneda == "VES" && (nombre.Contains("PAGO MOVIL") || nombre.Contains("PAGO MÓVIL")))
            {
                reporte.TotalPagoMovilBs += total;
                return;
            }
            if (nombre.Contains("TRANSFERENCIA") && moneda == "VES")
            {
                reporte.TotalTransferenciaBs += total;
                return;
            }
            if (nombre.Contains("ZELLE") && moneda == "USD")
            {
                reporte.TotalZelleUsd += total;
                return;
            }
            if (nombre.Contains("BIOPAGO") && moneda == "VES")
            {
                reporte.TotalBiopagoBs += total;
                return;
            }
            if (nombre.Contains("BINANCE") && moneda == "USD")
            {
                reporte.TotalBinanceUsd += total;
                return;
            }

            var key = $"{nombreMetodo.Trim()}|{moneda}";
            if (!dinamicos.TryGetValue(key, out var registro))
            {
                registro = new CierreGuardiaMetodoTotalDto
                {
                    Nombre = nombreMetodo.Trim(),
                    MonedaCodigo = moneda,
                    Total = 0m
                };
                dinamicos[key] = registro;
            }

            registro.Total += total;
        }
    }
}
