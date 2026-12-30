using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class MetodoDeclaradoDto
    {
        public Guid? MetodoPagoId { get; set; }
        public string MetodoPago { get; set; } = string.Empty;
        public decimal MontoIngreso { get; set; }
        public decimal MontoVueltos { get; set; }
        public decimal TasaCambioAplicada { get; set; }
        public string? NumeroLoteReferencia { get; set; }
        public string? Observacion { get; set; }
    }

    public class CerrarCajaCommand : IRequest<CerrarCajaResult>
    {
        public Guid? CajaId { get; set; }
        public string UsuarioId { get; set; } = string.Empty;
        public List<MetodoDeclaradoDto> Declaraciones { get; set; } = new();
        public Dictionary<int, int>? DenominacionesUsd { get; set; }
        public decimal TasaReferenciaCierre { get; set; }
        public string? Observaciones { get; set; }
        public bool ConsolidarInmediatamente { get; set; }
    }

    public class CerrarCajaCommandHandler : IRequestHandler<CerrarCajaCommand, CerrarCajaResult>
    {
        private readonly IApplicationDbContext _context;
        private readonly IUserResolverService _userResolver;
        private readonly ICurrentUserService? _currentUserService;
        private readonly IServerTimeProvider? _serverTime;

        public CerrarCajaCommandHandler(
            IApplicationDbContext context,
            IUserResolverService userResolver,
            ICurrentUserService? currentUserService = null,
            IServerTimeProvider? serverTime = null)
        {
            _context = context;
            _userResolver = userResolver;
            _currentUserService = currentUserService;
            _serverTime = serverTime;
        }

        public async Task<CerrarCajaResult> Handle(CerrarCajaCommand request, CancellationToken cancellationToken)
        {
            if (!Guid.TryParse(request.UsuarioId, out var usuarioId) || usuarioId == Guid.Empty)
                throw new UnauthorizedAccessException("No se pudo identificar al usuario del turno de caja.");

            var esAdmin = _currentUserService?.IsAdmin() == true
                || _currentUserService?.IsInRole("Administrador") == true
                || _currentUserService?.IsInRole("Supervisor") == true;

            var cajasQuery = _context.CajasDiarias
                .Where(c => c.EstadoId == EstadoCajaConstants.AbiertaId
                         || c.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId);

            CajaDiaria? caja;
            if (request.CajaId.HasValue)
            {
                caja = await cajasQuery.FirstOrDefaultAsync(c => c.Id == request.CajaId.Value, cancellationToken);
            }
            else
            {
                var candidatas = await cajasQuery
                    .Where(c => c.UsuarioIdentityId == usuarioId)
                    .ToListAsync(cancellationToken);
                caja = candidatas
                    .OrderByDescending(c => c.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId)
                    .ThenByDescending(c => c.FechaApertura)
                    .FirstOrDefault();
            }

            if (caja == null)
                throw new InvalidOperationException("No se encontró un turno abierto o vencido pendiente de arqueo.");

            if (!esAdmin && caja.UsuarioIdentityId != usuarioId)
                throw new UnauthorizedAccessException("Solo puedes arquear tu propio turno de caja.");

            if (caja.EstadoId != EstadoCajaConstants.AbiertaId
                && caja.EstadoId != EstadoCajaConstants.VencidaPendienteArqueoId)
                throw new InvalidOperationException("El turno ya fue cerrado o consolidado.");

            var catalogoMetodos = await _context.CatalogoMetodosPago
                .Include(m => m.Moneda)
                .Where(m => m.Activo)
                .OrderBy(m => m.Orden)
                .ToListAsync(cancellationToken);

            var recibos = await _context.RecibosFactura
                .Include(r => r.DetallesPago)
                .Where(r => r.CajaDiariaId == caja.Id && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                .ToListAsync(cancellationToken);

            var todosLosPagos = recibos.SelectMany(r => r.DetallesPago).ToList();
            var calculados = CajaBolsillosCalculator.Calcular(catalogoMetodos, todosLosPagos, recibos);
            var declaracionesSolicitadas = request.Declaraciones ?? new List<MetodoDeclaradoDto>();

            var porMetodo = new Dictionary<Guid, MetodoDeclaradoDto>();
            foreach (var declaracion in declaracionesSolicitadas)
            {
                var metodo = declaracion.MetodoPagoId.HasValue
                    ? catalogoMetodos.FirstOrDefault(m => m.Id == declaracion.MetodoPagoId.Value)
                    : catalogoMetodos.FirstOrDefault(m =>
                        string.Equals(m.Valor, declaracion.MetodoPago, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(m.Nombre, declaracion.MetodoPago, StringComparison.OrdinalIgnoreCase));

                if (metodo == null)
                    throw new InvalidOperationException($"El método de pago '{declaracion.MetodoPago}' no está activo o no existe.");

                if (!porMetodo.TryGetValue(metodo.Id, out var acumulada))
                {
                    acumulada = new MetodoDeclaradoDto { MetodoPagoId = metodo.Id, MetodoPago = metodo.Valor };
                    porMetodo[metodo.Id] = acumulada;
                }

                if (metodo.EsVuelto)
                {
                    acumulada.MontoVueltos += declaracion.MontoVueltos > 0m
                        ? declaracion.MontoVueltos
                        : declaracion.MontoIngreso;
                }
                else
                {
                    acumulada.MontoIngreso += declaracion.MontoIngreso;
                    acumulada.MontoVueltos += declaracion.MontoVueltos;
                }

                acumulada.TasaCambioAplicada = declaracion.TasaCambioAplicada > 0m
                    ? declaracion.TasaCambioAplicada
                    : acumulada.TasaCambioAplicada;
                acumulada.NumeroLoteReferencia ??= declaracion.NumeroLoteReferencia;
                acumulada.Observacion ??= declaracion.Observacion;
            }

            // Compatibilidad con el formulario anterior: desplaza el vuelto declarado al método de salida asociado.
            foreach (var declaracion in declaracionesSolicitadas.Where(d => d.MontoVueltos > 0m && d.MetodoPagoId.HasValue))
            {
                var metodoIngreso = catalogoMetodos.FirstOrDefault(m => m.Id == declaracion.MetodoPagoId!.Value);
                if (metodoIngreso == null || metodoIngreso.EsVuelto) continue;
                var valorVuelto = CajaCalculationHelper.ObtenerMetodoVueltoAsociado(metodoIngreso.Valor);
                if (string.IsNullOrWhiteSpace(valorVuelto)) continue;
                var metodoVuelto = catalogoMetodos.FirstOrDefault(m =>
                    string.Equals(m.Valor, valorVuelto, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(m.Nombre, valorVuelto, StringComparison.OrdinalIgnoreCase));
                if (metodoVuelto == null) continue;

                if (!porMetodo.TryGetValue(metodoVuelto.Id, out var declaracionVuelto))
                {
                    declaracionVuelto = new MetodoDeclaradoDto { MetodoPagoId = metodoVuelto.Id, MetodoPago = metodoVuelto.Valor };
                    porMetodo[metodoVuelto.Id] = declaracionVuelto;
                }
                declaracionVuelto.MontoVueltos += declaracion.MontoVueltos;
                if (porMetodo.TryGetValue(metodoIngreso.Id, out var declaracionOriginal))
                    declaracionOriginal.MontoVueltos -= declaracion.MontoVueltos;
            }

            decimal tasaReferencia = request.TasaReferenciaCierre;
            if (tasaReferencia <= 0m && _context.TasaCambio != null)
            {
                tasaReferencia = await _context.TasaCambio
                    .AsNoTracking()
                    .Where(t => t.Activo)
                    .OrderByDescending(t => t.Fecha)
                    .Select(t => t.Monto)
                    .FirstOrDefaultAsync(cancellationToken);
            }
            if (tasaReferencia <= 0m) tasaReferencia = 1m;

            var declaracionesPorMetodo = new List<CajaDeclaracionMetodo>();
            decimal totalDeclaradoBaseUsd = 0m;
            decimal totalEsperadoBaseUsd = 0m;
            decimal totalVueltosBaseUsd = 0m;
            decimal efectivoUsd = caja.MontoInicialDivisa;
            decimal efectivoBs = caja.MontoInicialBs;
            decimal ingresosBs = 0m;

            foreach (var calc in calculados)
            {
                porMetodo.TryGetValue(calc.Metodo.Id, out var declarado);
                declarado ??= new MetodoDeclaradoDto { MetodoPagoId = calc.Metodo.Id, MetodoPago = calc.Metodo.Valor };

                decimal declaradoIngreso = calc.EsVuelto ? 0m : declarado.MontoIngreso;
                decimal declaradoVuelto = calc.EsVuelto
                    ? declarado.MontoVueltos
                    : declarado.MontoVueltos;
                decimal declaradoNetoOriginal = calc.EsVuelto
                    ? -declaradoVuelto
                    : declaradoIngreso - declaradoVuelto;

                decimal esperadoNetoOriginal = calc.EsperadoNetoOriginal;
                decimal diferenciaOriginal = declaradoNetoOriginal - esperadoNetoOriginal;

                decimal tasaAplicada = calc.Metodo.Moneda?.EsBaseUsd == true || calc.MonedaCodigo == "USD"
                    ? 1m
                    : declarado.TasaCambioAplicada > 0m ? declarado.TasaCambioAplicada : tasaReferencia;

                if (tasaAplicada <= 0m && calc.MonedaCodigo != "USD")
                    throw new InvalidOperationException($"Falta una tasa válida para convertir {calc.MonedaCodigo} a USD.");

                decimal declaradoNetoBaseUsd = calc.MonedaCodigo == "USD"
                    ? declaradoNetoOriginal
                    : declaradoNetoOriginal / tasaAplicada;

                decimal esperadoNetoBaseUsd = calc.EsperadoNetoBaseUsd;
                decimal diferenciaBaseUsd = declaradoNetoBaseUsd - esperadoNetoBaseUsd;

                totalDeclaradoBaseUsd += declaradoNetoBaseUsd;
                totalEsperadoBaseUsd += esperadoNetoBaseUsd;
                totalVueltosBaseUsd += calc.EsperadoVueltosBaseUsd;

                if (calc.CategoriaBolsillo == CajaBolsillosCalculator.EfectivoFisico)
                {
                    if (calc.MonedaCodigo == "USD") efectivoUsd += declaradoNetoOriginal;
                    if (calc.MonedaCodigo == "VES") efectivoBs += declaradoNetoOriginal;
                }

                if (calc.MonedaCodigo == "VES" && !calc.EsVuelto)
                    ingresosBs += declaradoIngreso;

                declaracionesPorMetodo.Add(new CajaDeclaracionMetodo(
                    caja.Id,
                    calc.Metodo.Id,
                    new CajaDeclaracionMontos(
                        declaradoIngreso,
                        declaradoVuelto,
                        calc.EsperadoIngresoOriginal,
                        calc.EsperadoVueltosOriginal,
                        diferenciaOriginal,
                        diferenciaBaseUsd,
                        calc.Metodo.GrupoMoneda,
                        calc.MonedaCodigo,
                        calc.CategoriaBolsillo,
                        declaradoNetoBaseUsd,
                        esperadoNetoBaseUsd,
                        declarado.NumeroLoteReferencia,
                        declarado.Observacion)));
            }

            decimal diferenciaTotal = totalDeclaradoBaseUsd - totalEsperadoBaseUsd;
            if (Math.Abs(diferenciaTotal) > 0.005m && string.IsNullOrWhiteSpace(request.Observaciones))
                throw new InvalidOperationException("Debes indicar una observación cuando exista una diferencia en el arqueo.");

            var ahoraLocal = _serverTime != null
                ? await _serverTime.GetNowAsync(cancellationToken)
                : SistemaSatHospitalario.Core.Domain.Common.VenezuelaTimeHelper.Now();

            var observaciones = string.IsNullOrWhiteSpace(request.Observaciones)
                ? null
                : request.Observaciones.Trim();

            _context.CajasDeclaracionesMetodos.AddRange(declaracionesPorMetodo);
            caja.RegistrarArqueo(tasaReferencia, totalEsperadoBaseUsd, totalDeclaradoBaseUsd, efectivoUsd, efectivoBs, observaciones);
            caja.CerrarPorAsistente(totalDeclaradoBaseUsd, totalEsperadoBaseUsd, diferenciaTotal, ahoraLocal, _currentUserService?.UserId);

            if (request.ConsolidarInmediatamente)
            {
                if (!esAdmin)
                    throw new UnauthorizedAccessException("Solo Administración puede consolidar una caja inmediatamente.");
                caja.ConsolidarCaja(_currentUserService?.UserId, ahoraLocal);
            }

            await _context.SaveChangesAsync(cancellationToken);

            return new CerrarCajaResult
            {
                CajaId = caja.Id,
                TotalIngresosUSD = Math.Round(totalDeclaradoBaseUsd, 2),
                TotalVueltoUSD = Math.Round(totalVueltosBaseUsd, 2),
                TotalIngresosBS = Math.Round(ingresosBs, 2),
                TotalDeclaradoBaseUSD = Math.Round(totalDeclaradoBaseUsd, 2),
                TotalEsperadoBaseUSD = Math.Round(totalEsperadoBaseUsd, 2),
                DiferenciaBaseUSD = Math.Round(diferenciaTotal, 2),
                EfectivoFisicoUSD = Math.Round(efectivoUsd, 2),
                EfectivoFisicoBs = Math.Round(efectivoBs, 2),
                EstadoId = caja.EstadoId,
                ConteoVentas = recibos.Count,
                Usuario = await _userResolver.ResolveUserIdAsync(caja.UsuarioIdentityId, cancellationToken),
                FechaCierre = DateTime.UtcNow
            };
        }
    }
}