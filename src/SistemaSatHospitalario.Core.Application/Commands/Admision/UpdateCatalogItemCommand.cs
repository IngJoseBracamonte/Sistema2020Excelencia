using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Policies;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class DoctorHonorarioInputDto
    {
        public Guid MedicoId { get; set; }
        public decimal Honorario { get; set; }
    }

    public class ServicioInsumoRecetaInputDto
    {
        public Guid InsumoId { get; set; }
        public decimal Cantidad { get; set; }
        public string UnidadMedidaConsumo { get; set; } = string.Empty;
    }

    public class UpdateCatalogItemCommand : IRequest<bool>
    {
        public Guid Id { get; set; }
        public string Descripcion { get; set; }
        public string Codigo { get; set; }
        public decimal PrecioUsd { get; set; }
        public string Tipo { get; set; }
        public int? TipoServicioId { get; set; }
        public bool Activo { get; set; }
        public decimal HonorarioBase { get; set; }
        public string? HonorariumCategory { get; set; }
        public bool RequiereInventario { get; set; }
        public Guid? ServicioInformeId { get; set; }
        public bool EsServicioInforme { get; set; } = false;
        public bool MostrarEnCompromiso { get; set; }
        public List<string> SugerenciasIds { get; set; } = new List<string>();
        public List<DoctorHonorarioInputDto> HonorariosMedicos { get; set; } = new List<DoctorHonorarioInputDto>();
        public List<ServicioInsumoRecetaInputDto>? RecetaInsumos { get; set; }
    }

    public class UpdateCatalogItemCommandHandler : IRequestHandler<UpdateCatalogItemCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;

        public UpdateCatalogItemCommandHandler(IApplicationDbContext context, ICurrentUserService currentUserService)
        {
            _context = context;
            _currentUserService = currentUserService;
        }

        public async Task<bool> Handle(UpdateCatalogItemCommand request, CancellationToken cancellationToken)
        {
            var item = await _context.ServiciosClinicos
                .Include(s => s.Sugerencias)
                .FirstOrDefaultAsync(s => s.Id == request.Id, cancellationToken);
                
            if (item == null) return false;

            if (!string.IsNullOrWhiteSpace(request.Codigo))
            {
                var newCodigo = request.Codigo.Trim().ToUpperInvariant();
                if (await _context.ServiciosClinicos.AnyAsync(s => s.Codigo == newCodigo && s.Id != request.Id, cancellationToken))
                {
                    throw new InvalidOperationException($"Ya existe otro servicio clínico con el código '{newCodigo}'.");
                }
                item.Codigo = newCodigo;
            }

            var safeTipo = string.IsNullOrWhiteSpace(request.Tipo) ? item.TipoServicio : request.Tipo.Trim();
            item.Descripcion = request.Descripcion;
            item.PrecioBase = request.PrecioUsd;
            item.HonorarioBase = request.HonorarioBase;
            item.TipoServicio = safeTipo;
            item.Category = ServicioClinico.MapearTipoServicioACategoria(safeTipo);
            item.TipoServicioId = request.TipoServicioId ?? ServicioClinico.MapearTipoServicioAId(safeTipo);
            item.Activo = request.Activo;
            item.HonorariumCategory = request.HonorariumCategory;
            item.ServicioInformeId = request.ServicioInformeId;
            item.EsServicioInforme = request.EsServicioInforme || (request.TipoServicioId == TipoServicioConstants.Informe) || string.Equals(safeTipo, "INFORME", StringComparison.OrdinalIgnoreCase);
            item.MostrarEnCompromiso = request.MostrarEnCompromiso;

            if (request.TipoServicioId.HasValue)
            {
                if (item.TipoServicioId == TipoServicioConstants.RX) item.Category = ServiceCategoryConstants.Radiology;
                else if (item.TipoServicioId == TipoServicioConstants.Tomo) item.Category = ServiceCategoryConstants.Tomography;
                else if (item.TipoServicioId == TipoServicioConstants.Laboratorio) item.Category = ServiceCategoryConstants.Laboratory;
            }

            // Validar Invariantes de Dominio
            item.ValidarInvariantes();

            // Actualizar sugerencias
            if (item.Sugerencias != null && item.Sugerencias.Any())
            {
                _context.ServiciosSugerencias.RemoveRange(item.Sugerencias);
            }
            if (request.SugerenciasIds != null && request.SugerenciasIds.Any())
            {
                foreach (var sugeridoId in request.SugerenciasIds)
                {
                    if (Guid.TryParse(sugeridoId, out var parsedId))
                    {
                        var sugerencia = new ServicioSugerencia(item.Id, parsedId);
                        _context.ServiciosSugerencias.Add(sugerencia);
                    }
                }
            }

            // Actualizar honorarios específicos por médico
            var existingHonorarios = await _context.HonorariosMedicosServicios
                .Where(h => h.ServicioId == item.Id)
                .ToListAsync(cancellationToken);
            _context.HonorariosMedicosServicios.RemoveRange(existingHonorarios);

            if (request.HonorariosMedicos != null && request.HonorariosMedicos.Any())
            {
                foreach (var h in request.HonorariosMedicos)
                {
                    if (h.Honorario > 0)
                    {
                        var newHon = new HonorarioMedicoServicio(item.Id, h.MedicoId, h.Honorario, _currentUserService.UserId);
                        _context.HonorariosMedicosServicios.Add(newHon);
                    }
                }
            }

            // La BOM es la fuente explícita de consumo: nunca dejar el servicio desmarcado
            // cuando conserva o recibe componentes de inventario.
            var existingRecetas = await _context.ServiciosInsumoRecetas
                .Where(r => r.ServicioClinicoId == item.Id)
                .ToListAsync(cancellationToken);

            if (request.RecetaInsumos != null)
            {
                _context.ServiciosInsumoRecetas.RemoveRange(existingRecetas);

                foreach (var r in request.RecetaInsumos)
                {
                    var uom = UnidadMedidaConstants.ParseToEnum(r.UnidadMedidaConsumo);
                    var receta = new ServicioInsumoReceta(item.Id, r.InsumoId, r.Cantidad, uom);
                    _context.ServiciosInsumoRecetas.Add(receta);
                }
            }

            item.RequiereInventario = ServiceClassificationPolicy.RequiereDeduccionInventario(
                request.RequiereInventario,
                request.RecetaInsumos?.Count ?? existingRecetas.Count);

            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
