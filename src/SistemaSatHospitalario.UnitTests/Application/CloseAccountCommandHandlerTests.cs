using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class CloseAccountCommandHandlerTests
    {
        [Fact]
        public async Task Handle_Should_CloseAccount_And_PersistMetadataInCuentaPorCobrar_Without_Manual_Transaction()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockBillingRepo = new Mock<IBillingRepository>();
            var mockLegacyRepo = new Mock<ILegacyLabRepository>();
            var mockCajaRepo = new Mock<ICajaAdministrativaRepository>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            var mockLogger = new Mock<ILegacyErrorReportingService>();
            var mockOrdenExterna = new Mock<IOrdenExternaService>();

            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            // 1. Cuenta con servicio
            var pacienteId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, "Particular");
            cuenta.AgregarServicio(Guid.NewGuid(), "Consulta General", new ServicioItemPrecios(165.0m, 0m, 1m), new DetalleServicioConfig(TipoServicioTexto: "CONSULTA", UsuarioCargaId: Guid.NewGuid()));
            var cuentasList = new List<CuentaServicios> { cuenta };
            var cuentasDbSet = cuentasList.BuildMockDbSet();
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasDbSet.Object);

            // 2. Catálogo Métodos de Pago
            var metodoEfectivo = new CatalogoMetodoPago("Efectivo USD", "EFECTIVO_USD", 1);
            var metodosDbSet = new List<CatalogoMetodoPago> { metodoEfectivo }.BuildMockDbSet();
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(metodosDbSet.Object);

            // 3. Recibos Factura y Cuentas Por Cobrar
            var recibosList = new List<ReciboFactura>();
            var recibosDbSet = recibosList.BuildMockDbSet();
            mockContext.Setup(c => c.RecibosFactura).Returns(recibosDbSet.Object);

            var arList = new List<CuentaPorCobrar>();
            var arDbSet = arList.BuildMockDbSet();
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(arDbSet.Object);

            // Capture added CuentaPorCobrar
            CuentaPorCobrar? addedAR = null;
            mockContext.Setup(c => c.CuentasPorCobrar.Add(It.IsAny<CuentaPorCobrar>()))
                       .Callback<CuentaPorCobrar>(ar => addedAR = ar);

            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
                       .ReturnsAsync(1);

            var handler = new CloseAccountCommandHandler(
                mockContext.Object,
                mockLegacyRepo.Object,
                mockCajaRepo.Object,
                mockBillingRepo.Object,
                mockLogger.Object,
                mockOrdenExterna.Object,
                mockCurrentUser.Object
            );

            var command = new CloseAccountCommand
            {
                CuentaId = cuenta.Id,
                TasaCambio = 849.56m,
                UsuarioCajero = "admin",
                UsuarioId = Guid.NewGuid().ToString(),
                CerrarConSaldoPendiente = true,
                Pagos = new List<DetallePagoDto>(), // Sin pagos -> saldo pendiente = 165.0m
                QuienAutorizo = "Dr. Perez (Director)",
                DoctorProcedimiento = "Dr. Gomez (Cardiólogo)",
                InformacionAdicional = "Compromiso a 30 días"
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(cuenta.Id, result.CuentaId);

            // 1. Debe haber guardado cambios con SaveChangesAsync
            mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.AtLeastOnce);

            // 2. NUNCA debe haber llamado a BeginTransactionAsync (violación de MySqlRetryingExecutionStrategy)
            mockContext.Verify(c => c.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);

            // 3. Debe haber persistido la metadata de documentos en CuentaPorCobrar
            Assert.NotNull(addedAR);
            Assert.Equal("Dr. Perez (Director)", addedAR!.QuienAutorizo);
            Assert.Equal("Dr. Gomez (Cardiólogo)", addedAR.DoctorProcedimiento);
            Assert.Equal("Compromiso a 30 días", addedAR.InformacionAdicional);
            Assert.Equal(165.0m, addedAR.MontoTotalBase);
            Assert.Equal(0m, addedAR.MontoPagadoBase);
        }

        [Fact]
        public async Task Handle_Should_Detect_RequiereInforme_When_RX_Has_Associated_ReportDetail_In_Account()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockBillingRepo = new Mock<IBillingRepository>();
            var mockLegacyRepo = new Mock<ILegacyLabRepository>();
            var mockCajaRepo = new Mock<ICajaAdministrativaRepository>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            var mockLogger = new Mock<ILegacyErrorReportingService>();
            var mockOrdenExterna = new Mock<IOrdenExternaService>();

            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-12345678", "JUAN PEREZ", "04141234567");
            var pacientesDbSet = new List<PacienteAdmision> { paciente }.BuildMockDbSet();
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesDbSet.Object);

            var doctorId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, "Particular");

            // 1. Detalle de RX (sin médico asignado directamente al estudio)
            var rxServiceId = Guid.NewGuid();
            var rxDetail = cuenta.AgregarServicio(rxServiceId, "RX TORAX AP", new ServicioItemPrecios(30.0m, 0m, 1m), new DetalleServicioConfig(TipoServicioTexto: EstadoConstants.RX, UsuarioCargaId: Guid.NewGuid()));
            rxDetail.LimpiarMedicoResponsable();

            // 2. Detalle de Informe Médico Especializado (con médico responsable)
            var reportServiceId = Guid.NewGuid();
            var reportDetail = cuenta.AgregarServicio(reportServiceId, "Informe Medico Especializado", new ServicioItemPrecios(25.0m, 15.0m, 1m), new DetalleServicioConfig(TipoServicioTexto: TipoServicioConstants.InformeString, UsuarioCargaId: Guid.NewGuid()));
            reportDetail.AsignarMedicoResponsable(doctorId, 15.0m);
            reportDetail.AsignarDetallePadre(rxDetail.Id);

            var cuentasList = new List<CuentaServicios> { cuenta };
            var cuentasDbSet = cuentasList.BuildMockDbSet();
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasDbSet.Object);

            var metodoEfectivo = new CatalogoMetodoPago("Efectivo USD", "EFECTIVO_USD", 1);
            var metodosDbSet = new List<CatalogoMetodoPago> { metodoEfectivo }.BuildMockDbSet();
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(metodosDbSet.Object);

            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new CloseAccountCommandHandler(
                mockContext.Object,
                mockLegacyRepo.Object,
                mockCajaRepo.Object,
                mockBillingRepo.Object,
                mockLogger.Object,
                mockOrdenExterna.Object,
                mockCurrentUser.Object
            );

            var command = new CloseAccountCommand
            {
                CuentaId = cuenta.Id,
                TasaCambio = 850m,
                UsuarioCajero = "admin",
                UsuarioId = Guid.NewGuid().ToString(),
                CerrarConSaldoPendiente = true,
                Pagos = new List<DetallePagoDto>()
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert: EnviarOrdenRXAsync debe haber recibido requiereInforme = true y medicoInterpreteId = doctorId
            mockOrdenExterna.Verify(o => o.EnviarOrdenRXAsync(
                cuenta.Id,
                pacienteId,
                "RX TORAX AP",
                It.IsAny<string>(),
                It.IsAny<CancellationToken>(),
                true,
                doctorId,
                rxDetail.Id
            ), Times.Once);
        }

        [Fact]
        public async Task Handle_Should_Set_RequiereInforme_False_When_RX_Has_NO_ReportDetail_In_Account()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockBillingRepo = new Mock<IBillingRepository>();
            var mockLegacyRepo = new Mock<ILegacyLabRepository>();
            var mockCajaRepo = new Mock<ICajaAdministrativaRepository>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            var mockLogger = new Mock<ILegacyErrorReportingService>();
            var mockOrdenExterna = new Mock<IOrdenExternaService>();

            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-12345678", "JUAN PEREZ", "04141234567");
            var pacientesDbSet = new List<PacienteAdmision> { paciente }.BuildMockDbSet();
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesDbSet.Object);

            var cuenta = new CuentaServicios(pacienteId, "Particular");

            // Solo detalle de RX sin informe en la cuenta
            var rxServiceId = Guid.NewGuid();
            var rxDetail = cuenta.AgregarServicio(rxServiceId, "RX TORAX AP", new ServicioItemPrecios(30.0m, 0m, 1m), new DetalleServicioConfig(TipoServicioTexto: EstadoConstants.RX, UsuarioCargaId: Guid.NewGuid()));
            rxDetail.LimpiarMedicoResponsable();

            var cuentasList = new List<CuentaServicios> { cuenta };
            var cuentasDbSet = cuentasList.BuildMockDbSet();
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasDbSet.Object);

            var metodoEfectivo = new CatalogoMetodoPago("Efectivo USD", "EFECTIVO_USD", 1);
            var metodosDbSet = new List<CatalogoMetodoPago> { metodoEfectivo }.BuildMockDbSet();
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(metodosDbSet.Object);

            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new CloseAccountCommandHandler(
                mockContext.Object,
                mockLegacyRepo.Object,
                mockCajaRepo.Object,
                mockBillingRepo.Object,
                mockLogger.Object,
                mockOrdenExterna.Object,
                mockCurrentUser.Object
            );

            var command = new CloseAccountCommand
            {
                CuentaId = cuenta.Id,
                TasaCambio = 850m,
                UsuarioCajero = "admin",
                UsuarioId = Guid.NewGuid().ToString(),
                CerrarConSaldoPendiente = true,
                Pagos = new List<DetallePagoDto>()
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert: EnviarOrdenRXAsync debe haber recibido requiereInforme = false y medicoInterpreteId = null
            mockOrdenExterna.Verify(o => o.EnviarOrdenRXAsync(
                cuenta.Id,
                pacienteId,
                "RX TORAX AP",
                It.IsAny<string>(),
                It.IsAny<CancellationToken>(),
                false,
                null,
                rxDetail.Id
            ), Times.Once);
        }

        [Fact]
        public async Task Handle_Should_Pair_Informe_OneToOne_When_Account_Has_One_RX_With_Report_And_One_Without()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockBillingRepo = new Mock<IBillingRepository>();
            var mockLegacyRepo = new Mock<ILegacyLabRepository>();
            var mockCajaRepo = new Mock<ICajaAdministrativaRepository>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            var mockLogger = new Mock<ILegacyErrorReportingService>();
            var mockOrdenExterna = new Mock<IOrdenExternaService>();

            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-12345678", "JUAN PEREZ", "04141234567");
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);

            var doctorId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, "Hospitalizacion");

            // Orden 1: RX CON INFORME
            var rxConInforme = cuenta.AgregarServicio(Guid.NewGuid(), "RX TORAX PA", new ServicioItemPrecios(30.0m, 0m, 1m), new DetalleServicioConfig(TipoServicioTexto: EstadoConstants.RX, UsuarioCargaId: Guid.NewGuid()));
            rxConInforme.LimpiarMedicoResponsable();

            var reportDetail = cuenta.AgregarServicio(Guid.NewGuid(), "Informe Medico Especializado", new ServicioItemPrecios(25.0m, 15.0m, 1m), new DetalleServicioConfig(TipoServicioTexto: TipoServicioConstants.InformeString, UsuarioCargaId: Guid.NewGuid()));
            reportDetail.AsignarMedicoResponsable(doctorId, 15.0m);
            reportDetail.AsignarDetallePadre(rxConInforme.Id);

            // Orden 2: RX SIN INFORME
            var rxSinInforme = cuenta.AgregarServicio(Guid.NewGuid(), "RX MANO AP", new ServicioItemPrecios(25.0m, 0m, 1m), new DetalleServicioConfig(TipoServicioTexto: EstadoConstants.RX, UsuarioCargaId: Guid.NewGuid()));
            rxSinInforme.LimpiarMedicoResponsable();

            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { cuenta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago> { new CatalogoMetodoPago("Efectivo USD", "EFECTIVO_USD", 1) }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new CloseAccountCommandHandler(
                mockContext.Object,
                mockLegacyRepo.Object,
                mockCajaRepo.Object,
                mockBillingRepo.Object,
                mockLogger.Object,
                mockOrdenExterna.Object,
                mockCurrentUser.Object
            );

            var command = new CloseAccountCommand
            {
                CuentaId = cuenta.Id,
                TasaCambio = 850m,
                UsuarioCajero = "admin",
                UsuarioId = Guid.NewGuid().ToString(),
                CerrarConSaldoPendiente = true,
                Pagos = new List<DetallePagoDto>()
            };

            // Act
            await handler.Handle(command, CancellationToken.None);

            // Assert: RX TORAX PA sale CON INFORME (true) y RX MANO AP sale SIN INFORME (false)
            mockOrdenExterna.Verify(o => o.EnviarOrdenRXAsync(
                cuenta.Id,
                pacienteId,
                "RX TORAX PA",
                It.IsAny<string>(),
                It.IsAny<CancellationToken>(),
                true,
                doctorId,
                rxConInforme.Id
            ), Times.Once);

            mockOrdenExterna.Verify(o => o.EnviarOrdenRXAsync(
                cuenta.Id,
                pacienteId,
                "RX MANO AP",
                It.IsAny<string>(),
                It.IsAny<CancellationToken>(),
                false,
                null,
                rxSinInforme.Id
            ), Times.Once);
        }
    }
}
