using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetCajaTransaccionesQuery : IRequest<CajaTransaccionesDto>
    {
        public Guid CajaId { get; set; }
    }

    public class CajaTransaccionesDto
    {
        public Guid CajaId { get; set; }
        public string Estado { get; set; } = string.Empty;
        public global::System.Collections.Generic.List<CajaTransaccionDto> Transacciones { get; set; } = new();
    }

    public class CajaTransaccionDto
    {
        public Guid ReciboId { get; set; }
        public string NumeroRecibo { get; set; } = string.Empty;
        public string? NumeroComprobante { get; set; }
        public DateTime FechaPago { get; set; }
        public Guid PacienteId { get; set; }
        public string Paciente { get; set; } = string.Empty;
        public string Origen { get; set; } = string.Empty;
        public string MetodoPago { get; set; } = string.Empty;
        public string MonedaCodigo { get; set; } = "USD";
        public string Referencia { get; set; } = string.Empty;
        public decimal MontoOriginal { get; set; }
        public decimal EquivalenteBaseUsd { get; set; }
        public decimal TasaAplicada { get; set; }
        public bool EsVuelto { get; set; }
        public bool Anulado { get; set; }
    }

    public class GetCajaTransaccionesQueryHandler : IRequestHandler<GetCajaTransaccionesQuery, CajaTransaccionesDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public GetCajaTransaccionesQueryHandler(IApplicationDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<CajaTransaccionesDto> Handle(GetCajaTransaccionesQuery request, CancellationToken cancellationToken)
        {
            var caja = await _context.CajasDiarias.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == request.CajaId, cancellationToken);
            if (caja == null)
                throw new KeyNotFoundException("No se encontró el turno solicitado.");

            bool esAdmin = _currentUser.IsAdmin()
                || _currentUser.IsInRole("Administrador")
                || _currentUser.IsInRole("Supervisor");
            if (!esAdmin && caja.UsuarioIdentityId != _currentUser.UserId)
                throw new UnauthorizedAccessException("No tienes permiso para consultar las transacciones de este turno.");

            var recibos = await _context.RecibosFactura
                .AsNoTracking()
                .Include(r => r.CuentaServicio)
                    .ThenInclude(c => c.Paciente)
                .Include(r => r.CuentaServicio)
                    .ThenInclude(c => c.TipoIngresoNav)
                .Include(r => r.DetallesPago)
                    .ThenInclude(p => p.MetodoPagoNav)
                        .ThenInclude(m => m!.Moneda)
                .Where(r => r.CajaDiariaId == caja.Id)
                .OrderBy(r => r.FechaEmision)
                .ToListAsync(cancellationToken);

            return new CajaTransaccionesDto
            {
                CajaId = caja.Id,
                Estado = EstadoCajaConstants.ToLegacyString(caja.EstadoId),
                Transacciones = recibos.SelectMany(recibo => recibo.DetallesPago.Select(pago =>
                {
                    var metodo = pago.MetodoPagoNav;
                    var moneda = metodo == null ? "USD" : CajaBolsillosCalculator.ObtenerMonedaCodigo(metodo);
                    return new CajaTransaccionDto
                    {
                        ReciboId = recibo.Id,
                        NumeroRecibo = recibo.NumeroRecibo,
                        NumeroComprobante = recibo.NumeroComprobante,
                        FechaPago = pago.FechaPago,
                        PacienteId = recibo.PacienteId,
                        Paciente = recibo.CuentaServicio?.Paciente?.NombreCompleto ?? recibo.PacienteId.ToString(),
                        Origen = recibo.CuentaServicio?.TipoIngresoNav?.Nombre ?? "No especificado",
                        MetodoPago = metodo?.Valor ?? string.Empty,
                        MonedaCodigo = moneda,
                        Referencia = pago.ReferenciaBancaria,
                        MontoOriginal = pago.MontoAbonadoMoneda,
                        EquivalenteBaseUsd = pago.EquivalenteAbonadoBase,
                        TasaAplicada = pago.TasaCambioAplicada,
                        EsVuelto = metodo?.EsVuelto == true,
                        Anulado = pago.Anulado
                    };
                })).OrderBy(x => x.FechaPago).ToList()
            };
        }
    }
}