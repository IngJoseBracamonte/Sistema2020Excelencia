using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Policies;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class CreateCatalogItemCommand : IRequest<Guid>
    {
        public string Descripcion { get; set; }
        public string Codigo { get; set; }
        public decimal PrecioUsd { get; set; }
        public string Tipo { get; set; } // LABORATORIO, RX, CONSULTA, INFORME, etc.
        public int? TipoServicioId { get; set; }
        public bool Activo { get; set; } = true;
        public decimal HonorarioBase { get; set; }
        public string? HonorariumCategory { get; set; }
        public bool RequiereInventario { get; set; } = false;
        public Guid? ServicioInformeId { get; set; }
        public bool EsServicioInforme { get; set; } = false;
        public bool MostrarEnCompromiso { get; set; } = false;
        public List<string> SugerenciasIds { get; set; } = new List<string>();
        public List<DoctorHonorarioInputDto> HonorariosMedicos { get; set; } = new List<DoctorHonorarioInputDto>();
        public List<DoctorHonorarioInputDto> HonorariosEspecificos { get; set; } = new List<DoctorHonorarioInputDto>();
        public List<ServicioInsumoRecetaInputDto> RecetaInsumos { get; set; } = new List<ServicioInsumoRecetaInputDto>();
        public List<ServicioInsumoRecetaInputDto> Receta { get; set; } = new List<ServicioInsumoRecetaInputDto>();
    }

    public class CreateCatalogItemCommandHandler : IRequestHandler<CreateCatalogItemCommand, Guid>
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;

        public CreateCatalogItemCommandHandler(IApplicationDbContext context,ICurrentUserService currentUserService)
        {
            _context = context;
            _currentUserService = currentUserService;
        }

        public async Task<Guid> Handle(CreateCatalogItemCommand request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.Codigo))
            {
                var tipoNorm = (request.Tipo ?? string.Empty).Trim().ToUpperInvariant();
                var prefix = tipoNorm switch
                {
                    "CIRUGIA" or "QUIRURGICO" or "PABELLON" => "CIR",
                    "CONSULTA" or "CITAS" or "MEDICO" or "MEDICA" => "CONS",
                    "LABORATORIO" or "LAB" or "EXAMEN" or "PERFIL" => "LAB",
                    "TOMOGRAFIA" or "TOMO" => "TOMO",
                    "RX" or "RAYOSX" or "RAYOS X" => "RX",
                    "MEDICAMENTO" or "MEDICINA" => "MED",
                    "PROCEDIMIENTO" or "PROCEDIMIENTOS" or "CURACION" => "PROC",
                    "HOSPITALARIO" or "HOSPITALIZACION" or "UCI" or "EMERGENCIA" => "HOSP",
                    "INFORME" => "INF",
                    _ => "SRV"
                };

                var count = await _context.ServiciosClinicos
                    .CountAsync(s => s.Codigo.StartsWith(prefix + "-"), cancellationToken);
                
                var candidate = $"{prefix}-{(count + 1):D4}";
                while (await _context.ServiciosClinicos.AnyAsync(s => s.Codigo == candidate, cancellationToken))
                {
                    count++;
                    candidate = $"{prefix}-{(count + 1):D4}";
                }
                request.Codigo = candidate;
            }
            else
            {
                request.Codigo = request.Codigo.Trim().ToUpperInvariant();
                if (await _context.ServiciosClinicos.AnyAsync(s => s.Codigo == request.Codigo, cancellationToken))
                {
                    throw new InvalidOperationException($"Ya existe un servicio clínico con el código '{request.Codigo}'. Por favor ingrese un código diferente.");
                }
            }

            var safeTipo = string.IsNullOrWhiteSpace(request.Tipo) ? "SERVICIO" : request.Tipo.Trim();
            var item = new ServicioClinico(request.Codigo, request.Descripcion, request.PrecioUsd, safeTipo)
            {
                Activo = request.Activo,
                HonorarioBase = request.HonorarioBase,
                HonorariumCategory = request.HonorariumCategory,
                RequiereInventario = ServiceClassificationPolicy.RequiereDeduccionInventario(
                    request.RequiereInventario,
                    request.RecetaInsumos?.Count ?? request.Receta?.Count ?? 0),
                ServicioInformeId = request.ServicioInformeId,
                EsServicioInforme = request.EsServicioInforme || (request.TipoServicioId == TipoServicioConstants.Informe) || string.Equals(safeTipo, "INFORME", StringComparison.OrdinalIgnoreCase),
                MostrarEnCompromiso = request.MostrarEnCompromiso
            };

            if (request.TipoServicioId.HasValue)
            {
                item.TipoServicioId = request.TipoServicioId.Value;
            }

            // Validar Invariantes de Dominio (precios no negativos)
            item.ValidarInvariantes();

            await _context.ServiciosClinicos.AddAsync(item, cancellationToken);
            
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

            // Guardar honorarios específicos por médico
            var honorarios = (request.HonorariosMedicos != null && request.HonorariosMedicos.Any()) ? request.HonorariosMedicos : request.HonorariosEspecificos;
            if (honorarios != null && honorarios.Any())
            {
                foreach (var h in honorarios)
                {
                    if (h.Honorario > 0)
                    {
                        var newHon = new HonorarioMedicoServicio(item.Id, h.MedicoId, h.Honorario, _currentUserService.UserId);
                        _context.HonorariosMedicosServicios.Add(newHon);
                    }
                }
            }

            // Guardar receta BOM de insumos. La existencia de componentes implica consumo de inventario.
            var recetaItems = (request.RecetaInsumos != null && request.RecetaInsumos.Any()) ? request.RecetaInsumos : request.Receta;
            if (recetaItems != null && recetaItems.Any())
            {
                item.RequiereInventario = ServiceClassificationPolicy.RequiereDeduccionInventario(request.RequiereInventario, recetaItems.Count);
                foreach (var r in recetaItems)
                {
                    var uom = UnidadMedidaConstants.ParseToEnum(r.UnidadMedidaConsumo);
                    var receta = new ServicioInsumoReceta(item.Id, r.InsumoId, r.Cantidad, uom);
                    _context.ServiciosInsumoRecetas.Add(receta);
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            return item.Id;
        }
    }
}
