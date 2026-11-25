using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;

namespace SistemaSatHospitalario.Infrastructure.Persistence.Repositories
{
    public class BillingRepository : IBillingRepository
    {
        private readonly SatHospitalarioDbContext _context;

        public BillingRepository(SatHospitalarioDbContext context)
        {
            _context = context;
        }

        public async Task<CuentaServicios?> ObtenerCuentaAbiertaPorPacienteAsync(Guid pacienteId, CancellationToken cancellationToken)
        {
            return await _context.CuentasServicios
                .Include(c => c.Detalles)
                .FirstOrDefaultAsync(c => c.PacienteId == pacienteId && c.EstadoId == EstadoCuentaConstants.AbiertaId, cancellationToken);
        }

        public async Task<CuentaServicios?> ObtenerCuentaPorIdAsync(Guid cuentaId, CancellationToken cancellationToken)
        {
            return await _context.CuentasServicios
                .Include(c => c.Detalles)
                .FirstOrDefaultAsync(c => c.Id == cuentaId, cancellationToken);
        }

        public async Task<List<CuentaServicios>> ObtenerCuentasPorPacienteAsync(Guid pacienteId, CancellationToken cancellationToken)
        {
            return await _context.CuentasServicios
                .AsNoTracking()
                .Include(c => c.EstadoNav)
                .Include(c => c.TipoIngresoNav)
                .Include(c => c.Detalles)
                    .ThenInclude(d => d.TipoServicioNav)
                .Where(c => c.PacienteId == pacienteId)
                .OrderByDescending(c => c.FechaCarga)
                .ToListAsync(cancellationToken);
        }

        public async Task AgregarCuentaAsync(CuentaServicios cuenta, CancellationToken cancellationToken)
        {
            await _context.CuentasServicios.AddAsync(cuenta, cancellationToken);
        }

        public Task ActualizarCuentaAsync(CuentaServicios cuenta, CancellationToken cancellationToken)
        {
            _context.CuentasServicios.Update(cuenta);
            return Task.CompletedTask;
        }

        public async Task ForzarCierreCuentaAsync(Guid cuentaId, DateTime fechaCierre, string? destinoPaciente, string? personalRelevo, CancellationToken cancellationToken)
        {
            // Senior Standard: Database-agnostic parameterization for cross-provider support (MySQL & SQLite)
            // 3FN: la tabla moderna usa EstadoId (FK a EstadosCuenta), no la columna legacy 'Estado'.
            int estadoId = EstadoCuentaConstants.FacturadaId;
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE CuentasServicios SET EstadoId = {estadoId}, FechaCierre = {fechaCierre}, DestinoPaciente = {destinoPaciente}, PersonalRelevo = {personalRelevo} WHERE Id = {cuentaId}",
                cancellationToken);
        }

        public async Task AgregarCitaMedicaAsync(CitaMedica cita, CancellationToken cancellationToken)
        {
            await _context.CitasMedicas.AddAsync(cita, cancellationToken);
        }

        public async Task<bool> ExisteCitaSimultaneaAsync(Guid medicoId, DateTime hora, CancellationToken cancellationToken)
        {
            if (_context.CitasMedicas.Local.Any(c => c.MedicoId == medicoId && c.HoraPautada == hora && c.EstadoId != EstadoCitaConstants.CanceladaId))
            {
                return true;
            }

            return await _context.CitasMedicas.AnyAsync(c => c.MedicoId == medicoId && c.HoraPautada == hora && c.EstadoId != EstadoCitaConstants.CanceladaId, cancellationToken);
        }

        public async Task CancelarCitaMedicaAsync(Guid cuentaId, Guid medicoId, DateTime? hora, CancellationToken cancellationToken)
        {
            CitaMedica? cita = null;

            if (hora.HasValue)
            {
                cita = await _context.CitasMedicas
                    .FirstOrDefaultAsync(
                        c => c.CuentaServicioId == cuentaId
                          && c.MedicoId == medicoId
                          && c.HoraPautada == hora.Value
                          && c.EstadoId != EstadoCitaConstants.CanceladaId,
                        cancellationToken);
            }

            // Respaldo por orden de llegada (hora asignada en servidor con precisión de segundos)
            cita ??= await _context.CitasMedicas
                .Where(c => c.CuentaServicioId == cuentaId
                         && c.MedicoId == medicoId
                         && c.EstadoId != EstadoCitaConstants.CanceladaId)
                .OrderByDescending(c => c.FechaRegistro)
                .FirstOrDefaultAsync(cancellationToken);

            cita?.Cancelar();
        }

        public async Task CancelarCitaPorIdAsync(Guid citaId, CancellationToken cancellationToken)
        {
            var cita = await _context.CitasMedicas.FindAsync(new object[] { citaId }, cancellationToken);
            if (cita != null)
            {
                cita.Cancelar();
            }
        }

        public async Task LiberarReservaTemporalAsync(Guid medicoId, DateTime hora, string usuarioId, CancellationToken cancellationToken)
        {
            // Normalizar a precisión de minuto
            var targetHora = new DateTime(hora.Year, hora.Month, hora.Day, hora.Hour, hora.Minute, 0, DateTimeKind.Unspecified);

            await _context.ReservasTemporales
                .Where(r => r.MedicoId == medicoId && r.HoraPautada == targetHora && r.UsuarioIdentityId.ToString() == usuarioId)
                .ExecuteDeleteAsync(cancellationToken);
        }

        public async Task GuardarCambiosAsync(CancellationToken cancellationToken)
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
