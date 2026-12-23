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
            _logger.LogInformation(
                "[CUENTA] Apertura de cuenta clínica para paciente {PacienteId} en área {AreaId}",
                request.PacienteId,
                request.AreaClinicaId);

            var paciente = await ObtenerPacienteAsync(request, cancellationToken);
            var tipoIngresoId = TipoIngresoConstants.FromLegacyString(request.TipoIngreso);
            var cuentaExistente = await ObtenerCuentaAbiertaAsync(paciente.Id, tipoIngresoId, cancellationToken);

            if (cuentaExistente != null)
            {
                await CompletarResponsableCuentaExistenteAsync(cuentaExistente, request, cancellationToken);
                return cuentaExistente.Id;
            }

            await _areaClinicaValidationService.ValidateAreaClinicaExistsOrThrowAsync(
                request.AreaClinicaId,
                cancellationToken);

            var nuevaCuenta = new CuentaServicios(
                paciente.Id,
                request.TipoIngreso,
                request.ConvenioId,
                request.AreaClinicaId,
                null,
                request.MedicoId,
                _currentUserService.UserId);

            var cama = await CargarYMarcarAreaClinicaAsync(request.AreaClinicaId, cancellationToken);
            await AgregarCargoInicialIngresoAsync(nuevaCuenta, request, cama, cancellationToken);
            RegistrarResponsable(nuevaCuenta, request);

            await _context.CuentasServicios.AddAsync(nuevaCuenta, cancellationToken);
            await SincronizarCuentaPorCobrarAsync(nuevaCuenta, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);

            return nuevaCuenta.Id;
        }

        private async Task<PacienteAdmision> ObtenerPacienteAsync(
            AbrirCuentaClinicaCommand request,
            CancellationToken cancellationToken)
        {
            var pacienteSearchId = !string.IsNullOrWhiteSpace(request.RawPacienteId)
                ? request.RawPacienteId.Trim()
                : request.PacienteId.ToString();

            var paciente = await _context.PacientesAdmision
                .FirstOrDefaultAsync(p => p.Id == request.PacienteId, cancellationToken);

            if (paciente == null && int.TryParse(pacienteSearchId, out var legacyId))
            {
                paciente = await _context.PacientesAdmision
                    .FirstOrDefaultAsync(p => p.IdPacienteLegacy == legacyId, cancellationToken);
            }

            return paciente ?? throw new InvalidOperationException(
                $"El paciente con ID {pacienteSearchId} no existe.");
        }

        private async Task<CuentaServicios?> ObtenerCuentaAbiertaAsync(
            Guid pacienteId,
            int tipoIngresoId,
            CancellationToken cancellationToken)
        {
            return await _context.CuentasServicios
                .Include(c => c.ResponsableIngreso)
                .FirstOrDefaultAsync(
                    c => c.PacienteId == pacienteId
                        && c.EstadoId == EstadoCuentaConstants.AbiertaId
                        && c.TipoIngresoId == tipoIngresoId,
                    cancellationToken);
        }

        private async Task CompletarResponsableCuentaExistenteAsync(
            CuentaServicios cuenta,
            AbrirCuentaClinicaCommand request,
            CancellationToken cancellationToken)
        {
            if (cuenta.ResponsableIngreso != null || !TieneDatosResponsable(request))
            {
                return;
            }

            RegistrarResponsable(cuenta, request);
            await _context.SaveChangesAsync(cancellationToken);
        }

        private async Task<AreaClinica?> CargarYMarcarAreaClinicaAsync(
            Guid? areaClinicaId,
            CancellationToken cancellationToken)
        {
            if (!areaClinicaId.HasValue)
            {
                return null;
            }

            var areaClinica = await _context.AreasClinicas
                .Include(a => a.ServicioTarifaBase)
                .FirstOrDefaultAsync(a => a.Id == areaClinicaId.Value, cancellationToken);

            areaClinica?.MarcarComoOcupada();
            return areaClinica;
        }

        private async Task AgregarCargoInicialIngresoAsync(
            CuentaServicios cuenta,
            AbrirCuentaClinicaCommand request,
            AreaClinica? cama,
            CancellationToken cancellationToken)
        {
            if (!EsIngresoClinico(request.TipoIngreso))
            {
                return;
            }

            var servicio = cama?.ServicioTarifaBase;
            var esEmergencia = request.TipoIngreso.Equals("Emergencia", StringComparison.OrdinalIgnoreCase);
            var precioIngreso = await ResolverPrecioIngresoAsync(
                request,
                cama,
                servicio,
                esEmergencia,
                cancellationToken);

            var descripcionCargo = $"Ingreso - {request.TipoIngreso}"
                + (cama != null ? $" ({cama.Nombre})" : "");

            cuenta.AgregarServicio(
                servicio?.Id ?? Guid.Empty,
                descripcionCargo,
                new ServicioItemPrecios(precioIngreso, 0m, 1m),
                new DetalleServicioConfig(
                    UsuarioCargaId: _currentUserService.UserId,
                    LegacyMappingId: servicio?.LegacyMappingId,
                    AreaClinicaId: cama?.Id,
                    TipoServicioTexto: "Servicio"));
        }

        private async Task<decimal> ResolverPrecioIngresoAsync(
            AbrirCuentaClinicaCommand request,
            AreaClinica? cama,
            ServicioClinico? servicio,
            bool esEmergencia,
            CancellationToken cancellationToken)
        {
            if (esEmergencia || servicio == null)
            {
                return 0m;
            }

            var precioIngreso = servicio.PrecioBase;
            if (!request.ConvenioId.HasValue)
            {
                return precioIngreso;
            }

            var precioConvenio = await _context.PreciosServicioConvenio
                .FirstOrDefaultAsync(
                    p => p.SeguroConvenioId == request.ConvenioId.Value
                        && p.ServicioClinicoId == cama!.ServicioTarifaBaseId!.Value,
                    cancellationToken);

            return precioConvenio?.PrecioDiferencial ?? precioIngreso;
        }

        private async Task SincronizarCuentaPorCobrarAsync(
            CuentaServicios cuenta,
            CancellationToken cancellationToken)
        {
            var totalInicial = cuenta.CalcularTotal();
            if (_context.CuentasPorCobrar == null || totalInicial <= 0.005m)
            {
                return;
            }

            var cuentaPorCobrarExistente = await _context.CuentasPorCobrar
                .FirstOrDefaultAsync(a => a.CuentaServicioId == cuenta.Id, cancellationToken);

            if (cuentaPorCobrarExistente != null)
            {
                return;
            }

            var convenioTasaFijaId = await ConvenioTasaFijaHelper.ResolverIdVigenteAsync(
                _context,
                cuenta.ConvenioId,
                cancellationToken);

            _context.CuentasPorCobrar.Add(new CuentaPorCobrar(
                cuenta.Id,
                cuenta.PacienteId,
                totalInicial,
                0m,
                convenioTasaFijaId));
        }

        private static bool EsIngresoClinico(string? tipoIngreso)
        {
            return !string.IsNullOrEmpty(tipoIngreso)
                && (tipoIngreso.Equals("Emergencia", StringComparison.OrdinalIgnoreCase)
                    || tipoIngreso.Equals("Hospitalizacion", StringComparison.OrdinalIgnoreCase)
                    || tipoIngreso.Equals("Hospitalización", StringComparison.OrdinalIgnoreCase)
                    || tipoIngreso.Equals("UCI", StringComparison.OrdinalIgnoreCase));
        }

        private static bool TieneDatosResponsable(AbrirCuentaClinicaCommand request)
        {
            var responsable = request.Responsable;
            return responsable != null
                && !string.IsNullOrWhiteSpace(responsable.NombresApellidos)
                && !string.IsNullOrWhiteSpace(responsable.TelefonoPrincipal);
        }

        private static void RegistrarResponsable(
            CuentaServicios cuenta,
            AbrirCuentaClinicaCommand request)
        {
            if (!TieneDatosResponsable(request))
            {
                return;
            }

            var responsable = request.Responsable!;
            cuenta.RegistrarResponsableIngreso(
                responsable.NombresApellidos,
                !string.IsNullOrWhiteSpace(responsable.CedulaPasaporte)
                    ? responsable.CedulaPasaporte
                    : "S/C",
                !string.IsNullOrWhiteSpace(responsable.Parentesco)
                    ? responsable.Parentesco
                    : "Familiar",
                responsable.TelefonoPrincipal,
                responsable.TelefonoSecundario,
                responsable.DireccionHabitacion,
                responsable.EsGaranteFinanciero,
                responsable.EsContactoEmergencia);
        }
    }
}