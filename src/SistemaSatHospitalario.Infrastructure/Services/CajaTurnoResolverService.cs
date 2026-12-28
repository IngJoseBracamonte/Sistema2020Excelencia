using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Infrastructure.Services
{
    /// <summary>
    /// Resuelve un único turno por usuario. FechaApertura se persiste en UTC;
    /// las reglas de vigencia y FechaOperativa se calculan con el reloj local del hospital.
    /// </summary>
    public sealed class CajaTurnoResolverService : ICajaTurnoResolverService
    {
        public static readonly TimeSpan VigenciaMaximaTurno = TimeSpan.FromHours(16);
        private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> UserLocks = new();

        private readonly IApplicationDbContext _context;
        private readonly IServerTimeProvider _serverTime;
        private readonly ILogger<CajaTurnoResolverService> _logger;

        public CajaTurnoResolverService(
            IApplicationDbContext context,
            IServerTimeProvider serverTime,
            ILogger<CajaTurnoResolverService> logger)
        {
            _context = context;
            _serverTime = serverTime;
            _logger = logger;
        }

        public static bool DebeVencer(DateTime fechaAperturaUtc, DateTime ahoraLocal)
        {
            var aperturaUtc = DateTime.SpecifyKind(fechaAperturaUtc, DateTimeKind.Utc);
            var aperturaLocal = TimeZoneInfo.ConvertTimeFromUtc(aperturaUtc, TimeZoneInfo.Local);
            var ahora = DateTime.SpecifyKind(ahoraLocal, DateTimeKind.Unspecified);
            var inicio = DateTime.SpecifyKind(aperturaLocal, DateTimeKind.Unspecified);
            return ahora - inicio > VigenciaMaximaTurno;
        }

        public async Task<CajaDiaria> AbrirTurnoAsync(
            Guid usuarioId,
            string nombreUsuario,
            decimal montoInicialUsd,
            decimal montoInicialBs,
            Guid? sedeId,
            CancellationToken cancellationToken = default)
        {
            if (montoInicialUsd < 0m || montoInicialBs < 0m)
                throw new InvalidOperationException("El fondo inicial no puede ser negativo.");
            if (usuarioId == Guid.Empty)
                throw new InvalidOperationException("No se pudo identificar al usuario que abre el turno.");

            var gate = UserLocks.GetOrAdd(usuarioId, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken);
            try
            {
                var ahoraLocal = await _serverTime.GetNowAsync(cancellationToken);
                var cajasAbiertas = await _context.CajasDiarias
                    .Where(c => c.EstadoId == EstadoCajaConstants.AbiertaId && c.UsuarioIdentityId == usuarioId)
                    .OrderByDescending(c => c.FechaApertura)
                    .ToListAsync(cancellationToken);

                var turnoVigente = cajasAbiertas.FirstOrDefault(c => !DebeVencer(c.FechaApertura, ahoraLocal));
                foreach (var antiguo in cajasAbiertas.Where(c => DebeVencer(c.FechaApertura, ahoraLocal)))
                {
                    antiguo.MarcarVencidaPendienteArqueo(ahoraLocal);
                    _logger.LogWarning("Turno {CajaId} vencido al intentar abrir un nuevo turno para {UsuarioId}.", antiguo.Id, usuarioId);
                }

                if (turnoVigente != null)
                {
                    if (cajasAbiertas.Any(c => DebeVencer(c.FechaApertura, ahoraLocal)))
                        await _context.SaveChangesAsync(cancellationToken);
                    return turnoVigente;
                }

                var nuevoTurno = new CajaDiaria(
                    montoInicialUsd,
                    montoInicialBs,
                    usuarioId.ToString(),
                    string.IsNullOrWhiteSpace(nombreUsuario) ? "Cajero" : nombreUsuario.Trim(),
                    ahoraLocal,
                    sedeId);
                await _context.CajasDiarias.AddAsync(nuevoTurno, cancellationToken);
                await _context.SaveChangesAsync(cancellationToken);
                return nuevoTurno;
            }
            finally
            {
                gate.Release();
            }
        }

        public async Task<CajaDiaria> ObtenerOCrearTurnoVigenteAsync(
            Guid usuarioId,
            string nombreUsuario,
            Guid? sedeId,
            CancellationToken cancellationToken = default)
        {
            if (usuarioId == Guid.Empty)
                throw new InvalidOperationException("No se pudo resolver el usuario autenticado para abrir su turno de caja.");

            var gate = UserLocks.GetOrAdd(usuarioId, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken);
            try
            {
                var ahoraLocal = await _serverTime.GetNowAsync(cancellationToken);
                var cajasAbiertas = await _context.CajasDiarias
                    .Where(c => c.EstadoId == EstadoCajaConstants.AbiertaId
                             && c.UsuarioIdentityId == usuarioId)
                    .OrderByDescending(c => c.FechaApertura)
                    .ToListAsync(cancellationToken);

                var turnoMasReciente = cajasAbiertas.FirstOrDefault();
                var cambios = false;

                foreach (var turnoAntiguo in cajasAbiertas.Where(c => DebeVencer(c.FechaApertura, ahoraLocal)))
                {
                    turnoAntiguo.MarcarVencidaPendienteArqueo(ahoraLocal);
                    cambios = true;
                    _logger.LogWarning(
                        "El turno {CajaId} del usuario {UsuarioId} venció por superar las 16 horas y quedó pendiente de arqueo.",
                        turnoAntiguo.Id,
                        usuarioId);
                }

                if (turnoMasReciente != null && !DebeVencer(turnoMasReciente.FechaApertura, ahoraLocal))
                {
                    if (cambios)
                        await _context.SaveChangesAsync(cancellationToken);

                    return turnoMasReciente;
                }

                var nuevoTurno = new CajaDiaria(
                    0m,
                    0m,
                    usuarioId.ToString(),
                    string.IsNullOrWhiteSpace(nombreUsuario) ? "Cajero" : nombreUsuario.Trim(),
                    ahoraLocal,
                    sedeId);

                await _context.CajasDiarias.AddAsync(nuevoTurno, cancellationToken);
                await _context.SaveChangesAsync(cancellationToken);
                _logger.LogInformation(
                    "Se abrió automáticamente el turno {CajaId} para el usuario {UsuarioId}, fecha operativa {FechaOperativa}.",
                    nuevoTurno.Id,
                    usuarioId,
                    nuevoTurno.FechaOperativa);
                return nuevoTurno;
            }
            finally
            {
                gate.Release();
            }
        }
    }
}