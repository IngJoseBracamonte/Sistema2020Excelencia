using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetDailyClosingQueryHandler : IRequestHandler<GetDailyClosingQuery, DailyClosingDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly IUserResolverService _userResolver;
        private readonly ICurrentUserService _currentUser;
        private readonly IConfiguration _configuration;

        public GetDailyClosingQueryHandler(IApplicationDbContext context, IUserResolverService userResolver,
            ICurrentUserService currentUser, IConfiguration configuration)
        {
            _context = context;
            _userResolver = userResolver;
            _currentUser = currentUser;
            _configuration = configuration;
        }

        public async Task<DailyClosingDto> Handle(GetDailyClosingQuery request, CancellationToken cancellationToken)
        {
            if (!_currentUser.UserId.HasValue || _currentUser.UserId.Value == Guid.Empty)
                throw new UnauthorizedAccessException("Se requiere una sesión autenticada para consultar el cierre personal.");

            var fecha = request.Fecha.Date;
            var esAdminSupervisor = _currentUser.IsAdmin()
                || _currentUser.IsInRole("Administrador")
                || _currentUser.IsInRole("Supervisor");
            var usuarioId = _currentUser.UserId.Value;

            if (esAdminSupervisor && Guid.TryParse(request.UserId, out var usuarioSolicitado))
                usuarioId = usuarioSolicitado;

            // Nunca buscar recibos globales por fecha: se limita a los turnos del usuario y fecha operativa.
            var cajasDelDia = await _context.CajasDiarias.AsNoTracking()
                .Where(c => c.UsuarioIdentityId == usuarioId && c.FechaOperativa == fecha)
                .OrderByDescending(c => c.FechaApertura)
                .ToListAsync(cancellationToken);

            var cajaIds = cajasDelDia.Select(c => c.Id).ToList();
            var recibos = cajaIds.Count == 0
                ? new global::System.Collections.Generic.List<SistemaSatHospitalario.Core.Domain.Entities.Admision.ReciboFactura>()
                : await _context.RecibosFactura.AsNoTracking()
                    .Include(r => r.DetallesPago).ThenInclude(p => p.MetodoPagoNav)
                    .Where(r => r.CajaDiariaId.HasValue && cajaIds.Contains(r.CajaDiariaId.Value)
                             && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                    .ToListAsync(cancellationToken);

            var pagosActivos = recibos.SelectMany(r => r.DetallesPago).Where(p => !p.Anulado).ToList();
            var modoCiego = _configuration.GetValue<bool?>("Caja:ArqueoCiegoCajeros") ?? true;
            var puedeVerImportes = esAdminSupervisor || !modoCiego;
            var cajaActual = cajasDelDia.FirstOrDefault(c =>
                c.EstadoId == EstadoCajaConstants.AbiertaId
                || c.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId);

            var nombreUsuario = _currentUser.UserName ?? "Usuario";
            if (esAdminSupervisor && usuarioId != _currentUser.UserId.Value)
                nombreUsuario = await _userResolver.ResolveUserIdAsync(usuarioId, cancellationToken) ?? usuarioId.ToString();

            return new DailyClosingDto
            {
                Fecha = fecha,
                Usuario = nombreUsuario,
                TotalOrdenes = recibos.Count,
                TotalVendidoUSD = puedeVerImportes ? recibos.Sum(r => r.TotalFacturadoUSD) : null,
                TotalRecaudadoBase = puedeVerImportes ? pagosActivos.Sum(p => p.EquivalenteAbonadoBase) : null,
                IsCajaAbierta = cajaActual?.EstadoId == EstadoCajaConstants.AbiertaId,
                EstadoTurno = cajaActual == null ? (cajasDelDia.Count == 0 ? "SIN_ABRIR" : "CERRADA")
                    : cajaActual.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId ? "VENCIDA_PENDIENTE_ARQUEO" : "ABIERTA",
                PuedeVerEsperado = puedeVerImportes,
                DesgloseMetodos = pagosActivos.GroupBy(p => p.MetodoPagoNav?.Nombre ?? "Sin método")
                    .Select(g => new PaymentMethodSummaryDto
                    {
                        Metodo = g.Key,
                        MontoMonedaOriginal = puedeVerImportes ? g.Sum(p => p.MontoAbonadoMoneda) : null,
                        MontoEquivalenteBase = puedeVerImportes ? g.Sum(p => p.EquivalenteAbonadoBase) : null,
                        Conteo = g.Count()
                    }).ToList()
            };
        }
    }
}