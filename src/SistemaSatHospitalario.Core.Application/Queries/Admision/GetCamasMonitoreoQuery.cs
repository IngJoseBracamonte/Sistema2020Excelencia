using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetCamasMonitoreoQuery : IRequest<List<CamaMonitoreoDto>>
    {
    }

    public class GetCamasMonitoreoQueryHandler : IRequestHandler<GetCamasMonitoreoQuery, List<CamaMonitoreoDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetCamasMonitoreoQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<CamaMonitoreoDto>> Handle(GetCamasMonitoreoQuery request, CancellationToken cancellationToken)
        {
            // 1. Obtener todas las camas y salas quirúrgicas activas en el sistema (excluyendo Almacén Principal)
            var camas = await _context.AreasClinicas
                .Include(a => a.Sede)
                .Where(a => a.Activo
                    && !a.EsSubAreaAlmacenPrincipal
                    && (a.Sede == null || !a.Sede.EsPrincipal))
                .ToListAsync(cancellationToken);

            // 2. Obtener todas las cuentas abiertas vinculadas a alguna cama (o retenidas)
            var cuentasAbiertas = await _context.CuentasServicios
                .Include(c => c.Paciente)
                .Include(c => c.Medico)
                .Include(c => c.Detalles)
                .AsSplitQuery()
                .Where(c => c.EstadoId == EstadoCuentaConstants.AbiertaId && (c.AreaClinicaId != null || c.CamaRetenidaId != null))
                .ToListAsync(cancellationToken);

            // 2.1 Obtener órdenes de cirugía activas (EnEspera o EnCirugia/EnProceso)
            var ordenesCirugiaActivas = _context.OrdenesCirugia != null
                ? await _context.OrdenesCirugia
                    .Include(o => o.Paciente)
                    .Include(o => o.Medico)
                    .AsSplitQuery()
                    .Where(o => o.Estado == EstadoCirugiaConstants.EnEspera ||
                                o.Estado == EstadoCirugiaConstants.EnCirugia ||
                                o.Estado == "EnProceso")
                    .ToListAsync(cancellationToken)
                : new List<OrdenCirugia>();

            var result = new List<CamaMonitoreoDto>();
            int currentVersion = GlobalStateVersion.Current;
            bool requiereGuardarReconciliacion = false;

            foreach (var cama in camas)
            {
                // Buscar si la cama está ocupada o retenida por una cuenta abierta
                var cuentaAsociada = cuentasAbiertas.FirstOrDefault(c => c.AreaClinicaId == cama.Id || c.CamaRetenidaId == cama.Id);

                // Buscar si es un quirófano ocupado por una orden de cirugía activa
                var ordenActiva = ordenesCirugiaActivas.FirstOrDefault(o => o.AreaClinicaId == cama.Id || 
                    (!string.IsNullOrWhiteSpace(o.SalaQuirofano) && (o.SalaQuirofano.Equals(cama.Nombre, StringComparison.OrdinalIgnoreCase) || o.SalaQuirofano.Equals(cama.Codigo, StringComparison.OrdinalIgnoreCase))));

                string estadoCama = "Disponible";
                if (cuentaAsociada != null)
                {
                    estadoCama = cuentaAsociada.CamaRetenidaId == cama.Id ? "RetencionQuirurgica" : "Ocupada";
                }
                else if (ordenActiva != null)
                {
                    estadoCama = "Ocupada";
                }
                else if (cama.Estado == EstadoUbicacion.RetencionQuirurgica)
                {
                    estadoCama = "RetencionQuirurgica";
                }
                else
                {
                    // Reconciliación defensiva de estado: Si no hay cuenta abierta ni orden activa ocupando la cama o quirófano, está disponible
                    if (cama.Estado == EstadoUbicacion.Ocupada)
                    {
                        cama.Liberar();
                        requiereGuardarReconciliacion = true;
                    }
                    estadoCama = "Disponible";
                }

                var dto = new CamaMonitoreoDto
                {
                    CamaId = cama.Id,
                    SedeId = cama.SedeId,
                    ClasificacionId = cama.ClasificacionId ?? SeedConstants.ClasificacionId_Cama,
                    Codigo = cama.Codigo,
                    Nombre = cama.Nombre,
                    SedeNombre = cama.Sede?.Nombre ?? "Sede General",
                    Estado = estadoCama,
                    EsAreaAdmision = cama.EsAreaAdmision,
                    VersionEstado = currentVersion
                };

                if (cuentaAsociada != null)
                {
                    dto.PacienteId = cuentaAsociada.PacienteId;
                    dto.PacienteNombre = cuentaAsociada.Paciente != null 
                        ? cuentaAsociada.Paciente.NombreCorto
                        : "Paciente Desconocido";
                    dto.PacienteCedula = cuentaAsociada.Paciente?.CedulaPasaporte;
                    dto.FechaIngreso = cuentaAsociada.FechaCarga;
                    dto.CuentaId = cuentaAsociada.Id;
                    dto.MedicoId = cuentaAsociada.MedicoId;
                    dto.MedicoNombre = cuentaAsociada.Medico?.Nombre;

                    // Calcular total respetando la regla All-Inclusive
                    dto.TotalFacturado = cuentaAsociada.Detalles.Sum(d => 
                        d.IncluidoEnTarifaBase ? 0.00m : ((d.Precio + d.Honorario) * d.Cantidad)
                    );

                    // Mapear cargos detallados
                    dto.DetallesCargos = cuentaAsociada.Detalles.Select(d => new CamaMonitoreoDetalleCargoDto
                    {
                        Descripcion = d.Descripcion,
                        Precio = d.Precio,
                        Honorario = d.Honorario,
                        Cantidad = d.Cantidad,
                        IncluidoEnTarifaBase = d.IncluidoEnTarifaBase,
                        Total = d.IncluidoEnTarifaBase ? 0.00m : ((d.Precio + d.Honorario) * d.Cantidad)
                    }).ToList();

                    // Cargar historial de triages asociados al paciente de forma global
                    var pacienteId = cuentaAsociada.PacienteId;
                    if (_context.TriagesEnfermeria != null)
                    {
                        var triages = await _context.TriagesEnfermeria
                            .Where(t => t.CuentaServicio.PacienteId == pacienteId)
                            .OrderByDescending(t => t.FechaRegistro)
                            .ToListAsync(cancellationToken);

                        var valoraciones = (_context.ValoracionesFisicas != null)
                            ? await _context.ValoracionesFisicas
                                .Where(v => v.CuentaServicio.PacienteId == pacienteId)
                                .ToListAsync(cancellationToken)
                            : new List<ValoracionFisica>();

                        dto.HistorialTriage = triages.Select(t => {
                            var valoracion = valoraciones.FirstOrDefault(v => v.CuentaServicioId == t.CuentaServicioId);
                            return new CamaMonitoreoTriageDto
                            {
                                FechaRegistro = t.FechaRegistro,
                                UsuarioRegistro = t.UsuarioRegistroId?.ToString() ?? "",
                                MotivoConsulta = t.MotivoConsulta,
                                TensionArterial = t.TensionArterial,
                                FrecuenciaCardiaca = t.FrecuenciaCardiaca,
                                FrecuenciaRespiratoria = t.FrecuenciaRespiratoria,
                                Temperatura = t.Temperatura,
                                SaturacionO2 = t.SaturacionO2,
                                GlasgowTotal = valoracion != null ? valoracion.GlasgowOcular + valoracion.GlasgowVerbal + valoracion.GlasgowMotor : 15
                            };
                        }).ToList();
                    }
                }
                else if (ordenActiva != null)
                {
                    dto.PacienteId = ordenActiva.PacienteId;
                    dto.PacienteNombre = ordenActiva.Paciente != null 
                        ? ordenActiva.Paciente.NombreCorto 
                        : "Paciente en Cirugía";
                    dto.PacienteCedula = ordenActiva.Paciente?.CedulaPasaporte;
                    dto.FechaIngreso = ordenActiva.FechaHoraProgramada;
                    dto.CuentaId = ordenActiva.CuentaServicioId;
                    dto.MedicoId = ordenActiva.MedicoId;
                    dto.MedicoNombre = ordenActiva.Medico?.Nombre;
                }

                result.Add(dto);
            }

            if (requiereGuardarReconciliacion)
            {
                await _context.SaveChangesAsync(cancellationToken);
            }

            return result;
        }
    }
}
