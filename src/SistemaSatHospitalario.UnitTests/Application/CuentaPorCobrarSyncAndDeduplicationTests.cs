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
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class CuentaPorCobrarSyncAndDeduplicationTests
    {
        [Fact]
        public async Task GetPendingARQueryHandler_Should_Not_Duplicate_When_Multiple_Recibos_Exist()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-12345678", "JUAN PEREZ", "04141234567");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuentaId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, "Hospitalizacion");
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            var detalle = cuenta.AgregarServicio(
                Guid.NewGuid(), 
                "Habitacion Hospitalizacion", 
                new ServicioItemPrecios(450m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioTexto: "Servicio", UsuarioCargaId: Guid.NewGuid())
            );
            typeof(DetalleServicioCuenta).GetProperty("CuentaServicioId")!.SetValue(detalle, cuentaId);

            var ar = new CuentaPorCobrar(cuentaId, pacienteId, 450m, 100m);

            // 2 Recibos distintos asociados a la misma cuenta clínica (e.g. 2 abonos previos)
            var montosR1 = new ReciboFacturaMontos(36.5m, 450m, 0m);
            var recibo1 = new ReciboFactura(cuentaId, pacienteId, null, montosR1, EstadoConstants.Borrador, "REC-001");
            typeof(ReciboFactura).GetProperty("FechaEmision")!.SetValue(recibo1, DateTime.UtcNow.AddHours(-2));

            var montosR2 = new ReciboFacturaMontos(36.5m, 450m, 0m);
            var recibo2 = new ReciboFactura(cuentaId, pacienteId, null, montosR2, EstadoConstants.Borrador, "REC-002");
            typeof(ReciboFactura).GetProperty("FechaEmision")!.SetValue(recibo2, DateTime.UtcNow.AddHours(-1));

            var cxcList = new List<CuentaPorCobrar> { ar }.BuildMockDbSet();
            var pacientesList = new List<PacienteAdmision> { paciente }.BuildMockDbSet();
            var cuentasList = new List<CuentaServicios> { cuenta }.BuildMockDbSet();
            var conveniosList = new List<SeguroConvenio>().BuildMockDbSet();
            var recibosList = new List<ReciboFactura> { recibo1, recibo2 }.BuildMockDbSet();
            var detallesList = new List<DetalleServicioCuenta> { detalle }.BuildMockDbSet();
            var detallesPagoList = new List<DetallePago>().BuildMockDbSet();

            mockContext.Setup(c => c.CuentasPorCobrar).Returns(cxcList.Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesList.Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasList.Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(conveniosList.Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(recibosList.Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detallesList.Object);
            mockContext.Setup(c => c.DetallesPago).Returns(detallesPagoList.Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(new List<ResponsableIngreso>().BuildMockDbSet().Object);

            var handler = new GetPendingARQueryHandler(mockContext.Object);
            var query = new GetPendingARQuery();

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert: NO debe duplicar el registro en la lista
            Assert.NotNull(result);
            Assert.Single(result);
            Assert.Equal(ar.Id, result[0].Id);
            Assert.Equal(cuentaId, result[0].CuentaId);
        }

        [Fact]
        public async Task GetPendingARQueryHandler_Should_Sync_MontoTotal_And_SaldoPendiente_With_Account_Services()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-12345678", "JUAN PEREZ", "04141234567");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuentaId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, "Hospitalizacion");
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            // 4 servicios acumulados sumando $522 (como en la foto del usuario: 450 + 20 + 2 + 50)
            var d1 = cuenta.AgregarServicio(Guid.NewGuid(), "Ingreso Hospitalizacion", new ServicioItemPrecios(450m, 0m, 1m));
            var d2 = cuenta.AgregarServicio(Guid.NewGuid(), "Consulta General", new ServicioItemPrecios(20m, 0m, 1m));
            var d3 = cuenta.AgregarServicio(Guid.NewGuid(), "Electrodos", new ServicioItemPrecios(2m, 0m, 1m));
            var d4 = cuenta.AgregarServicio(Guid.NewGuid(), "Consulta Cardiologia", new ServicioItemPrecios(50m, 0m, 1m));
            typeof(DetalleServicioCuenta).GetProperty("CuentaServicioId")!.SetValue(d1, cuentaId);
            typeof(DetalleServicioCuenta).GetProperty("CuentaServicioId")!.SetValue(d2, cuentaId);
            typeof(DetalleServicioCuenta).GetProperty("CuentaServicioId")!.SetValue(d3, cuentaId);
            typeof(DetalleServicioCuenta).GetProperty("CuentaServicioId")!.SetValue(d4, cuentaId);

            // CuentaPorCobrar creada anteriormente cuando la cuenta solo tenía $450 con un abono de $100
            var ar = new CuentaPorCobrar(cuentaId, pacienteId, 450m, 100m);

            var cxcList = new List<CuentaPorCobrar> { ar }.BuildMockDbSet();
            var pacientesList = new List<PacienteAdmision> { paciente }.BuildMockDbSet();
            var cuentasList = new List<CuentaServicios> { cuenta }.BuildMockDbSet();
            var conveniosList = new List<SeguroConvenio>().BuildMockDbSet();
            var recibosList = new List<ReciboFactura>().BuildMockDbSet();
            var detallesList = new List<DetalleServicioCuenta> { d1, d2, d3, d4 }.BuildMockDbSet();
            var detallesPagoList = new List<DetallePago>().BuildMockDbSet();

            mockContext.Setup(c => c.CuentasPorCobrar).Returns(cxcList.Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesList.Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasList.Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(conveniosList.Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(recibosList.Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detallesList.Object);
            mockContext.Setup(c => c.DetallesPago).Returns(detallesPagoList.Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(new List<ResponsableIngreso>().BuildMockDbSet().Object);

            var handler = new GetPendingARQueryHandler(mockContext.Object);
            var query = new GetPendingARQuery();

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert: MontoTotal debe ser $522 (el total actual acumulado) y SaldoPendiente $422 (522 - 100)
            Assert.NotNull(result);
            Assert.Single(result);
            Assert.Equal(522m, result[0].MontoTotal);
            Assert.Equal(422m, result[0].SaldoPendiente);
            Assert.Equal(4, result[0].Conceptos.Count);
        }

        [Fact]
        public async Task CloseAccountCommandHandler_Should_Update_Existing_CuentaPorCobrar_Instead_Of_Adding_Duplicate()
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
            var cuentaId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, "Hospitalizacion");
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
            cuenta.AgregarServicio(Guid.NewGuid(), "Habitacion", new ServicioItemPrecios(500m, 0m, 1m));

            // CuentaPorCobrar preexistente (por ejemplo, de un abono anterior de $100)
            var arExistente = new CuentaPorCobrar(cuentaId, pacienteId, 500m, 100m);
            var arList = new List<CuentaPorCobrar> { arExistente };
            var arDbSet = arList.BuildMockDbSet();
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(arDbSet.Object);

            var cuentasList = new List<CuentaServicios> { cuenta }.BuildMockDbSet();
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasList.Object);

            var metodoEfectivo = new CatalogoMetodoPago("Efectivo USD", "EFECTIVO_USD", 1);
            var metodosDbSet = new List<CatalogoMetodoPago> { metodoEfectivo }.BuildMockDbSet();
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(metodosDbSet.Object);

            // Recibo previo del primer abono ($100)
            var montosPrevios = new ReciboFacturaMontos(36.5m, 500m, 0m);
            var reciboPrevio = new ReciboFactura(cuentaId, pacienteId, null, montosPrevios, EstadoConstants.Borrador, "REC-PREV-01");
            reciboPrevio.AgregarDetallePago("EFECTIVO_USD", metodoEfectivo.Id, "REF-1", 100m, 100m, 1m, Guid.NewGuid());
            var recibosList = new List<ReciboFactura> { reciboPrevio }.BuildMockDbSet();
            mockContext.Setup(c => c.RecibosFactura).Returns(recibosList.Object);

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

            // Segundo abono de $150
            var command = new CloseAccountCommand
            {
                CuentaId = cuenta.Id,
                TasaCambio = 36.5m,
                UsuarioCajero = "cajero",
                UsuarioId = Guid.NewGuid().ToString(),
                MantenerCuentaAbierta = true,
                Pagos = new List<DetallePagoDto>
                {
                    new DetallePagoDto
                    {
                        MetodoPago = "EFECTIVO_USD",
                        MontoAbonadoMoneda = 150m,
                        EquivalenteAbonadoBase = 150m,
                        ReferenciaBancaria = "REF-2"
                    }
                }
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            // NUNCA debe haber llamado a Add para CuentasPorCobrar
            mockContext.Verify(c => c.CuentasPorCobrar.Add(It.IsAny<CuentaPorCobrar>()), Times.Never);

            // El arExistente debe haberse actualizado con los montos acumulados:
            // Total: 500m, Total Pagado: 100m previo + 150m actual = 250m.
            Assert.Equal(500m, arExistente.MontoTotalBase);
            Assert.Equal(250m, arExistente.MontoPagadoBase);
            Assert.Equal(250m, arExistente.SaldoPendienteBase);
            Assert.Equal(EstadoConstants.Parcial, arExistente.Estado);
        }

        [Fact]
        public async Task GetPendingARQueryHandler_Should_Project_MostrarEnCompromiso_In_Conceptos()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-99999999", "JULIO GONZALEZ", "04140000000");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuentaId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, "Emergencia");
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            var detalle1 = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "COMPRESA PARA LAPARATOMIA SUMEDIB",
                new ServicioItemPrecios(10m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioTexto: "Insumo", MostrarEnCompromiso: false)
            );
            typeof(DetalleServicioCuenta).GetProperty("CuentaServicioId")!.SetValue(detalle1, cuentaId);

            var detalle2 = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "CONSULTA CARDIOLOGIA",
                new ServicioItemPrecios(60m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioTexto: "Consulta", MostrarEnCompromiso: true)
            );
            typeof(DetalleServicioCuenta).GetProperty("CuentaServicioId")!.SetValue(detalle2, cuentaId);

            var ar = new CuentaPorCobrar(cuentaId, pacienteId, 70m, 0m);

            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { ar }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { cuenta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(new List<SeguroConvenio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta> { detalle1, detalle2 }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesPago).Returns(new List<DetallePago>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(new List<ResponsableIngreso>().BuildMockDbSet().Object);

            var handler = new GetPendingARQueryHandler(mockContext.Object);
            var query = new GetPendingARQuery();

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            var pendingAR = Assert.Single(result);
            Assert.Equal(2, pendingAR.Conceptos.Count);

            var conceptoInsumo = pendingAR.Conceptos.First(c => c.Descripcion.Contains("COMPRESA"));
            var conceptoConsulta = pendingAR.Conceptos.First(c => c.Descripcion.Contains("CARDIOLOGIA"));

            Assert.False(conceptoInsumo.MostrarEnCompromiso);
            Assert.True(conceptoConsulta.MostrarEnCompromiso);
        }

        [Fact]
        public async Task GetPendingARQueryHandler_Should_Project_ResponsableIngreso_When_Exists()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var pacienteId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-12345678", "Juan Perez", "04141234567", 101);
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(pacienteId, "Emergencia");
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            var ar = new CuentaPorCobrar(cuentaId, pacienteId, 100m, 0m);

            var responsable = new ResponsableIngreso(
                cuentaId,
                "Elena Rivas",
                "V-19888777",
                "Madre",
                "0424-5551122",
                "0273-5510099",
                "Barinas Centro",
                true,
                true
            );

            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { ar }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { cuenta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(new List<SeguroConvenio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesPago).Returns(new List<DetallePago>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(new List<ResponsableIngreso> { responsable }.BuildMockDbSet().Object);

            var handler = new GetPendingARQueryHandler(mockContext.Object);
            var query = new GetPendingARQuery();

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            var item = Assert.Single(result);
            Assert.Equal("Elena Rivas", item.ResponsableNombre);
            Assert.Equal("V-19888777", item.ResponsableCedula);
            Assert.Equal("Madre", item.ResponsableParentesco);
            Assert.Equal("0424-5551122", item.ResponsableTelefono);
            Assert.Equal("Barinas Centro", item.ResponsableDireccion);
        }
    }
}
