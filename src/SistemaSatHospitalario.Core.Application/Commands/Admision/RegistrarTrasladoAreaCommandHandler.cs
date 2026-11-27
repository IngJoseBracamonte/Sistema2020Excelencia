using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class RegistrarTrasladoAreaCommandHandler : IRequestHandler<RegistrarTrasladoAreaCommand, RegistrarTrasladoAreaResult>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;

        public RegistrarTrasladoAreaCommandHandler(IApplicationDbContext context, ICurrentUserService currentUserService)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _currentUserService = currentUserService;
        }

        public async Task<RegistrarTrasladoAreaResult> Handle(RegistrarTrasladoAreaCommand request, CancellationToken cancellationToken)
        {
            var cuenta = await _context.CuentasServicios
                .Include(c => c.Detalles)
                .FirstOrDefaultAsync(c => c.Id == request.CuentaId && c.EstadoId == EstadoCuentaConstants.AbiertaId, cancellationToken);

            if (cuenta == null)
            {
                throw new InvalidOperationException($"No se encontró una cuenta activa con ID {request.CuentaId}.");
            }

            // 1. Libera la cama de origen si existía
            if (cuenta.AreaClinicaId.HasValue)
            {
                var camaOrigen = await _context.AreasClinicas
                    .FirstOrDefaultAsync(a => a.Id == cuenta.AreaClinicaId.Value, cancellationToken);
                if (camaOrigen != null)
                {
                    camaOrigen.Liberar();
                }
            }

            // 2. Ocupa la cama destino (búsqueda resiliente por ID directo, GUID de área o coincidencia por Nombre/Código)
            AreaClinica? camaDestino = null;
            if (request.CamaDestinoId != Guid.Empty)
            {
                camaDestino = await _context.AreasClinicas
                    .Include(a => a.Sede)
                    .FirstOrDefaultAsync(a => a.Id == request.CamaDestinoId, cancellationToken);
            }

            if (camaDestino == null && Guid.TryParse(request.AreaDestino, out var areaGuid))
            {
                camaDestino = await _context.AreasClinicas
                    .Include(a => a.Sede)
                    .FirstOrDefaultAsync(a => a.Id == areaGuid, cancellationToken);
            }

            if (camaDestino == null && !string.IsNullOrWhiteSpace(request.AreaDestino))
            {
                var areaUpper = request.AreaDestino.Trim().ToUpperInvariant();
                camaDestino = await _context.AreasClinicas
                    .Include(a => a.Sede)
                    .FirstOrDefaultAsync(a => a.Activo && (a.Nombre.ToUpper() == areaUpper || a.Codigo.ToUpper() == areaUpper), cancellationToken);

                if (camaDestino == null)
                {
                    camaDestino = await _context.AreasClinicas
                        .Include(a => a.Sede)
                        .FirstOrDefaultAsync(a => a.Activo && (a.Nombre.ToUpper().Contains(areaUpper) || a.Codigo.ToUpper().Contains(areaUpper)), cancellationToken);
                }
            }

            if (camaDestino == null)
            {
                throw new InvalidOperationException($"No se encontró la cama destino con ID {request.CamaDestinoId} ni coincidencia para el área '{request.AreaDestino}'.");
            }

            camaDestino.MarcarComoOcupada();

            // Resolver nombre de la Sede/Área agrupadora y el nombre físico de la Cama/Habitación
            var sedeDestino = camaDestino.Sede;
            if (sedeDestino == null && _context.Sedes != null)
            {
                sedeDestino = await _context.Sedes.FirstOrDefaultAsync(s => s.Id == camaDestino.SedeId, cancellationToken);
            }
            string? sedeNombre = sedeDestino?.Nombre;
            if (string.IsNullOrWhiteSpace(sedeNombre))
            {
                sedeNombre = !string.IsNullOrWhiteSpace(request.AreaDestino) ? request.AreaDestino : "Sede General";
            }

            var camaNombre = camaDestino.Nombre;

            // 3. Actualiza el área clínica y subárea en la cuenta, y sincroniza el TipoIngreso (3FN DB-Driven)
            cuenta.AsignarAreaClinica(camaDestino.Id, sedeNombre);
            var nuevoTipoId = sedeDestino?.TipoIngresoId
                ?? ((sedeNombre ?? request.AreaDestino).ToUpperInvariant() switch
                {
                    var a when a.Contains("UCI") || a.Contains("INTENSIV") => TipoIngresoConstants.UciId,
                    var a when a.Contains("EMERG") => TipoIngresoConstants.EmergenciaId,
                    _ => TipoIngresoConstants.HospitalizacionId
                });
            cuenta.ActualizarTipoIngreso(nuevoTipoId);

            // 4. Si cambia el médico tratante, actualizar el médico asignado a la cuenta
            if (request.CambiaMedicoTratante && request.NuevoMedicoId.HasValue && request.NuevoMedicoId.Value != Guid.Empty)
            {
                cuenta.AsignarMedico(request.NuevoMedicoId.Value);
            }

            // 5. Vincular al Servicio de Catálogo (Maestro de Servicios - HOSPITALARIO) para Métricas y Facturación
            Guid? detalleId = null;
            decimal montoEfectivo = request.MontoACobrarUsd;
            if (request.MontoACobrarUsd >= 0)
            {
                ServicioClinico? servicioCatalogo = null;
                if (camaDestino.ServicioTarifaBaseId.HasValue)
                {
                    servicioCatalogo = await _context.ServiciosClinicos
                        .FirstOrDefaultAsync(s => s.Id == camaDestino.ServicioTarifaBaseId.Value, cancellationToken);
                }

                if (servicioCatalogo == null)
                {
                    string areaUpper = request.AreaDestino?.ToUpperInvariant() ?? string.Empty;
                    string codigoServicioTarget = areaUpper switch
                    {
                        var a when a.Contains("EMERG") => "HOSP-EMG-01",
                        var a when a.Contains("UCI") || a.Contains("INTENSIV") => "HOSP-UCI-01",
                        var a when a.Contains("HOSP") => "HOSP-HOS-01",
                        _ => "HOSP-HOS-01"
                    };

                    servicioCatalogo = await _context.ServiciosClinicos
                        .FirstOrDefaultAsync(s => s.Codigo == codigoServicioTarget, cancellationToken);

                    // Fallback si no se encuentra por código exacto: buscar el primero de tipo Hospitalario
                    if (servicioCatalogo == null)
                    {
                        servicioCatalogo = await _context.ServiciosClinicos
                            .FirstOrDefaultAsync(s => s.TipoServicio == "Hospitalario" || s.HonorariumCategory == "HOSPITALARIO", cancellationToken);
                    }

                    // Si no existe ningún servicio hospitalario, persistir uno por defecto para garantizar integridad referencial
                    if (servicioCatalogo == null)
                    {
                        servicioCatalogo = new ServicioClinico(codigoServicioTarget, $"Estancia / Traslado a {request.AreaDestino}", Math.Max(0m, request.MontoACobrarUsd), "Hospitalario")
                        {
                            HonorariumCategory = "HOSPITALARIO"
                        };
                        await _context.ServiciosClinicos.AddAsync(servicioCatalogo, cancellationToken);
                    }
                }

                montoEfectivo = request.MontoACobrarUsd > 0
                    ? request.MontoACobrarUsd
                    : (servicioCatalogo?.PrecioBase ?? 0m);

                Guid servicioId = servicioCatalogo.Id;
                string descripcionCargo = $"{servicioCatalogo.Descripcion} ({request.AreaDestino} - {request.CantidadHoras}h)";

                if (!string.IsNullOrWhiteSpace(request.Observacion))
                {
                    descripcionCargo += $" - Obs: {request.Observacion}";
                }

                var nuevoDetalle = cuenta.AgregarServicio(
                    servicioId,
                    descripcionCargo,
                    new ServicioItemPrecios(montoEfectivo, 0m, 1m),
                    new DetalleServicioConfig(
                        UsuarioCargaId: _currentUserService.UserId,
                        LegacyMappingId: servicioCatalogo?.LegacyMappingId,
                        AreaClinicaId: camaDestino.Id,
                        TipoServicioTexto: servicioCatalogo?.TipoServicio ?? "Hospitalario"
                    )
                );

                await _context.DetallesServicioCuenta.AddAsync(nuevoDetalle, cancellationToken);
                detalleId = nuevoDetalle.Id;
            }

            // Registrar Auditoría Inmutable (AuditLog)
            // Semántica estricta: AreaDestino = Sede/Área agrupadora (ej. "Depósito UCI"), Cama = Habitación/Cama física (ej. "Cama UCI 1")
            var auditLog = new AuditLog
            {
                UsuarioIdentityId = Guid.TryParse(request.UsuarioTraslado, out var uid) ? uid : (Guid?)null,
                ActionType = "TRASLADO_AREA",
                OldValue = $"AreaOrigen: {cuenta.SubAreaClinica ?? "N/A"}",
                NewValue = $"AreaDestino: {sedeNombre}, Cama: {camaNombre}, Monto: ${montoEfectivo:F2}",
                IpAddress = "127.0.0.1",
                Timestamp = DateTime.UtcNow
            };
            await _context.AuditLogs.AddAsync(auditLog, cancellationToken);

            if (_context.CuentasPorCobrar != null)
            {
                var arExistente = await _context.CuentasPorCobrar
                    .FirstOrDefaultAsync(c => c.CuentaServicioId == cuenta.Id && c.Estado != EstadoConstants.Anulada, cancellationToken);
                if (arExistente != null)
                {
                    arExistente.ActualizarMontoTotalAdministrativo(cuenta.CalcularTotal());
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            return new RegistrarTrasladoAreaResult
            {
                CuentaId = cuenta.Id,
                CamaDestinoId = camaDestino.Id,
                DetalleCargoId = detalleId,
                MontoCargadoUsd = montoEfectivo,
                Exitoso = true
            };
        }
    }
}
