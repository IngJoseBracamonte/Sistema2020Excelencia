using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetActaCierreCajaPdfQuery : IRequest<byte[]>
    {
        public Guid CajaId { get; set; }
    }

    public class GetActaCierreCajaPdfQueryHandler : IRequestHandler<GetActaCierreCajaPdfQuery, byte[]>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IUserResolverService _userResolver;
        private readonly IPdfService _pdfService;

        public GetActaCierreCajaPdfQueryHandler(
            IApplicationDbContext context,
            ICurrentUserService currentUser,
            IUserResolverService userResolver,
            IPdfService pdfService)
        {
            _context = context;
            _currentUser = currentUser;
            _userResolver = userResolver;
            _pdfService = pdfService;
        }

        public async Task<byte[]> Handle(GetActaCierreCajaPdfQuery request, CancellationToken cancellationToken)
        {
            var caja = await _context.CajasDiarias
                .AsNoTracking()
                .Include(c => c.EstadoNav)
                .Include(c => c.SedeNav)
                .Include(c => c.DeclaracionesPorMetodo)
                    .ThenInclude(d => d.MetodoPago)
                .FirstOrDefaultAsync(c => c.Id == request.CajaId, cancellationToken);

            if (caja == null)
                throw new InvalidOperationException("No se encontró el turno de caja solicitado.");

            var esAdmin = _currentUser.IsAdmin()
                || _currentUser.IsInRole("Administrador")
                || _currentUser.IsInRole("Supervisor");
            if (!esAdmin && caja.UsuarioIdentityId != _currentUser.UserId)
                throw new UnauthorizedAccessException("Solo el dueño del turno o Administración puede descargar el acta.");

            if (caja.EstadoId != EstadoCajaConstants.CerradaPorAsistenteId
                && caja.EstadoId != EstadoCajaConstants.CerradaId)
                throw new InvalidOperationException("El acta formal se genera después del arqueo del turno.");

            var userName = await _userResolver.ResolveUserIdAsync(caja.UsuarioIdentityId, cancellationToken);
            var recibos = await _context.RecibosFactura
                .AsNoTracking()
                .Include(r => r.DetallesPago)
                    .ThenInclude(p => p.MetodoPagoNav)
                        .ThenInclude(m => m!.Moneda)
                .Include(r => r.CuentaServicio)
                    .ThenInclude(c => c.Paciente)
                .Where(r => r.CajaDiariaId == caja.Id)
                .OrderBy(r => r.FechaEmision)
                .ToListAsync(cancellationToken);

            var data = new ActaCierreCajaPdfDto
            {
                CajaId = caja.Id,
                NumeroActa = $"ACTA-{caja.FechaOperativa:yyyyMMdd}-{caja.Id.ToString()[..8].ToUpperInvariant()}",
                Usuario = userName ?? "Usuario no identificado",
                Sede = caja.SedeNav?.Nombre ?? "Sede no especificada",
                Estado = EstadoCajaConstants.ToLegacyString(caja.EstadoId),
                FechaOperativa = caja.FechaOperativa,
                FechaApertura = VenezuelaTimeHelper.ToVenezuelaTime(caja.FechaApertura),
                FechaCierre = caja.FechaCierre.HasValue ? VenezuelaTimeHelper.ToVenezuelaTime(caja.FechaCierre.Value) : null,
                FondoInicialUsd = caja.MontoInicialDivisa,
                FondoInicialBs = caja.MontoInicialBs,
                TasaReferenciaCierre = caja.TasaReferenciaCierre,
                TotalEsperadoBaseUsd = caja.TotalEsperadoBaseUsd,
                TotalDeclaradoBaseUsd = caja.TotalDeclaradoBaseUsd,
                DiferenciaBaseUsd = caja.DiferenciaBaseUsd,
                EfectivoFisicoDeclaradoUsd = caja.EfectivoFisicoDeclaradoUsd,
                EfectivoFisicoDeclaradoBs = caja.EfectivoFisicoDeclaradoBs,
                Observaciones = caja.ObservacionesCierre ?? string.Empty,
                Metodos = caja.DeclaracionesPorMetodo.Select(d => new ActaCajaMetodoPdfDto
                {
                    Metodo = d.MetodoPago?.Nombre ?? d.MetodoPago?.Valor ?? string.Empty,
                    MonedaCodigo = d.MonedaCodigo,
                    CategoriaBolsillo = d.CategoriaBolsillo,
                    EsperadoOriginal = d.MontoEsperadoIngreso - d.MontoEsperadoVueltos,
                    DeclaradoOriginal = d.MontoIngresado - d.MontoVueltos,
                    DiferenciaOriginal = d.DiferenciaOriginal,
                    EsperadoBaseUsd = d.MontoEsperadoBaseUsd,
                    DeclaradoBaseUsd = d.MontoDeclaradoBaseUsd,
                    DiferenciaBaseUsd = d.MontoDeclaradoBaseUsd - d.MontoEsperadoBaseUsd,
                    NumeroLoteReferencia = d.NumeroLoteReferencia ?? string.Empty,
                    Observacion = d.Observacion ?? string.Empty
                }).OrderBy(d => d.CategoriaBolsillo).ThenBy(d => d.MonedaCodigo).ThenBy(d => d.Metodo).ToList(),
                Movimientos = recibos.SelectMany(r => r.DetallesPago.Select(p =>
                {
                    var method = p.MetodoPagoNav;
                    return new ActaCajaMovimientoPdfDto
                    {
                        Fecha = VenezuelaTimeHelper.ToVenezuelaTime(p.FechaPago),
                        Recibo = r.NumeroRecibo,
                        Paciente = r.CuentaServicio?.Paciente?.NombreCorto ?? "Paciente",
                        Metodo = method?.Nombre ?? method?.Valor ?? "Método no identificado",
                        MonedaCodigo = method == null ? "USD" : CajaBolsillosCalculator.ObtenerMonedaCodigo(method),
                        MontoOriginal = p.MontoAbonadoMoneda,
                        EquivalenteUsd = p.EquivalenteAbonadoBase,
                        Referencia = p.ReferenciaBancaria ?? string.Empty,
                        EsVuelto = method?.EsVuelto == true,
                        Anulado = p.Anulado
                    };
                })).OrderBy(m => m.Fecha).ToList()
            };

            return _pdfService.GenerarActaCierreCajaPdf(data);
        }
    }
}