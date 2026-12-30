using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Common;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class ConsolidarCajasResult
    {
        public decimal TotalRecaudado { get; set; }
        public decimal TotalEsperado { get; set; }
        public decimal DiferenciaNeta { get; set; }
        public int CajasActivas { get; set; }
        public int CajasVencidasPendientesArqueo { get; set; }
        public int CierresPendientes { get; set; }
        public int CierresRealizados { get; set; }
        public decimal EfectivoEnBoveda { get; set; }
        public decimal BancosDigitalesUsd { get; set; }
        public decimal BancosDigitalesBsUsd { get; set; }
    }

    public class ConsolidarCajasCommand : IRequest<ConsolidarCajasResult> { }

    public class ConsolidarCajasCommandHandler : IRequestHandler<ConsolidarCajasCommand, ConsolidarCajasResult>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService? _currentUser;
        private readonly IServerTimeProvider? _serverTime;

        public ConsolidarCajasCommandHandler(
            IApplicationDbContext context,
            ICurrentUserService? currentUser = null,
            IServerTimeProvider? serverTime = null)
        {
            _context = context;
            _currentUser = currentUser;
            _serverTime = serverTime;
        }

        public async Task<ConsolidarCajasResult> Handle(ConsolidarCajasCommand request, CancellationToken cancellationToken)
        {
            var ahora = _serverTime != null
                ? await _serverTime.GetNowAsync(cancellationToken)
                : VenezuelaTimeHelper.Now();
            var fechaOperativa = ahora.Date;
            var desdeUtc = DateTime.SpecifyKind(fechaOperativa, DateTimeKind.Utc).AddHours(4);
            var hastaUtc = DateTime.SpecifyKind(fechaOperativa.AddDays(1), DateTimeKind.Utc).AddHours(4);

            // Incluye turnos del día operativo actual, turnos cerrados/consolidados hoy (p. ej. guardia nocturna)
            // y cualquier cierre de cajero aún pendiente de consolidar en bóveda.
            var cajasHoy = await _context.CajasDiarias
                .Include(c => c.DeclaracionesPorMetodo)
                .Where(c => c.FechaOperativa == fechaOperativa
                         || c.EstadoId == EstadoCajaConstants.CerradaPorAsistenteId
                         || (c.FechaCierre.HasValue && c.FechaCierre.Value >= desdeUtc && c.FechaCierre.Value < hastaUtc)
                         || (c.FechaConsolidacion.HasValue && c.FechaConsolidacion.Value >= desdeUtc && c.FechaConsolidacion.Value < hastaUtc))
                .ToListAsync(cancellationToken);

            var cajasPorConsolidar = cajasHoy
                .Where(c => c.EstadoId == EstadoCajaConstants.CerradaPorAsistenteId)
                .ToList();

            foreach (var caja in cajasPorConsolidar)
                caja.ConsolidarCaja(_currentUser?.UserId, ahora);

            await _context.SaveChangesAsync(cancellationToken);

            var cajasCerradas = cajasHoy
                .Where(c => c.EstadoId == EstadoCajaConstants.CerradaId)
                .ToList();

            decimal totalRecaudado = 0m;
            decimal totalEsperado = 0m;
            decimal efectivoFisicoEnBoveda = 0m;
            decimal bancosUsd = 0m;
            decimal bancosBsUsd = 0m;

            foreach (var caja in cajasCerradas)
            {
                foreach (var declaracion in caja.DeclaracionesPorMetodo)
                {
                    // Los valores base USD fueron conservados por cada movimiento, con su tasa histórica.
                    totalRecaudado += declaracion.MontoDeclaradoBaseUsd;
                    totalEsperado += declaracion.MontoEsperadoBaseUsd;

                    switch (declaracion.CategoriaBolsillo)
                    {
                        case "EFECTIVO_FISICO":
                            efectivoFisicoEnBoveda += declaracion.MontoDeclaradoBaseUsd;
                            break;
                        case "BANCO_VES":
                            bancosBsUsd += declaracion.MontoDeclaradoBaseUsd;
                            break;
                        case "BANCO_DIVISA":
                            bancosUsd += declaracion.MontoDeclaradoBaseUsd;
                            break;
                    }
                }

                // El fondo inicial forma parte de la gaveta, no de los bancos.
                efectivoFisicoEnBoveda += caja.MontoInicialDivisa;
                if (caja.MontoInicialBs > 0m && caja.TasaReferenciaCierre > 0m)
                    efectivoFisicoEnBoveda += caja.MontoInicialBs / caja.TasaReferenciaCierre;
            }

            return new ConsolidarCajasResult
            {
                TotalRecaudado = Math.Round(totalRecaudado, 2, MidpointRounding.AwayFromZero),
                TotalEsperado = Math.Round(totalEsperado, 2, MidpointRounding.AwayFromZero),
                DiferenciaNeta = Math.Round(totalRecaudado - totalEsperado, 2, MidpointRounding.AwayFromZero),
                CajasActivas = cajasHoy.Count(c => c.EstadoId == EstadoCajaConstants.AbiertaId),
                CajasVencidasPendientesArqueo = cajasHoy.Count(c => c.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId),
                CierresPendientes = cajasHoy.Count(c => c.EstadoId == EstadoCajaConstants.CerradaPorAsistenteId),
                CierresRealizados = cajasHoy.Count(c => c.EstadoId == EstadoCajaConstants.CerradaId),
                EfectivoEnBoveda = Math.Round(efectivoFisicoEnBoveda, 2, MidpointRounding.AwayFromZero),
                BancosDigitalesUsd = Math.Round(bancosUsd, 2, MidpointRounding.AwayFromZero),
                BancosDigitalesBsUsd = Math.Round(bancosBsUsd, 2, MidpointRounding.AwayFromZero)
            };
        }
    }
}