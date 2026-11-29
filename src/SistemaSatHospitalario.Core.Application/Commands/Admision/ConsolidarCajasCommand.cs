using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using System.Security.Cryptography.X509Certificates;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class ConsolidarCajasResult
    {
        public decimal TotalRecaudado { get; set; }
        public decimal TotalEsperado { get; set; }
        public decimal DiferenciaNeta { get; set; }
        public int CajasActivas { get; set; }
        public int CierresPendientes { get; set; }
        public int CierresRealizados { get; set; }
        public decimal EfectivoEnBoveda { get; set; }
    }

    public class ConsolidarCajasCommand : IRequest<ConsolidarCajasResult>
    {
    }

    public class ConsolidarCajasCommandHandler : IRequestHandler<ConsolidarCajasCommand, ConsolidarCajasResult>
    {
        private readonly IApplicationDbContext _context;

        public ConsolidarCajasCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<ConsolidarCajasResult> Handle(ConsolidarCajasCommand request, CancellationToken cancellationToken)
        {
            // Obtener todas las cajas diarias del día de hoy
            var today = DateTime.UtcNow.Date;
            var tomorrow = today.AddDays(1);

            var cajasHoy = await _context.CajasDiarias
                .Include(c => c.DeclaracionesPorMetodo)
                    .ThenInclude(d => d.MetodoPago)
                .Where(c => c.FechaApertura >= today && c.FechaApertura < tomorrow)
                .ToListAsync(cancellationToken);

            // Consolidar todas las cajas que estén "CerradaPorAsistente"
            var cajasPorConsolidar = cajasHoy.Where(c => c.EstadoId == EstadoCajaConstants.CerradaPorAsistenteId).ToList();
            foreach (var caja in cajasPorConsolidar)
            {
                caja.ConsolidarCaja();
            }

            await _context.SaveChangesAsync(cancellationToken);

            // Recalcular métricas para el resultado
            var cajasActivas = cajasHoy.Count(c => c.EstadoId == EstadoCajaConstants.AbiertaId);
            var cierresPendientes = cajasHoy.Count(c => c.EstadoId == EstadoCajaConstants.CerradaPorAsistenteId);
            var cierresRealizados = cajasHoy.Count(c => c.EstadoId == EstadoCajaConstants.CerradaId);

            var cajasCerradas = cajasHoy.Where(c => c.EstadoId == EstadoCajaConstants.CerradaId).ToList();
            decimal totalRecaudado = 0m;
            decimal totalEsperado = 0m;

            foreach (var caja in cajasCerradas)
            {
                foreach (var dec in caja.DeclaracionesPorMetodo)
                {
                    var esUsd = dec.MetodoPago == null || dec.MetodoPago.EsUSD || dec.MetodoPago.GrupoMoneda == 1;
                    var netoDec = dec.MontoIngresado - dec.MontoVueltos;
                    var netoEsp = dec.MontoEsperadoIngreso - dec.MontoEsperadoVueltos;
                    if (esUsd)
                    {
                        totalRecaudado += netoDec;
                        totalEsperado += netoEsp;
                    }
                    else
                    {
                        // DiferenciaBase = DeclaradoBase - EsperadoBase
                        totalDiferenciaFromDec(dec, netoDec, netoEsp, ref totalRecaudado, ref totalEsperado);
                    }
                }
            }

            decimal diferenciaNeta = totalRecaudado - totalEsperado;
            decimal efectivoEnBoveda = totalRecaudado;

            return new ConsolidarCajasResult
            {
                TotalRecaudado = Math.Round(totalRecaudado, 2),
                TotalEsperado = Math.Round(totalEsperado, 2),
                DiferenciaNeta = Math.Round(diferenciaNeta, 2),
                CajasActivas = cajasActivas,
                CierresPendientes = cierresPendientes,
                CierresRealizados = cierresRealizados,
                EfectivoEnBoveda = Math.Round(efectivoEnBoveda, 2)
            };
        }

        private static void totalDiferenciaFromDec(
            SistemaSatHospitalario.Core.Domain.Entities.Admision.CajaDeclaracionMetodo dec,
            decimal netoDecOriginal,
            decimal netoEspOriginal,
            ref decimal totalRecaudado,
            ref decimal totalEsperado)
        {
            if (Math.Abs(dec.DiferenciaOriginal) > 0.0001m && Math.Abs(dec.DiferenciaBase) > 0.0001m)
            {
                var tasaInferida = dec.DiferenciaOriginal / dec.DiferenciaBase;
                if (tasaInferida > 0)
                {
                    totalRecaudado += netoDecOriginal / tasaInferida;
                    totalEsperado += netoEspOriginal / tasaInferida;
                }
            }
        }
    }
}
