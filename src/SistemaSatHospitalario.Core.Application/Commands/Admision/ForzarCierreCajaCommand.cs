using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class ForzarCierreCajaCommand : IRequest<Guid>
    {
        public Guid CajaId { get; set; }
        public string MotivoAuditoria { get; set; } = string.Empty;
    }

    public class ForzarCierreCajaCommandHandler : IRequestHandler<ForzarCierreCajaCommand, Guid>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService? _currentUser;
        private readonly IServerTimeProvider? _serverTime;

        public ForzarCierreCajaCommandHandler(
            IApplicationDbContext context,
            ICurrentUserService? currentUser = null,
            IServerTimeProvider? serverTime = null)
        {
            _context = context;
            _currentUser = currentUser;
            _serverTime = serverTime;
        }

        public async Task<Guid> Handle(ForzarCierreCajaCommand request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.MotivoAuditoria))
                throw new InvalidOperationException("El cierre forzado exige un motivo de auditoría.");

            var caja = await _context.CajasDiarias
                .FirstOrDefaultAsync(c => c.Id == request.CajaId, cancellationToken);

            if (caja == null)
                throw new InvalidOperationException("No se encontró la caja especificada.");

            if (caja.EstadoId != EstadoCajaConstants.AbiertaId
                && caja.EstadoId != EstadoCajaConstants.VencidaPendienteArqueoId)
                throw new InvalidOperationException("Solo se puede forzar el cierre de un turno abierto o vencido pendiente de arqueo.");

            var catalogo = await _context.CatalogoMetodosPago
                .Include(m => m.Moneda)
                .Where(m => m.Activo)
                .OrderBy(m => m.Orden)
                .ToListAsync(cancellationToken);

            var recibos = await _context.RecibosFactura
                .Include(r => r.DetallesPago)
                .Where(r => r.CajaDiariaId == caja.Id && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                .ToListAsync(cancellationToken);

            var pagos = recibos.SelectMany(r => r.DetallesPago).ToList();
            var calculados = CajaBolsillosCalculator.Calcular(catalogo, pagos, recibos);
            var declaraciones = new global::System.Collections.Generic.List<CajaDeclaracionMetodo>();

            decimal esperadoUsd = 0m;
            decimal efectivoUsd = caja.MontoInicialDivisa;
            decimal efectivoBs = caja.MontoInicialBs;

            foreach (var item in calculados)
            {
                esperadoUsd += item.EsperadoNetoBaseUsd;

                if (item.CategoriaBolsillo == CajaBolsillosCalculator.EfectivoFisico)
                {
                    if (item.MonedaCodigo == "USD") efectivoUsd += item.EsperadoNetoOriginal;
                    if (item.MonedaCodigo == "VES") efectivoBs += item.EsperadoNetoOriginal;
                }

                declaraciones.Add(new CajaDeclaracionMetodo(
                    caja.Id,
                    item.Metodo.Id,
                    new CajaDeclaracionMontos(
                        item.EsperadoIngresoOriginal,
                        item.EsperadoVueltosOriginal,
                        item.EsperadoIngresoOriginal,
                        item.EsperadoVueltosOriginal,
                        0m,
                        0m,
                        item.Metodo.GrupoMoneda,
                        item.MonedaCodigo,
                        item.CategoriaBolsillo,
                        item.EsperadoNetoBaseUsd,
                        item.EsperadoNetoBaseUsd,
                        null,
                        $"Cierre administrativo forzado: {request.MotivoAuditoria.Trim()}")));
            }

            var tasa = caja.TasaReferenciaCierre;
            if (tasa <= 0m && _context.TasaCambio != null)
            {
                tasa = await _context.TasaCambio
                    .AsNoTracking()
                    .Where(t => t.Activo)
                    .OrderByDescending(t => t.Fecha)
                    .Select(t => t.Monto)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            var ahora = _serverTime != null
                ? await _serverTime.GetNowAsync(cancellationToken)
                : SistemaSatHospitalario.Core.Domain.Common.VenezuelaTimeHelper.Now();

            _context.CajasDeclaracionesMetodos.AddRange(declaraciones);
            caja.RegistrarArqueo(
                tasa,
                esperadoUsd,
                esperadoUsd,
                efectivoUsd,
                efectivoBs,
                $"CIERRE FORZADO | {_currentUser?.UserName ?? "Administración"} | {request.MotivoAuditoria.Trim()}");
            caja.CerrarPorAsistente(esperadoUsd, esperadoUsd, 0m, ahora, _currentUser?.UserId);

            await _context.SaveChangesAsync(cancellationToken);
            return caja.Id;
        }
    }
}