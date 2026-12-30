using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class ExportCashierAuditQuery : IRequest<byte[]>
    {
        public string? UserId { get; set; }
        public DateTime Date { get; set; } = VenezuelaTimeHelper.Today();
        public bool IsAuditMode { get; set; }
    }

    public class ExportCashierAuditQueryHandler : IRequestHandler<ExportCashierAuditQuery, byte[]>
    {
        private readonly IApplicationDbContext _context;
        private readonly IExcelService _excelService;
        private readonly IIdentityService _identityService;

        public ExportCashierAuditQueryHandler(
            IApplicationDbContext context,
            IExcelService excelService,
            IIdentityService identityService)
        {
            _context = context;
            _excelService = excelService;
            _identityService = identityService;
        }

        public async Task<byte[]> Handle(ExportCashierAuditQuery request, CancellationToken cancellationToken)
        {
            var fecha = request.Date.Date;
            var desdeUtc = DateTime.SpecifyKind(fecha, DateTimeKind.Utc).AddHours(4);
            var hastaUtc = DateTime.SpecifyKind(fecha.AddDays(1), DateTimeKind.Utc).AddHours(4);
            var users = await _identityService.GetUsersAsync();
            var userMap = users.ToDictionary(
                u => u.Id.ToString(),
                u => !string.IsNullOrWhiteSpace(u.FullName) ? u.FullName : u.Username);
            var usernameMap = users.ToDictionary(u => u.Id.ToString(), u => u.Username);

            var cajasQuery = _context.CajasDiarias.AsNoTracking()
                .Where(c => c.FechaOperativa == fecha
                         || (c.FechaCierre.HasValue && c.FechaCierre.Value >= desdeUtc && c.FechaCierre.Value < hastaUtc));

            if (!string.IsNullOrWhiteSpace(request.UserId))
            {
                if (Guid.TryParse(request.UserId, out var userId))
                    cajasQuery = cajasQuery.Where(c => c.UsuarioIdentityId == userId);
                else
                {
                    var user = users.FirstOrDefault(u =>
                        string.Equals(u.Username, request.UserId, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(u.FullName, request.UserId, StringComparison.OrdinalIgnoreCase));
                    cajasQuery = user == null
                        ? cajasQuery.Where(c => false)
                        : cajasQuery.Where(c => c.UsuarioIdentityId == user.Id);
                }
            }

            var cajas = await cajasQuery.OrderBy(c => c.FechaApertura).ToListAsync(cancellationToken);
            var cajaIds = cajas.Select(c => c.Id).ToList();

            var declaraciones = cajaIds.Count == 0
                ? new List<CajaDeclaracionMetodo>()
                : await _context.CajasDeclaracionesMetodos.AsNoTracking()
                    .Include(d => d.MetodoPago)
                    .Where(d => cajaIds.Contains(d.CajaDiariaId))
                    .ToListAsync(cancellationToken);
            var declaracionesPorCaja = declaraciones.GroupBy(d => d.CajaDiariaId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var catalogo = await _context.CatalogoMetodosPago.AsNoTracking()
                .Include(m => m.Moneda)
                .Where(m => m.Activo)
                .OrderBy(m => m.Orden)
                .ToListAsync(cancellationToken);

            var recibos = cajaIds.Count == 0
                ? new List<ReciboFactura>()
                : await _context.RecibosFactura.AsNoTracking()
                    .Include(r => r.DetallesPago).ThenInclude(p => p.MetodoPagoNav).ThenInclude(m => m!.Moneda)
                    .Include(r => r.CuentaServicio).ThenInclude(c => c.Paciente)
                    .Where(r => r.CajaDiariaId.HasValue && cajaIds.Contains(r.CajaDiariaId.Value)
                             && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                    .ToListAsync(cancellationToken);
            var recibosPorCaja = recibos.GroupBy(r => r.CajaDiariaId!.Value)
                .ToDictionary(g => g.Key, g => g.ToList());

            var reports = new List<CajeroReportDto>();
            decimal grandTotalExpected = 0m, grandTotalDeclared = 0m;

            foreach (var caja in cajas)
            {
                var userReceipts = recibosPorCaja.TryGetValue(caja.Id, out var list) ? list : new List<ReciboFactura>();
                var allPayments = userReceipts.SelectMany(r => r.DetallesPago).Where(p => !p.Anulado).ToList();
                var username = "Sistema";
                if (caja.UsuarioIdentityId.HasValue && usernameMap.TryGetValue(caja.UsuarioIdentityId.Value.ToString(), out var resolvedUsername))
                    username = resolvedUsername;
                var fullName = caja.UsuarioIdentityId.HasValue && userMap.TryGetValue(caja.UsuarioIdentityId.Value.ToString(), out var resolvedName)
                    ? resolvedName : username;

                var methodBreakdown = new List<DesgloseMetodoDto>();
                decimal totalExpected = 0m, totalDeclared = 0m;

                if (caja.EstadoId == EstadoCajaConstants.AbiertaId
                    || caja.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId)
                {
                    var expected = CajaBolsillosCalculator.Calcular(catalogo, allPayments, userReceipts);
                    foreach (var method in expected)
                    {
                        totalExpected += method.EsperadoNetoBaseUsd;
                        totalDeclared += method.EsperadoNetoBaseUsd;
                        methodBreakdown.Add(new DesgloseMetodoDto
                        {
                            Metodo = method.Metodo.Valor,
                            Nombre = method.Metodo.Nombre,
                            Bolsillo = method.CategoriaBolsillo,
                            MonedaCodigo = method.MonedaCodigo,
                            EsUSD = method.MonedaCodigo == "USD",
                            Esperado = method.EsperadoNetoOriginal,
                            Declarado = method.EsperadoNetoOriginal,
                            Diferencia = 0m,
                            EsperadoBaseUSD = method.EsperadoNetoBaseUsd,
                            DeclaradoBaseUSD = method.EsperadoNetoBaseUsd,
                            DiferenciaBaseUSD = 0m,
                            EsVuelto = method.EsVuelto
                        });
                    }
                }
                else if (declaracionesPorCaja.TryGetValue(caja.Id, out var declaredList))
                {
                    foreach (var item in declaredList)
                    {
                        var expectedBase = item.MontoEsperadoBaseUsd;
                        var declaredBase = item.MontoDeclaradoBaseUsd;
                        totalExpected += expectedBase;
                        totalDeclared += declaredBase;
                        methodBreakdown.Add(new DesgloseMetodoDto
                        {
                            Metodo = item.MetodoPago?.Valor ?? string.Empty,
                            Nombre = item.MetodoPago?.Nombre ?? item.MetodoPago?.Valor ?? string.Empty,
                            Bolsillo = item.CategoriaBolsillo,
                            MonedaCodigo = item.MonedaCodigo,
                            EsUSD = item.MonedaCodigo == "USD",
                            Esperado = item.MontoEsperadoIngreso - item.MontoEsperadoVueltos,
                            Declarado = item.MontoIngresado - item.MontoVueltos,
                            Diferencia = item.DiferenciaOriginal,
                            EsperadoBaseUSD = expectedBase,
                            DeclaradoBaseUSD = declaredBase,
                            DiferenciaBaseUSD = declaredBase - expectedBase,
                            NumeroLoteReferencia = item.NumeroLoteReferencia,
                            Observacion = item.Observacion,
                            EsVuelto = item.MetodoPago?.EsVuelto == true
                        });
                    }
                }

                var payments = new List<PagoDetalladoDto>();
                foreach (var receipt in userReceipts)
                {
                    var paid = receipt.DetallesPago.Where(p => !p.Anulado).Sum(p => p.EquivalenteAbonadoBase);
                    var outstanding = Math.Max(0m, receipt.TotalFacturadoUSD - paid);
                    foreach (var payment in receipt.DetallesPago)
                    {
                        var method = payment.MetodoPagoNav;
                        payments.Add(new PagoDetalladoDto
                        {
                            Fecha = VenezuelaTimeHelper.ToVenezuelaTime(payment.FechaPago),
                            PacienteNombre = receipt.CuentaServicio?.Paciente?.NombreCorto ?? string.Empty,
                            PacienteCedula = receipt.CuentaServicio?.Paciente?.CedulaPasaporte ?? string.Empty,
                            Concepto = $"Recibo: {receipt.NumeroRecibo}",
                            MetodoPago = method?.Nombre ?? "Desconocido",
                            Moneda = method == null ? "USD" : CajaBolsillosCalculator.ObtenerMonedaCodigo(method),
                            MontoMonedaOriginal = payment.MontoAbonadoMoneda,
                            EquivalenteUSD = payment.EquivalenteAbonadoBase,
                            IngresadoPor = payment.UsuarioCargaId.HasValue && userMap.TryGetValue(payment.UsuarioCargaId.Value.ToString(), out var operatorName) ? operatorName : fullName,
                            VueltoDadoPor = method?.EsVuelto == true ? fullName : "-",
                            TotalCuentaUSD = receipt.TotalFacturadoUSD,
                            PendienteCuentaUSD = outstanding,
                            VueltoUSD = receipt.MontoVueltoUSD,
                            CategoriaBolsillo = method == null ? CajaBolsillosCalculator.BancoDivisa : CajaBolsillosCalculator.ClasificarBolsillo(method),
                            EsVuelto = method?.EsVuelto == true,
                            Anulado = payment.Anulado
                        });
                    }
                }

                reports.Add(new CajeroReportDto
                {
                    Username = username,
                    FullName = fullName,
                    EstadoCaja = caja.EstadoId switch
                    {
                        EstadoCajaConstants.AbiertaId => "ABIERTA",
                        EstadoCajaConstants.VencidaPendienteArqueoId => "VENCIDA (PENDIENTE ARQUEO)",
                        EstadoCajaConstants.CerradaPorAsistenteId => "CERRADA (PENDIENTE DE CONSOLIDAR)",
                        _ => "CONSOLIDADA"
                    },
                    TotalCobrado = totalExpected,
                    TotalIngresado = totalDeclared,
                    Diferencia = totalDeclared - totalExpected,
                    Pagos = payments,
                    Desglose = methodBreakdown
                });

                grandTotalExpected += totalExpected;
                grandTotalDeclared += totalDeclared;
            }

            return _excelService.GenerateDetailedCashierReport(reports, grandTotalExpected, grandTotalDeclared);
        }
    }
}