using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using Microsoft.EntityFrameworkCore;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class DetallesPagoDto
    {
        public string MetodoPago { get; set; } = string.Empty;
        public string ReferenciaBancaria { get; set; } = string.Empty;
        public decimal MontoAbonadoMoneda { get; set; }
        public decimal EquivalenteAbonadoBase { get; set; }
    }

    public class RegistrarReciboFacturaCommand : IRequest<Guid>
    {
        public Guid CuentaServicioId { get; set; }
        public string CajeroUserId { get; set; } = string.Empty;
        public decimal TasaCambioDia { get; set; }
        public List<DetallesPagoDto> PagosMultidivisa { get; set; } = new();
        public string? IdempotencyKey { get; set; }
    }

    public class RegistrarReciboFacturaCommandHandler : IRequestHandler<RegistrarReciboFacturaCommand, Guid>
    {
        private readonly ICajaAdministrativaRepository _cajaRepository;
        private readonly IBillingRepository _billingRepository;
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;
        private readonly ICajaTurnoResolverService? _turnoResolver;

        public RegistrarReciboFacturaCommandHandler(
            ICajaAdministrativaRepository cajaRepository,
            IBillingRepository billingRepository,
            IApplicationDbContext context,
            ICurrentUserService currentUserService,
            ICajaTurnoResolverService? turnoResolver = null)
        {
            _cajaRepository = cajaRepository;
            _billingRepository = billingRepository;
            _context = context;
            _currentUserService = currentUserService;
            _turnoResolver = turnoResolver;
        }

        public async Task<Guid> Handle(RegistrarReciboFacturaCommand request, CancellationToken cancellationToken)
        {
            // 1. Resolver turno del usuario autenticado; no usar una caja global de otro cajero.
            CajaDiaria? cajaAbierta;
            if (_turnoResolver != null)
            {
                if (!_currentUserService.UserId.HasValue || _currentUserService.UserId.Value == Guid.Empty)
                    throw new UnauthorizedAccessException("Se requiere un usuario autenticado para registrar el pago en su turno de caja.");

                cajaAbierta = await _turnoResolver.ObtenerOCrearTurnoVigenteAsync(
                    _currentUserService.UserId.Value,
                    _currentUserService.UserName ?? request.CajeroUserId,
                    null,
                    cancellationToken);
            }
            else if (_currentUserService.UserId.HasValue)
            {
                cajaAbierta = await _cajaRepository.ObtenerCajaAbiertaPorUsuarioAsync(
                    _currentUserService.UserId.Value.ToString(), cancellationToken);
            }
            else
            {
                // Compatibilidad para pruebas heredadas; la API en producción registra el resolver.
                cajaAbierta = await _cajaRepository.ObtenerCajaAbiertaNoTrackingAsync(cancellationToken);
            }

            if (cajaAbierta == null)
                throw new InvalidOperationException("No se pudo resolver un turno de caja para el usuario que registra el pago.");
            
            // 2. Obtener Cuenta de Servicios
            var cuenta = await _billingRepository.ObtenerCuentaPorIdAsync(request.CuentaServicioId, cancellationToken);
            if (cuenta == null) throw new InvalidOperationException("La cuenta de servicio referenciada no existe.");
            if (cuenta.EstadoId != EstadoCuentaConstants.AbiertaId) throw new InvalidOperationException("La cuenta ya ha sido procesada.");

            // 3. Crear Recibo (V11.2 Change Support / Vuelto)
            var metodosPagoCatalog = await _context.CatalogoMetodosPago
                .Where(m => m.Activo)
                .ToListAsync(cancellationToken);

            decimal totalCuenta = cuenta.CalcularTotal();
            decimal totalPagado = 0;

            var listaPagosValidados = new List<(DetallesPagoDto Pago, CatalogoMetodoPago MetodoPago, decimal Equivalente, decimal Tasa)>();

            foreach (var p in request.PagosMultidivisa)
            {
                var metodoPagoEntidad = metodosPagoCatalog.FirstOrDefault(m => m.Valor == p.MetodoPago || m.Nombre == p.MetodoPago);
                if (metodoPagoEntidad == null)
                {
                    throw new InvalidOperationException($"El método de pago '{p.MetodoPago}' no está activo o no existe.");
                }

                decimal equivalenteBase = p.EquivalenteAbonadoBase;
                decimal tasaAplicada = 1m;

                if (metodoPagoEntidad.GrupoMoneda == 1)
                {
                    tasaAplicada = 1m;
                    equivalenteBase = p.MontoAbonadoMoneda;
                }
                else if (metodoPagoEntidad.GrupoMoneda == 2)
                {
                    tasaAplicada = request.TasaCambioDia;
                    if (tasaAplicada <= 0) throw new InvalidOperationException("La tasa de cambio del día debe ser mayor a cero para pagos en Bolívares.");
                    equivalenteBase = Math.Round(p.MontoAbonadoMoneda / tasaAplicada, 2);
                }

                totalPagado += equivalenteBase;
                listaPagosValidados.Add((p, metodoPagoEntidad, equivalenteBase, tasaAplicada));
            }

            decimal montoVueltoUSD = Math.Max(0, totalPagado - totalCuenta);

            var numeroComprobante = await GenerarSiguienteNumeroComprobanteAsync(cancellationToken);
            var montosRecibo = new ReciboFacturaMontos(request.TasaCambioDia, totalCuenta, montoVueltoUSD);
            var recibo = new ReciboFactura(request.CuentaServicioId, cuenta.PacienteId, cajaAbierta.Id, montosRecibo, EstadoConstants.Borrador, numeroComprobante);

            foreach (var item in listaPagosValidados)
            {
                recibo.AgregarDetallePago(item.MetodoPago.Valor, item.MetodoPago.Id, item.Pago.ReferenciaBancaria, item.Pago.MontoAbonadoMoneda, item.Equivalente, item.Tasa, _currentUserService.UserId);
            }

            // 4. Validar montos y cierre condicional (V11.5 Senior Pattern)
            // decimal totalPagado = recibo.ObtenerTotalPagadoBase(); // Ya disponible arriba
            // decimal totalCuenta = cuenta.CalcularTotal(); // Ya calculado arriba

            var totalPagadoPrevio = await _context.RecibosFactura
                .AsNoTracking()
                .Where(r => r.CuentaServicioId == cuenta.Id && (r.EstadoFiscalNav == null || r.EstadoFiscalNav.Nombre != EstadoConstants.Anulada))
                .SelectMany(r => r.DetallesPago)
                .SumAsync(dp => (decimal?)dp.EquivalenteAbonadoBase, cancellationToken) ?? 0m;

            decimal totalPagadoAcumulado = totalPagadoPrevio + totalPagado;
            bool esCuentaClinicaEstancia = cuenta.TipoIngresoId == TipoIngresoConstants.EmergenciaId ||
                                           cuenta.TipoIngresoId == TipoIngresoConstants.HospitalizacionId ||
                                           cuenta.TipoIngresoId == TipoIngresoConstants.UciId ||
                                           cuenta.AreaClinicaId.HasValue;

            if (totalPagadoAcumulado >= (totalCuenta - 0.005m))
            {
                // Pago total o excedente: solo cierra automáticamente cuentas ambulatorias;
                // Emergencia / Hospitalización / UCI requieren cierre explícito de egreso.
                if (!esCuentaClinicaEstancia)
                {
                    cuenta.Facturar();
                }
                var arExistente = await _context.CuentasPorCobrar
                    .FirstOrDefaultAsync(c => c.CuentaServicioId == cuenta.Id, cancellationToken);
                if (arExistente != null)
                {
                    arExistente.SincronizarMontos(totalCuenta, totalPagadoAcumulado);
                }
            }
            else
            {
                // Pago parcial: Generar o Actualizar Deuda (Cuentas por Cobrar)
                var arExistente = await _context.CuentasPorCobrar
                    .FirstOrDefaultAsync(c => c.CuentaServicioId == cuenta.Id, cancellationToken);

                if (arExistente != null)
                {
                    arExistente.SincronizarMontos(totalCuenta, totalPagadoAcumulado);
                }
                else
                {
                    var tasaFijaId = await ConvenioTasaFijaHelper.ResolverIdVigenteAsync(
                        _context,
                        cuenta.ConvenioId,
                        cancellationToken,
                        tasaCambioDiaOverride: request.TasaCambioDia,
                        autoCongelarPdvsa: true);
                    var deuda = new CuentaPorCobrar(cuenta.Id, cuenta.PacienteId, totalCuenta, totalPagadoAcumulado, tasaFijaId);
                    if (cuenta.ConvenioId == null)
                    {
                        deuda.MarcarComoAuditada(_currentUserService.UserId);
                    }
                    await _context.CuentasPorCobrar.AddAsync(deuda, cancellationToken);
                }
            }

            // 5. Persistencia Atómica
            await _context.RecibosFactura.AddAsync(recibo, cancellationToken);
            await _billingRepository.ActualizarCuentaAsync(cuenta, cancellationToken);
            await _billingRepository.GuardarCambiosAsync(cancellationToken);

            return recibo.Id;
        }

        private async Task<string> GenerarSiguienteNumeroComprobanteAsync(CancellationToken cancellationToken)
        {
            var prefix = DateTime.Now.ToString("ddMMyy");
            var count = await _context.RecibosFactura
                .Where(r => r.NumeroComprobante != null && r.NumeroComprobante.StartsWith(prefix + "-"))
                .CountAsync(cancellationToken);
            return $"{prefix}-{(count + 1):D2}";
        }
    }
}
