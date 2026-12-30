using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetMiTurnoCajaQuery : IRequest<MiTurnoCajaDto> { }

    public class MiTurnoCajaDto
    {
        public Guid? CajaId { get; set; }
        public string Estado { get; set; } = "SIN_ABRIR";
        public int? EstadoId { get; set; }
        public DateTime? FechaApertura { get; set; }
        public DateTime? FechaOperativa { get; set; }
        public decimal MontoInicialUsd { get; set; }
        public decimal MontoInicialBs { get; set; }
        public decimal TasaReferenciaCierre { get; set; }
        public bool PuedeArquear { get; set; }
        public bool ModoCiego { get; set; }
        public bool PuedeVerEsperado { get; set; }
        public decimal? TotalEsperadoBaseUsd { get; set; }
        public decimal? EfectivoEsperadoUsd { get; set; }
        public decimal? EfectivoEsperadoBs { get; set; }
        public global::System.Collections.Generic.List<MiTurnoMetodoDto> Metodos { get; set; } = new();
    }

    public class MiTurnoMetodoDto
    {
        public Guid MetodoPagoId { get; set; }
        public string MetodoPago { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public string MonedaCodigo { get; set; } = "USD";
        public string CategoriaBolsillo { get; set; } = CajaBolsillosCalculator.BancoDivisa;
        public bool EsVuelto { get; set; }
        public bool TieneMovimientos { get; set; }
        public decimal? EsperadoIngresoOriginal { get; set; }
        public decimal? EsperadoVueltosOriginal { get; set; }
        public decimal? EsperadoNetoOriginal { get; set; }
        public decimal? EsperadoNetoBaseUsd { get; set; }
    }

    public class GetMiTurnoCajaQueryHandler : IRequestHandler<GetMiTurnoCajaQuery, MiTurnoCajaDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IConfiguration _configuration;

        public GetMiTurnoCajaQueryHandler(
            IApplicationDbContext context,
            ICurrentUserService currentUser,
            IConfiguration configuration)
        {
            _context = context;
            _currentUser = currentUser;
            _configuration = configuration;
        }

        public async Task<MiTurnoCajaDto> Handle(GetMiTurnoCajaQuery request, CancellationToken cancellationToken)
        {
            if (!_currentUser.UserId.HasValue || _currentUser.UserId.Value == Guid.Empty)
                throw new UnauthorizedAccessException("Se requiere un usuario autenticado para consultar el turno.");

            bool esAdminSupervisor = _currentUser.IsAdmin()
                || _currentUser.IsInRole("Administrador")
                || _currentUser.IsInRole("Supervisor");
            bool arqueoCiego = _configuration.GetValue<bool?>("Caja:ArqueoCiegoCajeros") ?? true;
            bool puedeVerEsperado = esAdminSupervisor || !arqueoCiego;

            var cajasUsuario = await _context.CajasDiarias
                .AsNoTracking()
                .Where(c => c.UsuarioIdentityId == _currentUser.UserId.Value
                         && (c.EstadoId == EstadoCajaConstants.AbiertaId
                          || c.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId))
                .ToListAsync(cancellationToken);

            var caja = cajasUsuario
                .OrderByDescending(c => c.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId)
                .ThenByDescending(c => c.FechaApertura)
                .FirstOrDefault();

            if (caja == null)
                return new MiTurnoCajaDto { PuedeArquear = false, ModoCiego = arqueoCiego && !esAdminSupervisor, PuedeVerEsperado = puedeVerEsperado };

            var recibos = await _context.RecibosFactura
                .AsNoTracking()
                .Include(r => r.DetallesPago)
                .Where(r => r.CajaDiariaId == caja.Id && r.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                .ToListAsync(cancellationToken);

            var catalogo = await _context.CatalogoMetodosPago
                .AsNoTracking()
                .Include(m => m.Moneda)
                .Where(m => m.Activo)
                .OrderBy(m => m.Orden)
                .ToListAsync(cancellationToken);

            var pagos = recibos.SelectMany(r => r.DetallesPago).ToList();
            var calculados = CajaBolsillosCalculator.Calcular(catalogo, pagos, recibos);
            var tasa = caja.TasaReferenciaCierre;
            if (tasa <= 0m && _context.TasaCambio != null)
            {
                tasa = await _context.TasaCambio.AsNoTracking()
                    .Where(t => t.Activo).OrderByDescending(t => t.Fecha)
                    .Select(t => t.Monto).FirstOrDefaultAsync(cancellationToken);
            }

            var totalEsperado = calculados.Sum(m => m.EsperadoNetoBaseUsd);
            var efectivoUsd = caja.MontoInicialDivisa
                + calculados.Where(m => m.CategoriaBolsillo == CajaBolsillosCalculator.EfectivoFisico && m.MonedaCodigo == "USD").Sum(m => m.EsperadoNetoBaseUsd);
            var efectivoBs = caja.MontoInicialBs
                + calculados.Where(m => m.CategoriaBolsillo == CajaBolsillosCalculator.EfectivoFisico && m.MonedaCodigo == "VES").Sum(m => m.EsperadoNetoOriginal);

            return new MiTurnoCajaDto
            {
                CajaId = caja.Id,
                EstadoId = caja.EstadoId,
                Estado = caja.EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId ? "VENCIDA_PENDIENTE_ARQUEO" : "ABIERTA",
                FechaApertura = caja.FechaApertura,
                FechaOperativa = caja.FechaOperativa,
                MontoInicialUsd = caja.MontoInicialDivisa,
                MontoInicialBs = caja.MontoInicialBs,
                TasaReferenciaCierre = tasa,
                PuedeArquear = true,
                ModoCiego = !puedeVerEsperado,
                PuedeVerEsperado = puedeVerEsperado,
                TotalEsperadoBaseUsd = puedeVerEsperado ? totalEsperado : null,
                EfectivoEsperadoUsd = puedeVerEsperado ? efectivoUsd : null,
                EfectivoEsperadoBs = puedeVerEsperado ? efectivoBs : null,
                Metodos = calculados.Select(m => new MiTurnoMetodoDto
                {
                    MetodoPagoId = m.Metodo.Id,
                    MetodoPago = m.Metodo.Valor,
                    Nombre = m.Metodo.Nombre,
                    MonedaCodigo = m.MonedaCodigo,
                    CategoriaBolsillo = m.CategoriaBolsillo,
                    EsVuelto = m.EsVuelto,
                    TieneMovimientos = Math.Abs(m.EsperadoIngresoOriginal) > 0.0001m || Math.Abs(m.EsperadoVueltosOriginal) > 0.0001m,
                    EsperadoIngresoOriginal = puedeVerEsperado ? m.EsperadoIngresoOriginal : null,
                    EsperadoVueltosOriginal = puedeVerEsperado ? m.EsperadoVueltosOriginal : null,
                    EsperadoNetoOriginal = puedeVerEsperado ? m.EsperadoNetoOriginal : null,
                    EsperadoNetoBaseUsd = puedeVerEsperado ? m.EsperadoNetoBaseUsd : null
                }).ToList()
            };
        }
    }
}