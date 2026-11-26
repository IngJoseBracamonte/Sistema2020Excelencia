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
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class ParticularFaltanteYSettleARTests
    {
        [Fact]
        public async Task CloseAccount_ParticularConAbonoParcialYCuentaAbierta_DebeMantenerCuentaAbiertaYReportarFaltante()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockLegacyRepo = new Mock<ILegacyLabRepository>();
            var mockCajaRepo = new Mock<ICajaAdministrativaRepository>();
            var mockBillingRepo = new Mock<IBillingRepository>();
            var mockLogger = new Mock<ILegacyErrorReportingService>();
            var mockOrdenExterna = new Mock<IOrdenExternaService>();
            var mockCurrentUser = new Mock<ICurrentUserService>();

            var userId = Guid.NewGuid();
            mockCurrentUser.Setup(u => u.UserId).Returns(userId);
            mockCurrentUser.Setup(u => u.UserName).Returns("cajero1");

            var pacienteId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, "Particular");
            cuenta.AgregarServicio(Guid.NewGuid(), "CONSULTA CARDIOLOGIA", new ServicioItemPrecios(100.00m, 40.00m, 1m));

            var cuentasList = new List<CuentaServicios> { cuenta };
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasList.BuildMockDbSet().Object);

            var metodoUsd = new CatalogoMetodoPago("Efectivo USD", "EFECTIVO_USD", 1);
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago> { metodoUsd }.BuildMockDbSet().Object);

            var recibosList = new List<ReciboFactura>();
            mockContext.Setup(c => c.RecibosFactura).Returns(recibosList.BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura.Add(It.IsAny<ReciboFactura>())).Callback<ReciboFactura>(r => recibosList.Add(r));

            var arList = new List<CuentaPorCobrar>();
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(arList.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar.Add(It.IsAny<CuentaPorCobrar>())).Callback<CuentaPorCobrar>(a => arList.Add(a));

            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new CloseAccountCommandHandler(
                mockContext.Object,
                mockLegacyRepo.Object,
                mockCajaRepo.Object,
                mockBillingRepo.Object,
                mockLogger.Object,
                mockOrdenExterna.Object,
                mockCurrentUser.Object);

            var cmd = new CloseAccountCommand
            {
                CuentaId = cuenta.Id,
                TasaCambio = 50.00m,
                UsuarioCajero = "cajero1",
                UsuarioId = userId.ToString(),
                MantenerCuentaAbierta = true,
                CerrarConSaldoPendiente = false,
                Pagos = new List<DetallePagoDto>
                {
                    new()
                    {
                        MetodoPago = "EFECTIVO_USD",
                        ReferenciaBancaria = "ABONO-1",
                        MontoAbonadoMoneda = 40.00m,
                        EquivalenteAbonadoBase = 40.00m,
                        TasaCambioAplicada = 1m
                    }
                }
            };

            // Act 1: Abono parcial de $40 de $100
            var result1 = await handler.Handle(cmd, CancellationToken.None);

            // Assert 1: Cuenta permanece Abierta y CxC queda Parcial con faltante $60
            Assert.False(result1.CuentaCerrada);
            Assert.Equal(100.00m, result1.TotalUsd);
            Assert.Equal(40.00m, result1.TotalPagadoUsd);
            Assert.Equal(60.00m, result1.SaldoPendienteUsd);
            Assert.Equal(EstadoCuentaConstants.AbiertaId, cuenta.EstadoId);
            var ar = Assert.Single(arList);
            Assert.Equal(EstadoConstants.Parcial, ar.Estado);
            Assert.Equal(60.00m, ar.SaldoPendienteBase);

            // Act 2: Segundo pago por los $60 restantes
            var cmd2 = new CloseAccountCommand
            {
                CuentaId = cuenta.Id,
                TasaCambio = 50.00m,
                UsuarioCajero = "cajero1",
                UsuarioId = userId.ToString(),
                MantenerCuentaAbierta = false,
                CerrarConSaldoPendiente = false,
                Pagos = new List<DetallePagoDto>
                {
                    new()
                    {
                        MetodoPago = "EFECTIVO_USD",
                        ReferenciaBancaria = "ABONO-2",
                        MontoAbonadoMoneda = 60.00m,
                        EquivalenteAbonadoBase = 60.00m,
                        TasaCambioAplicada = 1m
                    }
                }
            };
            var result2 = await handler.Handle(cmd2, CancellationToken.None);

            // Assert 2: Total acumulado $100 -> cuenta cerrada y CxC Cobrada
            Assert.True(result2.CuentaCerrada);
            Assert.Equal(100.00m, result2.TotalPagadoUsd);
            Assert.Equal(0.00m, result2.SaldoPendienteUsd);
            Assert.Equal(EstadoCuentaConstants.FacturadaId, cuenta.EstadoId);
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
        }

        [Fact]
        public async Task SettleAR_ParticularAbiertaConCaja_DebeAsociarReciboACajaYFacturarCuentaAlSaldar()
        {
            // Arrange
            var userId = Guid.NewGuid();
            var pacienteId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, "Particular");
            var tipoIngreso = new TipoIngreso(TipoIngresoConstants.ParticularId, "PARTICULAR", "Particular");
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.TipoIngresoNav))!.SetValue(cuenta, tipoIngreso);
            cuenta.AgregarServicio(Guid.NewGuid(), "CONSULTA GENERAL", new ServicioItemPrecios(80.00m, 0m, 1m));

            var ar = new CuentaPorCobrar(cuenta.Id, pacienteId, 80.00m, 30.00m);
            typeof(CuentaPorCobrar).GetProperty(nameof(CuentaPorCobrar.Cuenta))!.SetValue(ar, cuenta);

            var caja = new CajaDiaria(0m, 0m, userId.ToString(), "cajero1");

            var mockCajaRepo = new Mock<ICajaAdministrativaRepository>();
            mockCajaRepo
                .Setup(r => r.ObtenerCajaAbiertaPorUsuarioAsync(userId.ToString(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(caja);

            var recibosList = new List<ReciboFactura>();
            var detallesPagoList = new List<DetallePago>();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { ar }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.TasaCambio).Returns(new List<TasaCambio> { new(50.00m) }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(recibosList.BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura.Add(It.IsAny<ReciboFactura>())).Callback<ReciboFactura>(r => recibosList.Add(r));
            mockContext.Setup(c => c.DetallesPago).Returns(detallesPagoList.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesPago.Add(It.IsAny<DetallePago>())).Callback<DetallePago>(d => detallesPagoList.Add(d));
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago> { new("Efectivo USD", "EFECTIVO_USD", 1) }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var currentUser = new Mock<ICurrentUserService>();
            currentUser.Setup(u => u.UserId).Returns(userId);
            currentUser.Setup(u => u.UserName).Returns("cajero1");

            var handler = new SettleARCommandHandler(
                mockContext.Object,
                new Mock<INotificationService>().Object,
                currentUser.Object,
                new Mock<ILogger<SettleARCommandHandler>>().Object,
                mockCajaRepo.Object);

            // Act
            var ok = await handler.Handle(new SettleARCommand
            {
                ArId = ar.Id,
                Payments = new List<PaymentItem>
                {
                    new() { Method = "EFECTIVO_USD", Reference = "REF-50", AmountMoneda = 50.00m, Amount = 50.00m, TasaAplicada = 1m }
                }
            }, CancellationToken.None);

            // Assert
            Assert.True(ok);
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.Equal(EstadoCuentaConstants.FacturadaId, cuenta.EstadoId);
            var recibo = Assert.Single(recibosList);
            Assert.Equal(caja.Id, recibo.CajaDiariaId);
        }

        [Fact]
        public async Task GetOpenAccount_DebeIncluirTotalPagadoDesdeRecibosYCuentasPorCobrar()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, "Particular");
            var tipoIngreso = new TipoIngreso(TipoIngresoConstants.ParticularId, "PARTICULAR", "Particular");
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.TipoIngresoNav))!.SetValue(cuenta, tipoIngreso);

            var recibo = new ReciboFactura(cuenta.Id, pacienteId, null, new ReciboFacturaMontos(50.00m, 100.00m));
            recibo.AgregarDetallePago("EFECTIVO_USD", Guid.NewGuid(), "AB-1", 35.00m, 35.00m, 1m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { cuenta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura> { recibo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);

            var handler = new GetOpenAccountQueryHandler(mockContext.Object);

            // Act
            var dto = await handler.Handle(new GetOpenAccountQuery { PacienteId = pacienteId, TipoIngreso = "Particular" }, CancellationToken.None);

            // Assert
            Assert.NotNull(dto);
            Assert.Equal(35.00m, dto!.TotalPagado);
        }
    }
}
