using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class ExportCashierAuditQuery : IRequest<byte[]>
    {
        public string? UserId { get; set; }
        public DateTime Date { get; set; } = DateTime.Today;
        public bool IsAuditMode { get; set; }
    }

    public class ExportCashierAuditQueryHandler : IRequestHandler<ExportCashierAuditQuery, byte[]>
    {
        private readonly IApplicationDbContext _context;
        private readonly IExcelService _excelService;
        private readonly IIdentityService _identityService;

        public ExportCashierAuditQueryHandler(IApplicationDbContext context, IExcelService excelService, IIdentityService identityService)
        {
            _context = context;
            _excelService = excelService;
            _identityService = identityService;
        }

        public async Task<byte[]> Handle(ExportCashierAuditQuery request, CancellationToken cancellationToken)
        {
            var start = request.Date.Date;
            var end = start.AddDays(1).AddTicks(-1);

            var users = await _identityService.GetUsersAsync();
            var userMap = users.ToDictionary(
                u => u.Id.ToString(),
                u => !string.IsNullOrWhiteSpace(u.FullName) ? u.FullName : u.Username);
            var usernameMap = users.ToDictionary(u => u.Id.ToString(), u => u.Username);

            // 1. Obtener todas las cajas para el día seleccionado
            var cajasQuery = _context.CajasDiarias.AsNoTracking()
                .Where(c => c.FechaApertura >= start && c.FechaApertura <= end);

            if (!string.IsNullOrEmpty(request.UserId))
            {
                if (Guid.TryParse(request.UserId, out var userIdGuid))
                {
                    cajasQuery = cajasQuery.Where(c => c.UsuarioIdentityId == userIdGuid);
                }
                else
                {
                    var resolvedUser = users.FirstOrDefault(u =>
                        string.Equals(u.Username, request.UserId, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(u.FullName, request.UserId, StringComparison.OrdinalIgnoreCase));
                    cajasQuery = resolvedUser != null
                        ? cajasQuery.Where(c => c.UsuarioIdentityId == resolvedUser.Id)
                        : cajasQuery.Where(c => false);
                }
            }

            var cajas = await cajasQuery.ToListAsync(cancellationToken);

            var catalogoMetodos = await _context.CatalogoMetodosPago.AsNoTracking()
                .Where(m => m.Activo)
                .OrderBy(m => m.Orden)
                .ToListAsync(cancellationToken);

            var cajaIds = cajas.Select(c => c.Id).ToList();
            var declaracionesPorCaja = await _context.CajasDeclaracionesMetodos
                .AsNoTracking()
                .Include(d => d.MetodoPago)
                .Where(d => cajaIds.Contains(d.CajaDiariaId))
                .ToListAsync(cancellationToken);
            var declaracionesPorCajaId = declaracionesPorCaja
                .GroupBy(d => d.CajaDiariaId)
                .ToDictionary(g => g.Key, g => g.ToList());
            var recibos = await _context.RecibosFactura.AsNoTracking()
                .Include(r => r.DetallesPago)
                    .ThenInclude(dp => dp.MetodoPagoNav)
                .Include(r => r.CuentaServicio.Paciente)
                .Where(r => r.CajaDiariaId.HasValue && cajaIds.Contains(r.CajaDiariaId.Value) && r.EstadoFiscalNav.Nombre != EstadoConstants.Anulada)
                .ToListAsync(cancellationToken);

            var receiptsByCaja = recibos.GroupBy(r => r.CajaDiariaId!.Value).ToDictionary(g => g.Key, g => g.ToList());

            var cajerosReport = new List<CajeroReportDto>();
            decimal grandTotalEsperado = 0;
            decimal grandTotalRecaudado = 0;

            foreach (var caja in cajas)
            {
                var userRecibos = receiptsByCaja.TryGetValue(caja.Id, out var rList) ? rList : new List<ReciboFactura>();
                var allPayments = userRecibos.SelectMany(r => r.DetallesPago).ToList();

                string cajeroUsername = "Sistema";
                if (caja.UsuarioIdentityId.HasValue && usernameMap.TryGetValue(caja.UsuarioIdentityId.Value.ToString(), out var uname))
                {
                    cajeroUsername = uname;
                }

                string cajeroFullName = cajeroUsername;
                if (caja.UsuarioIdentityId.HasValue && userMap.TryGetValue(caja.UsuarioIdentityId.Value.ToString(), out var name))
                {
                    cajeroFullName = name;
                }

                var cajeroFallback = !string.IsNullOrWhiteSpace(cajeroFullName) ? cajeroFullName : cajeroUsername;
                var pagosDetallados = ObtenerPagosDetallados(userRecibos, catalogoMetodos, userMap, cajeroFallback);

                List<MetodoDeclaradoDto>? declarados = declaracionesPorCajaId
                    .GetValueOrDefault(caja.Id)?
                    .Select(d => new MetodoDeclaradoDto
                    {
                        MetodoPago = d.MetodoPago.Valor,
                        MontoIngreso = d.MontoIngresado,
                        MontoVueltos = d.MontoVueltos
                    })
                    .ToList();

                var desgloseMetodos = CalcularDesgloseMetodos(
                    userRecibos,
                    allPayments,
                    catalogoMetodos,
                    declarados,
                    out decimal totalCajaCobrado,
                    out decimal totalCajaIngresado);

                string estadoCajaDesc = caja.EstadoId switch
                {
                    EstadoCajaConstants.AbiertaId => "ABIERTA",
                    EstadoCajaConstants.CerradaPorAsistenteId => "CERRADA (PENDIENTE)",
                    _ => "CONSOLIDADA"
                };

                cajerosReport.Add(new CajeroReportDto
                {
                    Username = cajeroUsername,
                    FullName = cajeroFullName,
                    EstadoCaja = estadoCajaDesc,
                    TotalCobrado = totalCajaCobrado,
                    TotalIngresado = totalCajaIngresado,
                    Diferencia = totalCajaIngresado - totalCajaCobrado,
                    Pagos = pagosDetallados,
                    Desglose = desgloseMetodos
                });

                grandTotalEsperado += totalCajaCobrado;
                grandTotalRecaudado += totalCajaIngresado;
            }

            return _excelService.GenerateDetailedCashierReport(cajerosReport, grandTotalEsperado, grandTotalRecaudado);
        }

        private static List<PagoDetalladoDto> ObtenerPagosDetallados(
            List<ReciboFactura> userRecibos,
            List<CatalogoMetodoPago> catalogoMetodos,
            Dictionary<string, string> userMap,
            string cajeroFallback)
        {
            if (userRecibos == null || userRecibos.Count == 0)
                return [];

            // Preindexación segura utilizando ToLookup o GroupBy para evitar excepciones por IDs duplicados
            var catalogoDict = catalogoMetodos
                .GroupBy(m => m.Id)
                .ToDictionary(g => g.Key, g => g.First());

            var pagosDetallados = new List<PagoDetalladoDto>();

            foreach (var r in userRecibos)
            {
                if (r.DetallesPago == null || r.DetallesPago.Count == 0)
                    continue;

                // Cálculos a nivel de recibo (se calculan una sola vez por recibo)
                decimal totalPagadoRecibo = r.DetallesPago.Sum(dp => dp.EquivalenteAbonadoBase);
                decimal vueltoRecibo = r.MontoVueltoUSD;
                var diffPendiente = r.TotalFacturadoUSD - totalPagadoRecibo;
                decimal pendienteRecibo = diffPendiente <= 0.005m ? 0m : Math.Max(0m, diffPendiente);

                string pacienteNombre = r.CuentaServicio?.Paciente?.NombreCorto ?? string.Empty;
                string pacienteCedula = r.CuentaServicio?.Paciente?.CedulaPasaporte ?? string.Empty;

                foreach (var p in r.DetallesPago.Where(x => x.MontoAbonadoMoneda > 0))
                {
                    var metodoCatalogObj = p.MetodoPagoId.HasValue
                     ? catalogoDict.GetValueOrDefault(p.MetodoPagoId.Value)
                     : null;

                    bool isUSD = metodoCatalogObj?.EsUSD ?? p.MetodoPagoNav?.EsUSD ?? false;
                    string nombreMetodo = metodoCatalogObj?.Nombre
                        ?? p.MetodoPagoNav?.Nombre
                        ?? "Desconocido";

                    string ingresadoPor = p.UsuarioCargaId.HasValue && p.UsuarioCargaId.Value != Guid.Empty &&
                                          userMap.TryGetValue(p.UsuarioCargaId.Value.ToString(), out var nombreUsuario)
                        ? nombreUsuario
                        : cajeroFallback;

                    pagosDetallados.Add(new PagoDetalladoDto
                    {
                        Fecha = VenezuelaTimeHelper.ToVenezuelaTime(p.FechaPago),
                        PacienteNombre = pacienteNombre,
                        PacienteCedula = pacienteCedula,
                        Concepto = $"Recibo: {r.NumeroRecibo}",
                        MetodoPago = nombreMetodo,
                        Moneda = isUSD ? "$" : "Bs.",
                        MontoMonedaOriginal = p.MontoAbonadoMoneda,
                        EquivalenteUSD = p.EquivalenteAbonadoBase,
                        IngresadoPor = ingresadoPor,
                        VueltoDadoPor = vueltoRecibo > 0 ? ingresadoPor : "-",
                        TotalCuentaUSD = r.TotalFacturadoUSD,
                        PendienteCuentaUSD = pendienteRecibo,
                        VueltoUSD = vueltoRecibo
                    });
                }
            }

            return pagosDetallados;
        }

        private static readonly HashSet<string> VueltoStopWords = new(StringComparer.OrdinalIgnoreCase)
        {
            "VUELTO", "USD", "BS", "DE", "EN", "BOLIVARES", "BOLIVAR", "DOLAR", "DOLARES"
        };

        private static HashSet<string> ExtractDescriptorTokens(CatalogoMetodoPago item)
        {
            var raw = $"{item.Valor} {item.Nombre}";
            return raw.Split(new[] { ' ', '-', '_', '(', ')', '/', '.', ',', '$' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim())
                .Where(t => t.Length >= 2 && !VueltoStopWords.Contains(t))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        private static List<CatalogoMetodoPago> ResolverVueltosParaMetodo(
            CatalogoMetodoPago metodo,
            List<CatalogoMetodoPago> metodosVuelto,
            HashSet<Guid> vueltosAsignados,
            int totalPrincipalesRestantesMismaMoneda)
        {
            var candidatosDisponibles = metodosVuelto
                .Where(v => !vueltosAsignados.Contains(v.Id) && v.GrupoMoneda == metodo.GrupoMoneda && v.EsUSD == metodo.EsUSD)
                .ToList();

            if (candidatosDisponibles.Count == 0)
            {
                return [];
            }

            var metodoTokens = ExtractDescriptorTokens(metodo);
            var matched = candidatosDisponibles
                .Where(v => ExtractDescriptorTokens(v).Overlaps(metodoTokens))
                .ToList();

            if (matched.Count == 0 && totalPrincipalesRestantesMismaMoneda == 1 && candidatosDisponibles.Count == 1)
            {
                matched = candidatosDisponibles;
            }

            foreach (var v in matched)
            {
                vueltosAsignados.Add(v.Id);
            }

            return matched;
        }

        private static List<DesgloseMetodoDto> CalcularDesgloseMetodos(
            List<ReciboFactura> userRecibos,
            List<DetallePago> allPayments,
            List<CatalogoMetodoPago> catalogoMetodos,
            List<MetodoDeclaradoDto>? declarados,
            out decimal totalCajaCobrado,
            out decimal totalCajaIngresado)
        {
            var desgloseMetodos = new List<DesgloseMetodoDto>();
            totalCajaCobrado = 0;
            totalCajaIngresado = 0;

            var metodosPrincipales = catalogoMetodos.Where(m => !m.EsVuelto).ToList();
            var metodosVuelto = catalogoMetodos.Where(m => m.EsVuelto).ToList();
            var vueltosAsignados = new HashSet<Guid>();
            var tasaCambioCaja = userRecibos.FirstOrDefault(r => r.TasaCambioDia > 0)?.TasaCambioDia ?? 1m;

            for (int i = 0; i < metodosPrincipales.Count; i++)
            {
                var metodo = metodosPrincipales[i];
                int restantesMismaMoneda = metodosPrincipales
                    .Skip(i)
                    .Count(m => m.GrupoMoneda == metodo.GrupoMoneda && m.EsUSD == metodo.EsUSD);

                var vueltosCatalogoMetodo = ResolverVueltosParaMetodo(metodo, metodosVuelto, vueltosAsignados, restantesMismaMoneda);
                var vueltoIds = vueltosCatalogoMetodo.Select(v => v.Id).ToHashSet();
                var vueltoNames = vueltosCatalogoMetodo
                    .SelectMany(v => new[] { v.Valor, v.Nombre })
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                var pagosMetodo = allPayments.Where(p =>
                    p.MontoAbonadoMoneda > 0 &&
                    (p.MetodoPagoId == metodo.Id ||
                     (!p.MetodoPagoId.HasValue && p.MetodoPagoNav != null &&
                      (string.Equals(p.MetodoPagoNav.Valor, metodo.Valor, StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(p.MetodoPagoNav.Nombre, metodo.Nombre, StringComparison.OrdinalIgnoreCase)))))
                    .ToList();

                decimal esperadoIngresoOriginal = pagosMetodo.Sum(p => p.MontoAbonadoMoneda);
                decimal esperadoIngresoBase = pagosMetodo.Sum(p => p.EquivalenteAbonadoBase);

                decimal esperadoVueltosOriginal = 0;
                decimal esperadoVueltosBase = 0;
                if (vueltosCatalogoMetodo.Count > 0)
                {
                    var vueltosMetodo = allPayments.Where(p =>
                        (p.MetodoPagoId.HasValue && vueltoIds.Contains(p.MetodoPagoId.Value)) ||
                        (!p.MetodoPagoId.HasValue && p.MetodoPagoNav != null &&
                         (vueltoNames.Contains(p.MetodoPagoNav.Valor) || vueltoNames.Contains(p.MetodoPagoNav.Nombre))))
                        .ToList();

                    esperadoVueltosOriginal = Math.Abs(vueltosMetodo.Sum(p => p.MontoAbonadoMoneda));
                    esperadoVueltosBase = Math.Abs(vueltosMetodo.Sum(p => p.EquivalenteAbonadoBase));
                }

                decimal esperadoNetoOriginal = esperadoIngresoOriginal - esperadoVueltosOriginal;
                decimal esperadoNetoBase = esperadoIngresoBase - esperadoVueltosBase;

                decimal declaradoNetoOriginal = esperadoNetoOriginal;
                if (declarados != null)
                {
                    var dec = declarados.FirstOrDefault(d => string.Equals(d.MetodoPago, metodo.Valor, StringComparison.OrdinalIgnoreCase));
                    if (dec != null)
                    {
                        declaradoNetoOriginal = dec.MontoIngreso - dec.MontoVueltos;
                    }
                }

                decimal diferenciaOriginal = declaradoNetoOriginal - esperadoNetoOriginal;

                totalCajaCobrado += esperadoNetoBase;

                decimal declaradoNetoBase = metodo.EsUSD
                    ? declaradoNetoOriginal
                    : (tasaCambioCaja > 0 ? declaradoNetoOriginal / tasaCambioCaja : 0);
                totalCajaIngresado += declaradoNetoBase;

                desgloseMetodos.Add(new DesgloseMetodoDto
                {
                    Metodo = metodo.Valor,
                    Nombre = metodo.Nombre,
                    Esperado = esperadoNetoOriginal,
                    Declarado = declaradoNetoOriginal,
                    Diferencia = diferenciaOriginal,
                    EsUSD = metodo.EsUSD
                });
            }

            return desgloseMetodos;
        }
    }
}
