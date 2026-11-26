using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Core.Application.Queries.Admin
{
    public class GetDoctorHonorariumSummaryQuery : IRequest<List<DoctorHonorariumSummaryDto>>
    {
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public Guid? MedicoId { get; set; }
    }

    public class GetDoctorHonorariumSummaryQueryHandler : IRequestHandler<GetDoctorHonorariumSummaryQuery, List<DoctorHonorariumSummaryDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetDoctorHonorariumSummaryQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<DoctorHonorariumSummaryDto>> Handle(GetDoctorHonorariumSummaryQuery request, CancellationToken cancellationToken)
        {
            var start = request.StartDate.Date;
            var end = request.EndDate.Date.AddDays(1).AddTicks(-1);

            // ═══ Paso 1: Citas Médicas Atendidas (Emparejamiento 1-a-1 sin explosión cartesiana) ═══
            var citasQuery = from cita in _context.CitasMedicas.AsNoTracking()
                             join cs in _context.CuentasServicios.AsNoTracking() on cita.CuentaServicioId equals cs.Id
                             join pac in _context.PacientesAdmision.AsNoTracking() on cs.PacienteId equals pac.Id
                             join medico in _context.Medicos.AsNoTracking() on cita.MedicoId equals medico.Id
                             where cita.EstadoId == EstadoCitaConstants.AtendidaId
                                && cs.EstadoId != EstadoCuentaConstants.AnuladaId
                                && cita.HoraPautada >= start
                                && cita.HoraPautada <= end
                             select new CitaAtendidaRaw
                             {
                                 CitaId = cita.Id,
                                 CuentaServicioId = cita.CuentaServicioId,
                                 MedicoId = cita.MedicoId,
                                 MedicoHonorarioBase = medico.HonorarioBase,
                                 HoraPautada = cita.HoraPautada,
                                 PacienteNombre = pac.NombreCorto,
                                 PacienteCedula = pac.CedulaPasaporte
                             };

            if (request.MedicoId.HasValue)
            {
                var filterMedicoId = request.MedicoId.Value;
                citasQuery = citasQuery.Where(x => x.MedicoId == filterMedicoId);
            }

            var citasAtendidas = await citasQuery
                .OrderBy(x => x.HoraPautada)
                .ToListAsync(cancellationToken);

            var cuentaIdsCitas = citasAtendidas.Select(c => c.CuentaServicioId).Distinct().ToList();

            var detallesConsulta = cuentaIdsCitas.Count > 0 && _context.DetallesServicioCuenta != null
                ? await _context.DetallesServicioCuenta
                    .AsNoTracking()
                    .Where(d => cuentaIdsCitas.Contains(d.CuentaServicioId) && d.TipoServicioId == TipoServicioConstants.Medico)
                    .OrderBy(d => d.FechaCarga)
                    .Select(d => new DetalleConsultaRaw
                    {
                        Id = d.Id,
                        CuentaServicioId = d.CuentaServicioId,
                        Descripcion = d.Descripcion,
                        Precio = d.Precio,
                        Honorario = d.Honorario,
                        IncluidoEnTarifaBase = d.IncluidoEnTarifaBase,
                        MedicoResponsableId = d.MedicoResponsableId
                    })
                    .ToListAsync(cancellationToken)
                : new List<DetalleConsultaRaw>();

            var detallesPorCuenta = detallesConsulta
                .GroupBy(d => d.CuentaServicioId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var claimedDetailIds = new HashSet<Guid>();
            var matchedDetailsByCita = new Dictionary<Guid, DetalleConsultaRaw?>();

            // Primera pasada: coincidencia exacta por MedicoResponsableId == cita.MedicoId
            foreach (var cita in citasAtendidas)
            {
                if (detallesPorCuenta.TryGetValue(cita.CuentaServicioId, out var candidatos))
                {
                    var exactMatch = candidatos.FirstOrDefault(d =>
                        !claimedDetailIds.Contains(d.Id) && d.MedicoResponsableId == cita.MedicoId);
                    if (exactMatch != null)
                    {
                        claimedDetailIds.Add(exactMatch.Id);
                        matchedDetailsByCita[cita.CitaId] = exactMatch;
                    }
                }
            }

            // Segunda pasada: fallback a detalles de consulta sin médico asignado explícitamente
            foreach (var cita in citasAtendidas)
            {
                if (matchedDetailsByCita.ContainsKey(cita.CitaId))
                {
                    continue;
                }

                DetalleConsultaRaw? fallbackMatch = null;
                if (detallesPorCuenta.TryGetValue(cita.CuentaServicioId, out var candidatos))
                {
                    fallbackMatch = candidatos.FirstOrDefault(d =>
                        !claimedDetailIds.Contains(d.Id) && d.MedicoResponsableId == null);
                    if (fallbackMatch != null)
                    {
                        claimedDetailIds.Add(fallbackMatch.Id);
                    }
                }

                matchedDetailsByCita[cita.CitaId] = fallbackMatch;
            }

            var itemsConsolidados = new List<HonorarioItemConsolidated>();

            foreach (var cita in citasAtendidas)
            {
                var detail = matchedDetailsByCita.GetValueOrDefault(cita.CitaId);
                if (detail?.IncluidoEnTarifaBase == true)
                {
                    continue;
                }

                var honorario = ResolveHonorario(detail?.Honorario ?? 0m, cita.MedicoHonorarioBase, detail?.Precio ?? 0m);
                if (honorario <= 0)
                {
                    continue;
                }

                itemsConsolidados.Add(new HonorarioItemConsolidated
                {
                    DetalleId = detail?.Id ?? cita.CitaId,
                    MedicoId = cita.MedicoId,
                    Fecha = VenezuelaTimeHelper.ToVenezuelaTime(cita.HoraPautada),
                    PacienteNombre = cita.PacienteNombre,
                    PacienteCedula = cita.PacienteCedula,
                    Descripcion = detail?.Descripcion ?? "Consulta Médica",
                    Categoria = HonorarioConstants.CategoriaConsulta,
                    PrecioServicio = detail?.Precio ?? cita.MedicoHonorarioBase,
                    Cantidad = 1m,
                    MontoHonorario = honorario
                });
            }

            // ═══ Paso 2: Servicios Técnicos / Diagnósticos / Procedimientos Realizados ═══
            if (_context.DetallesServicioCuenta != null)
            {
                var serviciosQuery = from detail in _context.DetallesServicioCuenta.AsNoTracking()
                                     join cs in _context.CuentasServicios.AsNoTracking() on detail.CuentaServicioId equals cs.Id
                                     join pac in _context.PacientesAdmision.AsNoTracking() on cs.PacienteId equals pac.Id
                                     where detail.Realizado
                                        && cs.EstadoId != EstadoCuentaConstants.AnuladaId
                                        && !detail.IncluidoEnTarifaBase
                                        && detail.Honorario > 0
                                        && detail.MedicoResponsableId != null
                                        && detail.TipoServicioId != TipoServicioConstants.Medico
                                        && (detail.FechaRealizacion ?? detail.FechaCarga) >= start
                                        && (detail.FechaRealizacion ?? detail.FechaCarga) <= end
                                     select new ServicioTecnicoRaw
                                     {
                                         Id = detail.Id,
                                         MedicoId = detail.MedicoResponsableId!.Value,
                                         TipoServicioId = detail.TipoServicioId,
                                         Descripcion = detail.Descripcion,
                                         Precio = detail.Precio,
                                         Honorario = detail.Honorario,
                                         Cantidad = detail.Cantidad,
                                         Fecha = detail.FechaRealizacion ?? detail.FechaCarga,
                                         PacienteNombre = pac.NombreCorto,
                                         PacienteCedula = pac.CedulaPasaporte
                                     };

                if (request.MedicoId.HasValue)
                {
                    var filterMedicoId = request.MedicoId.Value;
                    serviciosQuery = serviciosQuery.Where(x => x.MedicoId == filterMedicoId);
                }

                var fromServicios = await serviciosQuery.ToListAsync(cancellationToken);
                foreach (var s in fromServicios)
                {
                    if (claimedDetailIds.Contains(s.Id))
                    {
                        continue;
                    }

                    var cantidad = s.Cantidad > 0 ? s.Cantidad : 1m;
                    itemsConsolidados.Add(new HonorarioItemConsolidated
                    {
                        DetalleId = s.Id,
                        MedicoId = s.MedicoId,
                        Fecha = VenezuelaTimeHelper.ToVenezuelaTime(s.Fecha),
                        PacienteNombre = s.PacienteNombre,
                        PacienteCedula = s.PacienteCedula,
                        Descripcion = s.Descripcion,
                        Categoria = ClasificarCategoriaServicio(s.TipoServicioId),
                        PrecioServicio = s.Precio,
                        Cantidad = cantidad,
                        MontoHonorario = s.Honorario
                    });
                }
            }

            if (itemsConsolidados.Count == 0)
            {
                return new List<DoctorHonorariumSummaryDto>();
            }

            // ═══ Paso 3: Nombres y Especialidades de Médicos ═══
            var medicoIds = itemsConsolidados.Select(x => x.MedicoId).Distinct().ToList();
            var medicos = await _context.Medicos
                .AsNoTracking()
                .Where(m => medicoIds.Contains(m.Id))
                .Select(m => new
                {
                    m.Id,
                    m.Nombre,
                    Especialidad = m.Especialidad != null ? m.Especialidad.Nombre : "Medicina General"
                })
                .ToDictionaryAsync(m => m.Id, cancellationToken);

            // ═══ Paso 4: Agrupación y Resultado ═══
            return itemsConsolidados
                .GroupBy(x => x.MedicoId)
                .Select(g => new DoctorHonorariumSummaryDto
                {
                    MedicoId = g.Key,
                    MedicoNombre = medicos.TryGetValue(g.Key, out var med) ? med.Nombre : "Médico Desconocido",
                    Especialidad = medicos.TryGetValue(g.Key, out var medEsp) ? medEsp.Especialidad : "Medicina General",
                    CantidadServicios = g.Count(),
                    TotalHonorarios = g.Sum(x => x.MontoHonorario * x.Cantidad),
                    Desglose = g.GroupBy(x => x.Categoria)
                        .Select(cg => new HonorarioDesgloseCategoriaDto
                        {
                            Categoria = cg.Key,
                            Cantidad = cg.Count(),
                            Total = cg.Sum(x => x.MontoHonorario * x.Cantidad)
                        })
                        .OrderBy(cg => cg.Categoria)
                        .ToList(),
                    Detalles = g.OrderBy(x => x.Fecha)
                        .Select(x => new HonorarioServicioDetalleDto
                        {
                            DetalleId = x.DetalleId,
                            Fecha = x.Fecha,
                            PacienteNombre = x.PacienteNombre,
                            PacienteCedula = x.PacienteCedula,
                            Descripcion = x.Descripcion,
                            Categoria = x.Categoria,
                            PrecioServicio = x.PrecioServicio,
                            Cantidad = x.Cantidad,
                            MontoHonorario = x.MontoHonorario * x.Cantidad
                        })
                        .ToList()
                })
                .OrderBy(m => m.MedicoNombre)
                .ToList();
        }

        private static decimal ResolveHonorario(decimal honorario, decimal baseHonorario, decimal precio)
        {
            if (honorario > 0) return honorario;
            if (baseHonorario > 0) return baseHonorario;
            return precio;
        }

        private static string ClasificarCategoriaServicio(int tipoServicioId)
        {
            return tipoServicioId switch
            {
                TipoServicioConstants.RX => HonorarioConstants.CategoriaRX,
                TipoServicioConstants.Tomo => "TOMOGRAFIA",
                TipoServicioConstants.Informe => HonorarioConstants.CategoriaInforme,
                _ => HonorarioConstants.CategoriaOtros
            };
        }

        private sealed class CitaAtendidaRaw
        {
            public Guid CitaId { get; init; }
            public Guid CuentaServicioId { get; init; }
            public Guid MedicoId { get; init; }
            public decimal MedicoHonorarioBase { get; init; }
            public DateTime HoraPautada { get; init; }
            public string PacienteNombre { get; init; } = string.Empty;
            public string PacienteCedula { get; init; } = string.Empty;
        }

        private sealed class DetalleConsultaRaw
        {
            public Guid Id { get; init; }
            public Guid CuentaServicioId { get; init; }
            public string Descripcion { get; init; } = string.Empty;
            public decimal Precio { get; init; }
            public decimal Honorario { get; init; }
            public bool IncluidoEnTarifaBase { get; init; }
            public Guid? MedicoResponsableId { get; init; }
        }

        private sealed class ServicioTecnicoRaw
        {
            public Guid Id { get; init; }
            public Guid MedicoId { get; init; }
            public int TipoServicioId { get; init; }
            public string Descripcion { get; init; } = string.Empty;
            public decimal Precio { get; init; }
            public decimal Honorario { get; init; }
            public decimal Cantidad { get; init; }
            public DateTime Fecha { get; init; }
            public string PacienteNombre { get; init; } = string.Empty;
            public string PacienteCedula { get; init; } = string.Empty;
        }

        private sealed class HonorarioItemConsolidated
        {
            public Guid DetalleId { get; init; }
            public Guid MedicoId { get; init; }
            public DateTime Fecha { get; init; }
            public string PacienteNombre { get; init; } = string.Empty;
            public string PacienteCedula { get; init; } = string.Empty;
            public string Descripcion { get; init; } = string.Empty;
            public string Categoria { get; init; } = string.Empty;
            public decimal PrecioServicio { get; init; }
            public decimal Cantidad { get; init; }
            public decimal MontoHonorario { get; init; }
        }
    }
}
