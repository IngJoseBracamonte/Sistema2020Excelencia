using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class SettleARCommandHandlerTests
    {
        private readonly Mock<IApplicationDbContext> _mockContext;
        private readonly Mock<INotificationService> _mockNotificationService;
        private readonly Mock<ICurrentUserService> _mockCurrentUser;
        private readonly Mock<ILogger<SettleARCommandHandler>> _mockLogger;
        private readonly Guid _userId;

        public SettleARCommandHandlerTests()
        {
            _mockContext = new Mock<IApplicationDbContext>();
            _mockNotificationService = new Mock<INotificationService>();
            _mockCurrentUser = new Mock<ICurrentUserService>();
            _mockLogger = new Mock<ILogger<SettleARCommandHandler>>();
            _userId = Guid.NewGuid();
            _mockCurrentUser.Setup(u => u.UserId).Returns(_userId);
        }

        [Fact]
        public async Task Handle_Should_SettleAR_Completely_When_PaidWithPagoMovilInBolivares()
        {
            // Arrange (AAA) - Caso reportado: Deuda $522.00 saldada con Pago Móvil en Bs.
            var cuentaServicioId = Guid.NewGuid();
            var pacienteId = Guid.NewGuid();
            var ar = new CuentaPorCobrar(cuentaServicioId, pacienteId, 522.00m, 0m);

            var arList = new List<CuentaPorCobrar> { ar };
            var arDbSet = arList.BuildMockDbSet();
            _mockContext.Setup(c => c.CuentasPorCobrar).Returns(arDbSet.Object);

            // Tasa activa: 852.41 Bs/$
            var tasa = new TasaCambio(852.41m);
            var tasaList = new List<TasaCambio> { tasa };
            var tasaDbSet = tasaList.BuildMockDbSet();
            _mockContext.Setup(c => c.TasaCambio).Returns(tasaDbSet.Object);

            // Recibos vacíos inicialmente
            var recibosList = new List<ReciboFactura>();
            var recibosDbSet = recibosList.BuildMockDbSet();
            _mockContext.Setup(c => c.RecibosFactura).Returns(recibosDbSet.Object);
            _mockContext.Setup(c => c.RecibosFactura.Add(It.IsAny<ReciboFactura>()))
                        .Callback<ReciboFactura>(r => recibosList.Add(r));

            // Catálogo métodos de pago: Pago Móvil (GrupoMoneda 2 = Bs)
            var metodoPagoMovil = new CatalogoMetodoPago("Pago Móvil", "PAGO_MOVIL", 2);
            var catalogoList = new List<CatalogoMetodoPago> { metodoPagoMovil };
            var catalogoDbSet = catalogoList.BuildMockDbSet();
            _mockContext.Setup(c => c.CatalogoMetodosPago).Returns(catalogoDbSet.Object);

            // Detalles pago
            var detallesList = new List<DetallePago>();
            var detallesDbSet = detallesList.BuildMockDbSet();
            _mockContext.Setup(c => c.DetallesPago).Returns(detallesDbSet.Object);
            _mockContext.Setup(c => c.DetallesPago.Add(It.IsAny<DetallePago>()))
                        .Callback<DetallePago>(d => detallesList.Add(d));

            _mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
                        .ReturnsAsync(1);

            var handler = new SettleARCommandHandler(
                _mockContext.Object,
                _mockNotificationService.Object,
                _mockCurrentUser.Object,
                _mockLogger.Object
            );

            // Bs. 444,958.02 / 852.41 = $522.00
            var command = new SettleARCommand
            {
                ArId = ar.Id,
                Observaciones = "Liquidación con Pago Móvil",
                Payments = new List<PaymentItem>
                {
                    new PaymentItem
                    {
                        Method = "Pago Móvil",
                        Amount = 522.00m,
                        AmountMoneda = 444958.02m,
                        TasaAplicada = 852.41m,
                        Reference = "211"
                    }
                }
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.Equal(522.00m, ar.MontoPagadoBase);
            Assert.Equal(0m, ar.SaldoPendienteBase);

            // Verificación del detalle de pago persistido (3FN)
            Assert.Single(detallesList);
            var detalleGuardado = detallesList.First();
            Assert.Equal(metodoPagoMovil.Id, detalleGuardado.MetodoPagoId);
            Assert.Equal("211", detalleGuardado.ReferenciaBancaria);
            Assert.Equal(444958.02m, detalleGuardado.MontoAbonadoMoneda);
            Assert.Equal(522.00m, detalleGuardado.EquivalenteAbonadoBase);
            Assert.Equal(852.41m, detalleGuardado.TasaCambioAplicada);
            Assert.Equal(_userId, detalleGuardado.UsuarioCargaId);

            // Se debe haber persistido atómicamente con SaveChangesAsync
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);
        }

        [Fact]
        public async Task Handle_Should_SettleAR_WithToleranciaCentavos_When_RoundingDifferenceLessThan0005()
        {
            // Arrange (Regla 16: Tolerancia a Centavos de Redondeo Flotante <= 0.005)
            var cuentaServicioId = Guid.NewGuid();
            var pacienteId = Guid.NewGuid();
            var ar = new CuentaPorCobrar(cuentaServicioId, pacienteId, 522.00m, 0m);

            var arList = new List<CuentaPorCobrar> { ar };
            _mockContext.Setup(c => c.CuentasPorCobrar).Returns(arList.BuildMockDbSet().Object);

            var tasa = new TasaCambio(852.41m);
            _mockContext.Setup(c => c.TasaCambio).Returns(new List<TasaCambio> { tasa }.BuildMockDbSet().Object);

            _mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);

            var metodoDolar = new CatalogoMetodoPago("Efectivo USD", "EFECTIVO_USD", 1);
            _mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago> { metodoDolar }.BuildMockDbSet().Object);
            _mockContext.Setup(c => c.DetallesPago).Returns(new List<DetallePago>().BuildMockDbSet().Object);
            _mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new SettleARCommandHandler(
                _mockContext.Object,
                _mockNotificationService.Object,
                _mockCurrentUser.Object,
                _mockLogger.Object
            );

            // Abono con diferencia residual de $0.003 ($521.997 pagado vs $522.000)
            var command = new SettleARCommand
            {
                ArId = ar.Id,
                Payments = new List<PaymentItem>
                {
                    new PaymentItem
                    {
                        Method = "Efectivo USD",
                        Amount = 521.997m,
                        AmountMoneda = 521.997m,
                        TasaAplicada = 1m,
                        Reference = "DOLAR-EFECTIVO"
                    }
                }
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert: Por tolerancia <= 0.005, debe quedar totalmente Cobrada y con saldo 0
            Assert.True(result);
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.Equal(522.00m, ar.MontoPagadoBase);
            Assert.Equal(0.00m, ar.SaldoPendienteBase);
        }

        [Fact]
        public async Task Handle_Should_SettleAR_When_RoundingDifferenceIsExactly0001USD()
        {
            // Arrange (Regla 16: en cualquier caso que falle si tiene 0.001 que se salde la cuenta)
            var cuentaServicioId = Guid.NewGuid();
            var pacienteId = Guid.NewGuid();
            var ar = new CuentaPorCobrar(cuentaServicioId, pacienteId, 100.00m, 0m);

            var arList = new List<CuentaPorCobrar> { ar };
            _mockContext.Setup(c => c.CuentasPorCobrar).Returns(arList.BuildMockDbSet().Object);

            var tasa = new TasaCambio(100.00m);
            _mockContext.Setup(c => c.TasaCambio).Returns(new List<TasaCambio> { tasa }.BuildMockDbSet().Object);
            _mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);

            var metodoDolar = new CatalogoMetodoPago("Efectivo USD", "EFECTIVO_USD", 1);
            _mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago> { metodoDolar }.BuildMockDbSet().Object);
            _mockContext.Setup(c => c.DetallesPago).Returns(new List<DetallePago>().BuildMockDbSet().Object);
            _mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new SettleARCommandHandler(
                _mockContext.Object,
                _mockNotificationService.Object,
                _mockCurrentUser.Object,
                _mockLogger.Object
            );

            // Abono con residuo de exactamente 0.001 USD ($99.999 pagado vs $100.000)
            var command = new SettleARCommand
            {
                ArId = ar.Id,
                Payments = new List<PaymentItem>
                {
                    new PaymentItem
                    {
                        Method = "Efectivo USD",
                        Amount = 99.999m,
                        AmountMoneda = 99.999m,
                        TasaAplicada = 1m,
                        Reference = "PAGO-0001-DIFF"
                    }
                }
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert: Saldo saldado por completo con precisión estricta
            Assert.True(result);
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.Equal(100.00m, ar.MontoPagadoBase);
            Assert.Equal(0.00m, ar.SaldoPendienteBase);
        }

        [Fact]
        public async Task Handle_Should_SettleAR_Partially_When_PaymentIsLessThanTotal()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 522.00m, 0m);
            _mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { ar }.BuildMockDbSet().Object);

            var tasa = new TasaCambio(852.41m);
            _mockContext.Setup(c => c.TasaCambio).Returns(new List<TasaCambio> { tasa }.BuildMockDbSet().Object);
            _mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);

            var metodoDolar = new CatalogoMetodoPago("Efectivo USD", "EFECTIVO_USD", 1);
            _mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago> { metodoDolar }.BuildMockDbSet().Object);
            _mockContext.Setup(c => c.DetallesPago).Returns(new List<DetallePago>().BuildMockDbSet().Object);
            _mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new SettleARCommandHandler(
                _mockContext.Object,
                _mockNotificationService.Object,
                _mockCurrentUser.Object,
                _mockLogger.Object
            );

            var command = new SettleARCommand
            {
                ArId = ar.Id,
                Payments = new List<PaymentItem>
                {
                    new PaymentItem
                    {
                        Method = "Efectivo USD",
                        Amount = 200.00m,
                        AmountMoneda = 200.00m,
                        TasaAplicada = 1m,
                        Reference = "ABONO-PARCIAL"
                    }
                }
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.Equal(EstadoConstants.Parcial, ar.Estado);
            Assert.Equal(200.00m, ar.MontoPagadoBase);
            Assert.Equal(322.00m, ar.SaldoPendienteBase);
        }

        [Fact]
        public async Task Handle_Should_ThrowKeyNotFoundException_When_ARDoesNotExist()
        {
            // Arrange
            _mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);

            var handler = new SettleARCommandHandler(
                _mockContext.Object,
                _mockNotificationService.Object,
                _mockCurrentUser.Object,
                _mockLogger.Object
            );

            var command = new SettleARCommand { ArId = Guid.NewGuid() };

            // Act & Assert
            await Assert.ThrowsAsync<KeyNotFoundException>(() => handler.Handle(command, CancellationToken.None));
        }

        [Fact]
        public async Task Handle_Should_ThrowInvalidOperationException_When_TasaCambioIsMissingOrZero()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 100m, 0m);
            _mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { ar }.BuildMockDbSet().Object);
            _mockContext.Setup(c => c.TasaCambio).Returns(new List<TasaCambio>().BuildMockDbSet().Object);

            var handler = new SettleARCommandHandler(
                _mockContext.Object,
                _mockNotificationService.Object,
                _mockCurrentUser.Object,
                _mockLogger.Object
            );

            var command = new SettleARCommand { ArId = ar.Id };

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(command, CancellationToken.None));
        }

        [Fact]
        public async Task Handle_Should_ThrowInvalidOperationException_When_ARIsAlreadyCobrada_PreventingDoubleCharge()
        {
            // Arrange (Simulación de cajero concurrente: la cuenta ya fue saldada por otro operador)
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 100m, 0m);
            ar.MarcarComoCobrada(); // Estado = Cobrada
            _mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { ar }.BuildMockDbSet().Object);

            var handler = new SettleARCommandHandler(
                _mockContext.Object,
                _mockNotificationService.Object,
                _mockCurrentUser.Object,
                _mockLogger.Object
            );

            var command = new SettleARCommand { ArId = ar.Id };

            // Act & Assert
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(command, CancellationToken.None));
            Assert.Contains("totalmente saldada", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Handle_Should_ThrowInvalidOperationException_When_PaymentExceedsSaldoPendiente()
        {
            // Arrange: Cuenta con total $100 y saldo $100. Se intenta pagar $150.
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 100m, 0m);
            _mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { ar }.BuildMockDbSet().Object);

            var tasa = new TasaCambio(1.00m);
            _mockContext.Setup(c => c.TasaCambio).Returns(new List<TasaCambio> { tasa }.BuildMockDbSet().Object);

            _mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);
            _mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago>().BuildMockDbSet().Object);
            _mockContext.Setup(c => c.DetallesPago).Returns(new List<DetallePago>().BuildMockDbSet().Object);

            var handler = new SettleARCommandHandler(
                _mockContext.Object,
                _mockNotificationService.Object,
                _mockCurrentUser.Object,
                _mockLogger.Object
            );

            var command = new SettleARCommand
            {
                ArId = ar.Id,
                Payments = new List<PaymentItem>
                {
                    new PaymentItem { Method = "Efectivo", Amount = 150m, AmountMoneda = 150m, TasaAplicada = 1m }
                }
            };

            // Act & Assert
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(command, CancellationToken.None));
            Assert.Contains("supera el saldo pendiente", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Handle_Should_BroadcastARBalanceUpdate_When_SettlementIsSuccessful()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 100m, 0m);
            _mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { ar }.BuildMockDbSet().Object);

            var tasa = new TasaCambio(1.00m);
            _mockContext.Setup(c => c.TasaCambio).Returns(new List<TasaCambio> { tasa }.BuildMockDbSet().Object);

            _mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);
            _mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago>().BuildMockDbSet().Object);
            _mockContext.Setup(c => c.DetallesPago).Returns(new List<DetallePago>().BuildMockDbSet().Object);

            var handler = new SettleARCommandHandler(
                _mockContext.Object,
                _mockNotificationService.Object,
                _mockCurrentUser.Object,
                _mockLogger.Object
            );

            var command = new SettleARCommand
            {
                ArId = ar.Id,
                Payments = new List<PaymentItem>
                {
                    new PaymentItem { Method = "Efectivo", Amount = 100m, AmountMoneda = 100m, TasaAplicada = 1m }
                }
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.True(result);
            _mockNotificationService.Verify(n => n.BroadcastARBalanceUpdateAsync(
                It.Is<ARBalanceUpdateNotificationDto>(dto =>
                    dto.ArId == ar.Id &&
                    dto.CuentaId == ar.CuentaServicioId &&
                    dto.MontoTotal == 100m &&
                    dto.MontoPagado == 100m &&
                    dto.SaldoPendiente == 0m &&
                    dto.Estado == EstadoConstants.Cobrada &&
                    dto.UsuarioId == _userId
                ),
                It.IsAny<CancellationToken>()
            ), Times.Once);
        }

        [Fact]
        public async Task Handle_Should_Succeed_And_ReturnTrue_When_NotificationServiceThrowsException()
        {
            // Arrange (Punto Ciego 2: Aislamiento Bulkhead de Efectos Secundarios)
            // Si SignalR o el servicio de notificaciones tiene un micro-corte o timeout,
            // la persistencia contable DEBE prevalecer y no abortar la liquidación.
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 250m, 0m);
            _mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { ar }.BuildMockDbSet().Object);

            var tasa = new TasaCambio(1.00m);
            _mockContext.Setup(c => c.TasaCambio).Returns(new List<TasaCambio> { tasa }.BuildMockDbSet().Object);

            _mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);
            _mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago>().BuildMockDbSet().Object);
            _mockContext.Setup(c => c.DetallesPago).Returns(new List<DetallePago>().BuildMockDbSet().Object);
            _mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            // Inyectar falla deliberada en SignalR y notificaciones push
            _mockNotificationService
                .Setup(n => n.BroadcastARBalanceUpdateAsync(It.IsAny<ARBalanceUpdateNotificationDto>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new System.TimeoutException("Falla simulada de conexión con el Hub SignalR"));

            _mockNotificationService
                .Setup(n => n.CreatePersistentNotificationAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<System.Guid?>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                ))
                .ThrowsAsync(new System.Net.Http.HttpRequestException("Falla simulada de red en notificación persistente"));

            var handler = new SettleARCommandHandler(
                _mockContext.Object,
                _mockNotificationService.Object,
                _mockCurrentUser.Object,
                _mockLogger.Object
            );

            var command = new SettleARCommand
            {
                ArId = ar.Id,
                Observaciones = "Liquidación con caída de SignalR",
                Payments = new List<PaymentItem>
                {
                    new PaymentItem { Method = "Efectivo", Amount = 250m, AmountMoneda = 250m, TasaAplicada = 1m }
                }
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.Equal(0m, ar.SaldoPendienteBase);
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
