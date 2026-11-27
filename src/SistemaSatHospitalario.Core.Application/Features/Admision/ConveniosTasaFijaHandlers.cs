using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Features.Admision
{
    public class ConvenioTasaFijaConfigDto
    {
        public int ConvenioId { get; set; }
        public string ConvenioNombre { get; set; } = string.Empty;
        public string? Rtn { get; set; }
        public bool ActivoConvenio { get; set; }
        public bool UsaTasaFija { get; set; }
        public Guid? ConvenioTasaFijaId { get; set; }
        public decimal? TasaFijaBs { get; set; }
        public DateTime? FechaInicioVigencia { get; set; }
    }

    public class ConvenioTasaFijaBatchItemDto
    {
        public int ConvenioId { get; set; }
        public decimal TasaFijaBs { get; set; }
    }

    public class GetConveniosTasaFijaQuery : IRequest<List<ConvenioTasaFijaConfigDto>>
    {
    }

    public class GetConveniosTasaFijaQueryHandler : IRequestHandler<GetConveniosTasaFijaQuery, List<ConvenioTasaFijaConfigDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetConveniosTasaFijaQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<ConvenioTasaFijaConfigDto>> Handle(GetConveniosTasaFijaQuery request, CancellationToken cancellationToken)
        {
            var convenios = await _context.SegurosConvenios
                .AsNoTracking()
                .Where(c => c.Activo)
                .OrderBy(c => c.Nombre)
                .Select(c => new
                {
                    c.Id,
                    c.Nombre,
                    c.Rtn,
                    c.Activo
                })
                .ToListAsync(cancellationToken);

            var vigenciasActivas = _context.ConveniosTasasFijas != null
                ? await _context.ConveniosTasasFijas
                    .AsNoTracking()
                    .Where(t => t.Vigente)
                    .OrderByDescending(t => t.FechaInicioVigencia)
                    .ToListAsync(cancellationToken)
                : new List<ConvenioTasaFija>();

            var tasaPorConvenio = vigenciasActivas
                .GroupBy(t => t.ConvenioId)
                .ToDictionary(g => g.Key, g => g.First());

            return convenios
                .Select(c =>
                {
                    tasaPorConvenio.TryGetValue(c.Id, out var tasa);
                    return new ConvenioTasaFijaConfigDto
                    {
                        ConvenioId = c.Id,
                        ConvenioNombre = c.Nombre,
                        Rtn = c.Rtn,
                        ActivoConvenio = c.Activo,
                        UsaTasaFija = tasa != null,
                        ConvenioTasaFijaId = tasa?.Id,
                        TasaFijaBs = tasa?.TasaFijaBs,
                        FechaInicioVigencia = tasa?.FechaInicioVigencia
                    };
                })
                .OrderByDescending(x => x.UsaTasaFija)
                .ThenBy(x => x.ConvenioNombre)
                .ToList();
        }
    }

    public class SaveConveniosTasaFijaBatchCommand : IRequest<int>
    {
        public List<ConvenioTasaFijaBatchItemDto> Items { get; set; } = new();
        public Guid? UsuarioConfiguroId { get; set; }
    }

    public class SaveConveniosTasaFijaBatchCommandHandler : IRequestHandler<SaveConveniosTasaFijaBatchCommand, int>
    {
        private readonly IApplicationDbContext _context;

        public SaveConveniosTasaFijaBatchCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<int> Handle(SaveConveniosTasaFijaBatchCommand request, CancellationToken cancellationToken)
        {
            if (request.Items == null || request.Items.Count == 0)
            {
                throw new InvalidOperationException("Debe seleccionar al menos un convenio para configurar su tasa fija.");
            }

            var itemsUnicos = request.Items
                .GroupBy(i => i.ConvenioId)
                .Select(g => g.Last())
                .ToList();

            foreach (var item in itemsUnicos)
            {
                if (item.ConvenioId <= 0)
                {
                    throw new InvalidOperationException("Uno de los convenios seleccionados es inválido.");
                }

                if (item.TasaFijaBs <= 0)
                {
                    throw new InvalidOperationException("La tasa fija en Bs. debe ser mayor a cero para todos los convenios seleccionados.");
                }
            }

            var convenioIds = itemsUnicos.Select(i => i.ConvenioId).ToList();
            var conveniosExistentes = await _context.SegurosConvenios
                .AsNoTracking()
                .Where(c => convenioIds.Contains(c.Id))
                .Select(c => c.Id)
                .ToListAsync(cancellationToken);

            if (conveniosExistentes.Count != convenioIds.Count)
            {
                throw new InvalidOperationException("Alguno de los convenios seleccionados no existe en la base de datos.");
            }

            var vigenciasActuales = await _context.ConveniosTasasFijas
                .Where(t => convenioIds.Contains(t.ConvenioId) && t.Vigente)
                .ToListAsync(cancellationToken);

            var vigenciasPorConvenio = vigenciasActuales
                .GroupBy(t => t.ConvenioId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var vigenciaActivaPorConvenio = new Dictionary<int, Guid>();

            foreach (var item in itemsUnicos)
            {
                var tasaRedondeada = Math.Round(item.TasaFijaBs, 4);
                vigenciasPorConvenio.TryGetValue(item.ConvenioId, out var actuales);

                var coincidente = actuales?.FirstOrDefault(t => Math.Abs(t.TasaFijaBs - tasaRedondeada) < 0.0001m);
                if (coincidente != null)
                {
                    foreach (var otra in actuales!.Where(t => t.Id != coincidente.Id))
                    {
                        otra.CerrarVigencia();
                    }
                    vigenciaActivaPorConvenio[item.ConvenioId] = coincidente.Id;
                    continue;
                }

                if (actuales != null)
                {
                    foreach (var previa in actuales)
                    {
                        previa.CerrarVigencia();
                    }
                }

                var nueva = new ConvenioTasaFija(item.ConvenioId, tasaRedondeada, request.UsuarioConfiguroId);
                await _context.ConveniosTasasFijas.AddAsync(nueva, cancellationToken);
                vigenciaActivaPorConvenio[item.ConvenioId] = nueva.Id;
            }

            // Vincular cuentas pendientes/parciales que aún no tengan tasa fija asignada (inmutabilidad para las que ya tienen FK)
            if (_context.CuentasPorCobrar != null && _context.CuentasServicios != null)
            {
                var cuentasSinTasa = await _context.CuentasPorCobrar
                    .Join(
                        _context.CuentasServicios.AsNoTracking(),
                        ar => ar.CuentaServicioId,
                        cta => cta.Id,
                        (ar, cta) => new { Ar = ar, cta.ConvenioId })
                    .Where(x => x.ConvenioId.HasValue
                             && convenioIds.Contains(x.ConvenioId.Value)
                             && x.Ar.ConvenioTasaFijaId == null
                             && x.Ar.Estado != EstadoConstants.Cobrada)
                    .ToListAsync(cancellationToken);

                foreach (var row in cuentasSinTasa)
                {
                    if (row.ConvenioId.HasValue && vigenciaActivaPorConvenio.TryGetValue(row.ConvenioId.Value, out var tasaFijaId))
                    {
                        row.Ar.AsignarConvenioTasaFija(tasaFijaId);
                    }
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
            return itemsUnicos.Count;
        }
    }

    public class RemoveConvenioTasaFijaCommand : IRequest<bool>
    {
        public int ConvenioId { get; set; }
    }

    public class RemoveConvenioTasaFijaCommandHandler : IRequestHandler<RemoveConvenioTasaFijaCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public RemoveConvenioTasaFijaCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<bool> Handle(RemoveConvenioTasaFijaCommand request, CancellationToken cancellationToken)
        {
            if (request.ConvenioId <= 0)
            {
                return false;
            }

            var vigentes = await _context.ConveniosTasasFijas
                .Where(t => t.ConvenioId == request.ConvenioId && t.Vigente)
                .ToListAsync(cancellationToken);

            foreach (var v in vigentes)
            {
                v.CerrarVigencia();
            }

            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
