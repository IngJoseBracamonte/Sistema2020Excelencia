using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class AbrirCuentaClinicaCommandHandler : IRequestHandler<AbrirCuentaClinicaCommand, Guid>
    {
        private readonly IApplicationDbContext _context;
        private readonly ILogger<AbrirCuentaClinicaCommandHandler> _logger;
        private readonly ICurrentUserService _currentUserService;
        private readonly IAreaClinicaValidationService _areaClinicaValidationService;

        public AbrirCuentaClinicaCommandHandler(
            IApplicationDbContext context, 
            ILogger<AbrirCuentaClinicaCommandHandler> logger, 
            ICurrentUserService currentUserService,
            IAreaClinicaValidationService areaClinicaValidationService)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _currentUserService = currentUserService;
            _areaClinicaValidationService = areaClinicaValidationService ?? throw new ArgumentNullException(nameof(areaClinicaValidationService));
        }

        public async Task<Guid> Handle(AbrirCuentaClinicaCommand request, CancellationToken cancellationToken)
        {
            _logger.LogInformation("[CUENTA] Apertura de cuenta clínica para paciente {PacienteId} en área {AreaId}", request.PacienteId, request.AreaClinicaId);

            // 1. Validar que el paciente existe por GUID o por ID Legacy
            var pacSearchStr = !string.IsNullOrWhiteSpace(request.RawPacienteId) ? request.RawPacienteId.Trim() : request.PacienteId.ToString();

            var paciente = await _context.PacientesAdmision
                .FirstOrDefaultAsync(p => p.Id == request.PacienteId, cancellationToken);

            if (paciente == null && int.TryParse(pacSearchStr, out var legacyId))
            {
                paciente = await _context.PacientesAdmision
                    .FirstOrDefaultAsync(p => p.IdPacienteLegacy == legacyId, cancellationToken);
            }

            if (paciente == null)
            {
                throw new InvalidOperationException($"El paciente con ID {pacSearchStr} no existe.");
            }

      

            // 3. Buscar si ya tiene una cuenta abierta de ese tipo de ingreso
            var tipoIngresoIdTarget = TipoIngresoConstants.FromLegacyString(request.TipoIngreso);
            var cuentaExistente = await _context.CuentasServicios
                .Include(c => c.ResponsableIngreso)
                .FirstOrDefaultAsync(c => c.PacienteId == paciente.Id && 
                                           c.EstadoId == EstadoCuentaConstants.AbiertaId && 
                                           c.TipoIngresoId == tipoIngresoIdTarget, cancellationToken);

            if (cuentaExistente != null)
            {
                if (request.Responsable != null && 
                    !string.IsNullOrWhiteSpace(request.Responsable.NombresApellidos) &&
                    !string.IsNullOrWhiteSpace(request.Responsable.TelefonoPrincipal))
                {
                    if (cuentaExistente.ResponsableIngreso == null)
                    {
                        cuentaExistente.RegistrarResponsableIngreso(
                            request.Responsable.NombresApellidos,
                            !string.IsNullOrWhiteSpace(request.Responsable.CedulaPasaporte) ? request.Responsable.CedulaPasaporte : "S/C",
                            !string.IsNullOrWhiteSpace(request.Responsable.Parentesco) ? request.Responsable.Parentesco : "Familiar",
                            request.Responsable.TelefonoPrincipal,
                            request.Responsable.TelefonoSecundario,
                            request.Responsable.DireccionHabitacion,
                            request.Responsable.EsGaranteFinanciero,
                            request.Responsable.EsContactoEmergencia
                        );
                        await _context.SaveChangesAsync(cancellationToken);
                    }
                }
                return cuentaExistente.Id; // Retornar la cuenta existente para evitar duplicaciones
            }

            // 4. Validar que el AreaClinicaId existe en la base de datos
            await _areaClinicaValidationService.ValidateAreaClinicaExistsOrThrowAsync(request.AreaClinicaId, cancellationToken);

            // 5. Crear nueva cuenta clínica
            var nuevaCuenta = new CuentaServicios(
                paciente.Id,
                request.TipoIngreso,
                request.ConvenioId,
                request.AreaClinicaId,
                null,
                request.MedicoId,
                _currentUserService.UserId
            );

            // 6. Marcar la cama física como ocupada si fue especificada
            AreaClinica? cama = null;
            if (request.AreaClinicaId.HasValue)
            {
                cama = await _context.AreasClinicas
                    .Include(a => a.ServicioTarifaBase)
                    .FirstOrDefaultAsync(a => a.Id == request.AreaClinicaId.Value, cancellationToken);
                if (cama != null)
                {
                    cama.MarcarComoOcupada();
                }
            }

            // 6. Generar ítem de cargo inicial por Ingreso (Emergencia $0.00, Hospitalización / UCI según tarifa base)
            bool esIngresoClinico = !string.IsNullOrEmpty(request.TipoIngreso) &&
                (request.TipoIngreso.Equals("Emergencia", StringComparison.OrdinalIgnoreCase) ||
                 request.TipoIngreso.Equals("Hospitalizacion", StringComparison.OrdinalIgnoreCase) ||
                 request.TipoIngreso.Equals("Hospitalización", StringComparison.OrdinalIgnoreCase) ||
                 request.TipoIngreso.Equals("UCI", StringComparison.OrdinalIgnoreCase));

            if (esIngresoClinico)
            {
                bool esEmergencia = request.TipoIngreso.Equals("Emergencia", StringComparison.OrdinalIgnoreCase);
                decimal precioIngreso = 0.00m;
                Guid servicioId = Guid.Empty;
                string? legacyMappingId = null;

                if (!esEmergencia && cama?.ServicioTarifaBase != null)
                {
                    precioIngreso = cama.ServicioTarifaBase.PrecioBase;
                    servicioId = cama.ServicioTarifaBase.Id;
                    legacyMappingId = cama.ServicioTarifaBase.LegacyMappingId;

                    if (request.ConvenioId.HasValue)
                    {
                        var priceConv = await _context.PreciosServicioConvenio
                            .FirstOrDefaultAsync(p => p.SeguroConvenioId == request.ConvenioId.Value 
                                                      && p.ServicioClinicoId == cama.ServicioTarifaBaseId.Value, cancellationToken);
                        if (priceConv != null)
                        {
                            precioIngreso = priceConv.PrecioDiferencial;
                        }
                    }
                }
                else if (cama?.ServicioTarifaBase != null)
                {
                    servicioId = cama.ServicioTarifaBase.Id;
                    legacyMappingId = cama.ServicioTarifaBase.LegacyMappingId;
                }

                string descripcionCargo = $"Ingreso - {request.TipoIngreso}" + (cama != null ? $" ({cama.Nombre})" : "");

                nuevaCuenta.AgregarServicio(
                    servicioId,
                    descripcionCargo,
                    new ServicioItemPrecios(precioIngreso, 0m, 1m),
                    new DetalleServicioConfig(
                        UsuarioCargaId: _currentUserService.UserId,
                        LegacyMappingId: legacyMappingId,
                        AreaClinicaId: cama?.Id,
                        TipoServicioTexto: "Servicio"
                    )
                );
            }

            // 7. Si se proporcionaron datos de responsable/acompañante, vincularlos a la cuenta
            if (request.Responsable != null && 
                !string.IsNullOrWhiteSpace(request.Responsable.NombresApellidos) &&
                !string.IsNullOrWhiteSpace(request.Responsable.TelefonoPrincipal))
            {
                nuevaCuenta.RegistrarResponsableIngreso(
                    request.Responsable.NombresApellidos,
                    !string.IsNullOrWhiteSpace(request.Responsable.CedulaPasaporte) ? request.Responsable.CedulaPasaporte : "S/C",
                    !string.IsNullOrWhiteSpace(request.Responsable.Parentesco) ? request.Responsable.Parentesco : "Familiar",
                    request.Responsable.TelefonoPrincipal,
                    request.Responsable.TelefonoSecundario,
                    request.Responsable.DireccionHabitacion,
                    request.Responsable.EsGaranteFinanciero,
                    request.Responsable.EsContactoEmergencia
                );
            }

            await _context.CuentasServicios.AddAsync(nuevaCuenta, cancellationToken);

            // Sincronización inmediata en CuentasPorCobrar si la cuenta nace con saldo (> 0.005 USD)
            var totalInicial = nuevaCuenta.CalcularTotal();
            if (_context.CuentasPorCobrar != null && totalInicial > 0.005m)
            {
                var arExistente = await _context.CuentasPorCobrar
                    .FirstOrDefaultAsync(a => a.CuentaServicioId == nuevaCuenta.Id, cancellationToken);
                if (arExistente == null)
                {
                    var convenioTasaFijaId = await ConvenioTasaFijaHelper.ResolverIdVigenteAsync(_context, nuevaCuenta.ConvenioId, cancellationToken);
                    var nuevaAr = new CuentaPorCobrar(nuevaCuenta.Id, nuevaCuenta.PacienteId, totalInicial, 0m, convenioTasaFijaId);
                    _context.CuentasPorCobrar.Add(nuevaAr);
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            return nuevaCuenta.Id;
        }
    }
}
