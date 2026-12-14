using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Application.Common.Strategies;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using SistemaSatHospitalario.Infrastructure.Hubs;
using SistemaSatHospitalario.Infrastructure.Integration;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class RxOrdenesInformeTests
    {
        [Fact]
        public async Task CargarServicioACuenta_AlAgregarInformeDespuesDeRx_ActualizaOrdenImagenConInforme()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var rxServiceId = Guid.NewGuid();
            var informeServiceId = Guid.NewGuid();
            var radiologoId = Guid.NewGuid();

            var paciente = new PacienteAdmision("V-15222333", "JULIO GONZALEZ", "04141234567");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(pacienteId, "Particular", null, null, null, null, Guid.NewGuid());
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            var rxServicio = new ServicioClinico("RX-001", "RX TORAX PA", 30m, "RX")
            {
                TipoServicioId = TipoServicioConstants.RX
            };
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(rxServicio, rxServiceId);

            // Informe configurado con EsServicioInforme = true (incluso si TipoServicioId quedó en Medico=1)
            var informeServicio = new ServicioClinico("S006", "INFORME MEDICO ESPECIALIZADO", 20m, "MEDICO")
            {
                TipoServicioId = TipoServicioConstants.Medico,
                EsServicioInforme = true
            };
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(informeServicio, informeServiceId);

            var ordenExistente = new OrdenImagen(cuentaId, pacienteId, "JULIO GONZALEZ", "RX TORAX PA", "RX")
            {
                RequiereInforme = false
            };

            // 1. Simulamos que el estudio RX ya fue agregado previamente a la cuenta abierta
            var rxDetalle = cuenta.AgregarServicio(
                rxServiceId,
                "RX TORAX PA",
                new ServicioItemPrecios(30m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.RX, TipoServicioTexto: "RX"));

            var ordenesList = new List<OrdenImagen> { ordenExistente };
            var detallesList = new List<DetalleServicioCuenta> { rxDetalle };

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosClinicos).Returns(new List<ServicioClinico> { rxServicio, informeServicio }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.OrdenesImagenes).Returns(ordenesList.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detallesList.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Insumos).Returns(new List<Insumo>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Medicos).Returns(new List<Medico>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.HonorariosMedicosServicios).Returns(new List<HonorarioMedicoServicio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.LogsAsignacionHonorario).Returns(new List<LogAsignacionHonorario>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ConfiguracionGeneral).Returns(new List<ConfiguracionGeneral>().BuildMockDbSet().Object);

            var mockBillingRepo = new Mock<IBillingRepository>();
            mockBillingRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuentaId, It.IsAny<CancellationToken>())).ReturnsAsync(cuenta);

            var mockExterna = new Mock<IOrdenExternaService>();
            var mockMapper = new Mock<IHonorariumMapperService>();
            var mockInventory = new Mock<IInventoryService>();
            var mockLegacy = new Mock<ILegacyLabRepository>();
            var mockLogger = new Mock<ILogger<CargarServicioACuentaCommandHandler>>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());
            var mockAreaValidation = new Mock<IAreaClinicaValidationService>();

            var mockStrategy = new Mock<IServiceLoadingStrategy>();
            mockStrategy.Setup(s => s.ExecuteAsync(
                It.IsAny<CargarServicioACuentaCommand>(),
                It.IsAny<CuentaServicios>(),
                It.IsAny<PacienteAdmision>(),
                It.IsAny<DetalleServicioCuenta>(),
                It.IsAny<ServicioClinico>(),
                It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

            var mockStrategyFactory = new Mock<IServiceLoadingStrategyFactory>();
            mockStrategyFactory.Setup(f => f.GetStrategy(It.IsAny<string>(), It.IsAny<ServicioClinico>())).Returns(mockStrategy.Object);

            var handler = new CargarServicioACuentaCommandHandler(
                mockBillingRepo.Object,
                mockExterna.Object,
                mockContext.Object,
                mockMapper.Object,
                mockInventory.Object,
                mockLegacy.Object,
                mockLogger.Object,
                mockCurrentUser.Object,
                mockAreaValidation.Object,
                mockStrategyFactory.Object);

            // Act: Cargar el Informe Médico Especializado en la misma cuenta
            var result = await handler.Handle(new CargarServicioACuentaCommand
            {
                CuentaId = cuentaId,
                PacienteId = pacienteId,
                TipoIngreso = "Particular",
                ServicioId = informeServiceId.ToString(),
                Descripcion = "INFORME MEDICO ESPECIALIZADO",
                Precio = 20m,
                Honorario = 15m,
                Cantidad = 1m,
                TipoServicio = "MEDICO",
                MedicoId = radiologoId
            }, CancellationToken.None);

            // Assert
            var informeCargado = cuenta.Detalles.Single(d => d.Id == result.DetalleId);
            Assert.Equal(TipoServicioConstants.Informe, informeCargado.TipoServicioId);
            Assert.Equal(rxDetalle.Id, informeCargado.DetallePadreId);
            Assert.True(ordenExistente.RequiereInforme);

            mockExterna.Verify(e => e.EnviarOrdenRXAsync(
                cuentaId,
                pacienteId,
                "RX TORAX PA",
                It.IsAny<string>(),
                It.IsAny<CancellationToken>(),
                true,
                radiologoId,
                rxDetalle.Id), Times.Once);
        }

        [Fact]
        public async Task CloseAccount_ConDosOrdenesRx_UnaConInformeYOtraSinInforme_DistingueRequiereInforme()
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
            var paciente = new PacienteAdmision("V-12345678", "MARIA PEREZ", "04141234567");
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);

            var doctorId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, "Particular");

            var rxConInforme = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "RX TORAX PA",
                new ServicioItemPrecios(30m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.RX, TipoServicioTexto: EstadoConstants.RX));
            rxConInforme.LimpiarMedicoResponsable();

            var rxSinInforme = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "RX RODILLA AP",
                new ServicioItemPrecios(25m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.RX, TipoServicioTexto: EstadoConstants.RX));
            rxSinInforme.LimpiarMedicoResponsable();

            var informeDetalle = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "INFORME MEDICO ESPECIALIZADO",
                new ServicioItemPrecios(20m, 15m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Informe, TipoServicioTexto: TipoServicioConstants.InformeString));
            informeDetalle.AsignarMedicoResponsable(doctorId, 15m);
            informeDetalle.AsignarDetallePadre(rxConInforme.Id);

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
                mockCurrentUser.Object);

            // Act
            await handler.Handle(new CloseAccountCommand
            {
                CuentaId = cuenta.Id,
                TasaCambio = 850m,
                UsuarioCajero = "cajero1",
                UsuarioId = Guid.NewGuid().ToString(),
                CerrarConSaldoPendiente = true,
                Pagos = new List<DetallePagoDto>()
            }, CancellationToken.None);

            // Assert: RX TORAX PA -> requiereInforme = true; RX RODILLA AP -> requiereInforme = false (con DetalleServicioId 1-a-1)
            mockOrdenExterna.Verify(o => o.EnviarOrdenRXAsync(
                cuenta.Id,
                pacienteId,
                "RX TORAX PA",
                It.IsAny<string>(),
                It.IsAny<CancellationToken>(),
                true,
                doctorId,
                rxConInforme.Id), Times.Once);

            mockOrdenExterna.Verify(o => o.EnviarOrdenRXAsync(
                cuenta.Id,
                pacienteId,
                "RX RODILLA AP",
                It.IsAny<string>(),
                It.IsAny<CancellationToken>(),
                false,
                null,
                rxSinInforme.Id), Times.Once);
        }

        [Fact]
        public async Task OrdenExternaService_AlActualizarOrdenExistenteConInforme_EmiteStatusStringYRequiereInformeTrue()
        {
            // Arrange
            var cuentaId = Guid.NewGuid();
            var pacienteId = Guid.NewGuid();
            var orden = new OrdenImagen(cuentaId, pacienteId, "PEDRO GOMEZ", "RX COLUMNA LUMBAR", "RX")
            {
                RequiereInforme = false
            };

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.OrdenesImagenes).Returns(new List<OrdenImagen> { orden }.BuildMockDbSet().Object);

            var paciente = new PacienteAdmision("V-99887766", "PEDRO GOMEZ", "04241112233");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            object? capturedPayload = null;
            var mockClientProxy = new Mock<IClientProxy>();
            mockClientProxy
                .Setup(p => p.SendCoreAsync("ReceiveTicketUpdate", It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
                .Callback<string, object[], CancellationToken>((_, args, _) => capturedPayload = args.FirstOrDefault())
                .Returns(Task.CompletedTask);

            var mockClients = new Mock<IHubClients>();
            mockClients.Setup(c => c.All).Returns(mockClientProxy.Object);

            var mockHub = new Mock<IHubContext<DashboardHub>>();
            mockHub.Setup(h => h.Clients).Returns(mockClients.Object);

            var service = new OrdenExternaService(
                new Mock<ILogger<OrdenExternaService>>().Object,
                mockHub.Object,
                mockContext.Object);

            // Act
            await service.EnviarOrdenRXAsync(cuentaId, pacienteId, "RX COLUMNA LUMBAR", "PEDRO GOMEZ", CancellationToken.None, requiereInforme: true);

            // Assert
            Assert.True(orden.RequiereInforme);
            Assert.NotNull(capturedPayload);

            var payloadType = capturedPayload!.GetType();
            var statusProp = payloadType.GetProperty("status", BindingFlags.Public | BindingFlags.Instance);
            var reqInfProp = payloadType.GetProperty("requiereInforme", BindingFlags.Public | BindingFlags.Instance);

            Assert.Equal("Pendiente", statusProp?.GetValue(capturedPayload));
            Assert.Equal(true, reqInfProp?.GetValue(capturedPayload));
        }

        [Fact]
        public async Task ImagingLoadingStrategy_SeguroRxSinInforme_NoAutoInyectaInformeNiInflaMonto()
        {
            // Arrange: Caso reportado por Julio González — RX Tórax ($60) por Seguro (PDVSA) SIN informe
            var pacienteId = Guid.NewGuid();
            var rxServiceId = Guid.NewGuid();
            var informeServiceId = Guid.NewGuid();

            var paciente = new PacienteAdmision("27655085", "JULIO GONZALEZ", "04141234567");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(pacienteId, EstadoConstants.Seguro, convenioId: 77);

            var rxServicio = new ServicioClinico("RX-TORAX", "RX TORAX PA", 60m, "RX")
            {
                TipoServicioId = TipoServicioConstants.RX,
                ServicioInformeId = informeServiceId
            };
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(rxServicio, rxServiceId);

            var informeServicio = new ServicioClinico("S006", "INFORME MEDICO ESPECIALIZADO", 15m, "INFORME")
            {
                TipoServicioId = TipoServicioConstants.Informe,
                EsServicioInforme = true,
                HonorarioBase = 10m
            };
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(informeServicio, informeServiceId);

            var rxDetalle = cuenta.AgregarServicio(
                rxServiceId,
                "RX TORAX PA",
                new ServicioItemPrecios(60m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.RX, TipoServicioTexto: "RX"));

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.ServiciosClinicos).Returns(new List<ServicioClinico> { rxServicio, informeServicio }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.OrdenesImagenes).Returns(new List<OrdenImagen>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta> { rxDetalle }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockExterna = new Mock<IOrdenExternaService>();
            var mockMediator = new Mock<MediatR.IMediator>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var strategy = new ImagingLoadingStrategy(mockExterna.Object, mockContext.Object, mockMediator.Object, mockCurrentUser.Object);

            // Act
            await strategy.ExecuteAsync(new CargarServicioACuentaCommand
            {
                PacienteId = pacienteId,
                TipoIngreso = EstadoConstants.Seguro,
                ConvenioId = 77,
                ServicioId = rxServiceId.ToString(),
                Descripcion = "RX TORAX PA",
                Precio = 60m,
                Honorario = 0m,
                Cantidad = 1m,
                TipoServicio = "RX",
                RequiereInforme = false
            }, cuenta, paciente, rxDetalle, rxServicio, CancellationToken.None);

            // Assert: No debe haber inyectado ningún ítem de Informe ($15); total debe seguir siendo exactamente $60.00
            Assert.Single(cuenta.Detalles);
            Assert.Equal(60m, cuenta.CalcularTotal());
            Assert.Equal(0m, rxDetalle.Honorario);
            Assert.Null(rxDetalle.MedicoResponsableId);

            mockExterna.Verify(e => e.EnviarOrdenRXAsync(
                cuenta.Id,
                pacienteId,
                "RX TORAX PA",
                It.IsAny<string>(),
                It.IsAny<CancellationToken>(),
                false,
                null,
                rxDetalle.Id), Times.Once);
        }

        [Fact]
        public async Task OrdenExternaService_SeisRxIgualesConUnSoloInforme_CreaSeisOrdenesIndependientesYSoloUnaConInforme()
        {
            // Arrange: 6 estudios RX con la MISMA descripción (ej. distintas zonas) donde solo la #3 lleva Informe
            var cuentaId = Guid.NewGuid();
            var pacienteId = Guid.NewGuid();
            var radiologoId = Guid.NewGuid();

            var ordenesList = new List<OrdenImagen>();
            var mockContext = new Mock<IApplicationDbContext>();

            void RefreshOrdenesDbSet()
            {
                var setMock = ordenesList.BuildMockDbSet();
                setMock.Setup(d => d.Add(It.IsAny<OrdenImagen>()))
                    .Callback<OrdenImagen>(entity =>
                    {
                        entity.Id = ordenesList.Count + 1;
                        ordenesList.Add(entity);
                        RefreshOrdenesDbSet();
                    });
                mockContext.Setup(c => c.OrdenesImagenes).Returns(setMock.Object);
            }
            RefreshOrdenesDbSet();

            var paciente = new PacienteAdmision("27655085", "JULIO GONZALEZ", "04141234567");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockClientProxy = new Mock<IClientProxy>();
            mockClientProxy
                .Setup(p => p.SendCoreAsync("ReceiveTicketUpdate", It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            var mockClients = new Mock<IHubClients>();
            mockClients.Setup(c => c.All).Returns(mockClientProxy.Object);
            var mockHub = new Mock<IHubContext<DashboardHub>>();
            mockHub.Setup(h => h.Clients).Returns(mockClients.Object);

            var service = new OrdenExternaService(
                new Mock<ILogger<OrdenExternaService>>().Object,
                mockHub.Object,
                mockContext.Object);

            var detalleIds = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToList();

            // Act: Enviar las 6 órdenes RX (solo índice 2 requiere informe)
            for (int i = 0; i < 6; i++)
            {
                bool llevaInforme = i == 2;
                await service.EnviarOrdenRXAsync(
                    cuentaId,
                    pacienteId,
                    "RX EXTREMIDAD SIMPLE",
                    "JULIO GONZALEZ",
                    CancellationToken.None,
                    requiereInforme: llevaInforme,
                    medicoInterpreteId: llevaInforme ? radiologoId : null,
                    detalleServicioId: detalleIds[i]);
            }

            // Assert: Exactamente 6 órdenes independientes, 1 CON INFORME (la #3) y 5 SIN INFORME
            Assert.Equal(6, ordenesList.Count);
            Assert.Equal(1, ordenesList.Count(o => o.RequiereInforme));
            Assert.Equal(5, ordenesList.Count(o => !o.RequiereInforme));

            var ordenConInforme = Assert.Single(ordenesList, o => o.RequiereInforme);
            Assert.Equal(detalleIds[2], ordenConInforme.DetalleServicioId);
            Assert.Equal(radiologoId, ordenConInforme.MedicoInterpreteId);
        }
    }
}
