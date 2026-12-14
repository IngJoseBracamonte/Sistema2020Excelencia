using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Application.Common.Strategies;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class EmergenciaHospitalizacionPagoSinAltaTests
    {
        [Fact]
        public async Task CloseAccount_EmergenciaPago100PorCientoSinConfirmarEgreso_MantieneCuentaAbiertaYCamaOcupada()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var sedeId = Guid.NewGuid();
            var cama = new AreaClinica(sedeId, "EMER-01", "Cama Emergencia 01", esAreaAdmision: true);
            cama.MarcarComoOcupada();

            var paciente = new PacienteAdmision("V-20111222", "CARLOS MENDOZA", "04141112233");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(
                pacienteId: pacienteId,
                tipoIngreso: EstadoConstants.Emergencia,
                areaClinicaId: cama.Id);

            cuenta.AgregarServicio(
                Guid.NewGuid(),
                "ATENCION EMERGENCIA + OXIGENOTERAPIA",
                new ServicioItemPrecios(100m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico, TipoServicioTexto: "Emergencia"));

            var recibosList = new List<ReciboFactura>();
            var mockRecibosDbSet = recibosList.BuildMockDbSet();
            var mockCuentasDbSet = new List<CuentaServicios> { cuenta }.BuildMockDbSet();
            var mockAreasDbSet = new List<AreaClinica> { cama }.BuildMockDbSet();
            var mockCxcDbSet = new List<CuentaPorCobrar>().BuildMockDbSet();
            var metodoUsd = new CatalogoMetodoPago("Efectivo USD", "EFECTIVO_USD", 1);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasServicios).Returns(mockCuentasDbSet.Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago> { metodoUsd }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(mockRecibosDbSet.Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(mockCxcDbSet.Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(mockAreasDbSet.Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockBillingRepo = new Mock<IBillingRepository>();
            var mockLegacyRepo = new Mock<ILegacyLabRepository>();
            var mockCajaRepo = new Mock<ICajaAdministrativaRepository>();
            var mockLogger = new Mock<ILegacyErrorReportingService>();
            var mockOrdenExterna = new Mock<IOrdenExternaService>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new CloseAccountCommandHandler(
                mockContext.Object,
                mockLegacyRepo.Object,
                mockCajaRepo.Object,
                mockBillingRepo.Object,
                mockLogger.Object,
                mockOrdenExterna.Object,
                mockCurrentUser.Object);

            // Act: Incluso con MantenerCuentaAbierta = false y pago del 100%, sin ConfirmarEgresoDefinitivo la cuenta sigue ABIERTA
            var result = await handler.Handle(new CloseAccountCommand
            {
                CuentaId = cuenta.Id,
                TasaCambio = 400m,
                UsuarioCajero = "cajero1",
                UsuarioId = Guid.NewGuid().ToString(),
                MantenerCuentaAbierta = false,
                ConfirmarEgresoDefinitivo = false,
                CerrarConSaldoPendiente = false,
                Pagos = new List<DetallePagoDto>
                {
                    new()
                    {
                        MetodoPago = "EFECTIVO_USD",
                        ReferenciaBancaria = "EF-001",
                        MontoAbonadoMoneda = 100m,
                        EquivalenteAbonadoBase = 100m
                    }
                }
            }, CancellationToken.None);

            // Assert
            Assert.True(cuenta.EstaAbierta);
            Assert.Equal(EstadoCuentaConstants.AbiertaId, cuenta.EstadoId);
            Assert.Equal(EstadoUbicacion.Ocupada, cama.Estado);
            mockBillingRepo.Verify(
                r => r.ForzarCierreCuentaAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
                Times.Never);
            mockRecibosDbSet.Verify(r => r.Add(It.IsAny<ReciboFactura>()), Times.Once);
            Assert.Contains("ABIERTA", result.Mensaje, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task CargarServicioACuenta_LuegoDePago100PorCientoEnCuentaAbierta_TransicionaCxCDeCobradaAParcialSinError()
        {
            // Arrange: Cuenta Hospitalización abierta cuya CxC previa quedó Cobrada tras pagar el 100% inicial ($100)
            var pacienteId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var servicioExtraId = Guid.NewGuid();

            var paciente = new PacienteAdmision("V-25999888", "ANA TORRES", "04241234567");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(pacienteId, EstadoConstants.Hospitalizacion);
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            cuenta.AgregarServicio(
                Guid.NewGuid(),
                "DIA HOSPITALIZACION",
                new ServicioItemPrecios(100m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico, TipoServicioTexto: "Hospitalizacion"));

            var arExistente = new CuentaPorCobrar(cuentaId, pacienteId, 100m, 100m);
            Assert.Equal(EstadoConstants.Cobrada, arExistente.Estado);

            var servicioExtra = new ServicioClinico("SER-EXTRA", "CONSULTA DE SEGUIMIENTO", 50m, "Medico")
            {
                TipoServicioId = TipoServicioConstants.Medico
            };
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(servicioExtra, servicioExtraId);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosClinicos).Returns(new List<ServicioClinico> { servicioExtra }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.OrdenesImagenes).Returns(new List<OrdenImagen>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Insumos).Returns(new List<Insumo>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Medicos).Returns(new List<Medico>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.HonorariosMedicosServicios).Returns(new List<HonorarioMedicoServicio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.LogsAsignacionHonorario).Returns(new List<LogAsignacionHonorario>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { arExistente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ConfiguracionGeneral).Returns(new List<ConfiguracionGeneral>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockBillingRepo = new Mock<IBillingRepository>();
            mockBillingRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuentaId, It.IsAny<CancellationToken>())).ReturnsAsync(cuenta);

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

            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new CargarServicioACuentaCommandHandler(
                mockBillingRepo.Object,
                new Mock<IOrdenExternaService>().Object,
                mockContext.Object,
                new Mock<IHonorariumMapperService>().Object,
                new Mock<IInventoryService>().Object,
                new Mock<ILegacyLabRepository>().Object,
                new Mock<Microsoft.Extensions.Logging.ILogger<CargarServicioACuentaCommandHandler>>().Object,
                mockCurrentUser.Object,
                new Mock<IAreaClinicaValidationService>().Object,
                mockStrategyFactory.Object);

            // Act
            await handler.Handle(new CargarServicioACuentaCommand
            {
                CuentaId = cuentaId,
                PacienteId = pacienteId,
                TipoIngreso = EstadoConstants.Hospitalizacion,
                ServicioId = servicioExtraId.ToString(),
                Descripcion = "CONSULTA DE SEGUIMIENTO",
                Precio = 50m,
                Honorario = 0m,
                Cantidad = 1m,
                TipoServicio = "Medico",
                OrigenCarga = "Enfermeria"
            }, CancellationToken.None);

            // Assert
            Assert.Equal(150m, arExistente.MontoTotalBase);
            Assert.Equal(100m, arExistente.MontoPagadoBase);
            Assert.Equal(50m, arExistente.SaldoPendienteBase);
            Assert.Equal(EstadoConstants.Parcial, arExistente.Estado);
        }

        [Fact]
        public async Task CloseAccount_EmergenciaConfirmarEgresoDefinitivo_LuegoDePago100PorCiento_CierraCuentaLiberaCamaYNoDuplicaRecibo()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var sedeId = Guid.NewGuid();
            var cama = new AreaClinica(sedeId, "HOSP-05", "Habitación 05", esAreaAdmision: true);
            cama.MarcarComoOcupada();

            var paciente = new PacienteAdmision("V-30123456", "LUISA RAMIREZ", "04121234567");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(
                pacienteId: pacienteId,
                tipoIngreso: EstadoConstants.Hospitalizacion,
                areaClinicaId: cama.Id);

            cuenta.AgregarServicio(
                Guid.NewGuid(),
                "ATENCION PISO",
                new ServicioItemPrecios(100m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico, TipoServicioTexto: "Hospitalizacion"));

            // Recibo previo ya registrado en caja por el 100% ($100)
            var reciboPrevio = new ReciboFactura(
                cuenta.Id,
                pacienteId,
                Guid.NewGuid(),
                new ReciboFacturaMontos(400m, 100m, 0m),
                EstadoConstants.Borrador,
                "COMP-0001");
            reciboPrevio.AgregarDetallePago("EFECTIVO_USD", Guid.NewGuid(), "EF-100", 100m, 100m, 1m, Guid.NewGuid());

            var mockRecibosDbSet = new List<ReciboFactura> { reciboPrevio }.BuildMockDbSet();
            var mockCuentasDbSet = new List<CuentaServicios> { cuenta }.BuildMockDbSet();
            var mockAreasDbSet = new List<AreaClinica> { cama }.BuildMockDbSet();
            var mockCxcDbSet = new List<CuentaPorCobrar>().BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasServicios).Returns(mockCuentasDbSet.Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(mockRecibosDbSet.Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(mockCxcDbSet.Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(mockAreasDbSet.Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockBillingRepo = new Mock<IBillingRepository>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new CloseAccountCommandHandler(
                mockContext.Object,
                new Mock<ILegacyLabRepository>().Object,
                new Mock<ICajaAdministrativaRepository>().Object,
                mockBillingRepo.Object,
                new Mock<ILegacyErrorReportingService>().Object,
                new Mock<IOrdenExternaService>().Object,
                mockCurrentUser.Object);

            // Act: Egreso definitivo sin pagos adicionales
            var result = await handler.Handle(new CloseAccountCommand
            {
                CuentaId = cuenta.Id,
                TasaCambio = 400m,
                UsuarioCajero = "cajero1",
                UsuarioId = Guid.NewGuid().ToString(),
                MantenerCuentaAbierta = false,
                ConfirmarEgresoDefinitivo = true,
                DestinoPaciente = "Alta Médica",
                Pagos = new List<DetallePagoDto>()
            }, CancellationToken.None);

            // Assert
            Assert.False(cuenta.EstaAbierta);
            Assert.Equal(EstadoCuentaConstants.FacturadaId, cuenta.EstadoId);
            Assert.Equal(EstadoUbicacion.Disponible, cama.Estado);
            mockBillingRepo.Verify(
                r => r.ForzarCierreCuentaAsync(cuenta.Id, It.IsAny<DateTime>(), "Alta Médica", null, It.IsAny<CancellationToken>()),
                Times.Once);
            mockRecibosDbSet.Verify(r => r.Add(It.IsAny<ReciboFactura>()), Times.Never);
            Assert.Equal(reciboPrevio.Id, result.ReciboId);
        }

        [Fact]
        public async Task CloseAccount_ParticularAmbulatorioPago100PorCiento_CierraAutomaticamente()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-11223344", "PEDRO PICO", "04141112233");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(pacienteId, EstadoConstants.Particular);
            cuenta.AgregarServicio(
                Guid.NewGuid(),
                "CONSULTA EXTERNA",
                new ServicioItemPrecios(60m, 40m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico, TipoServicioTexto: "Medico"));

            var metodoUsd = new CatalogoMetodoPago("Efectivo USD", "EFECTIVO_USD", 1);
            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { cuenta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago> { metodoUsd }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockBillingRepo = new Mock<IBillingRepository>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new CloseAccountCommandHandler(
                mockContext.Object,
                new Mock<ILegacyLabRepository>().Object,
                new Mock<ICajaAdministrativaRepository>().Object,
                mockBillingRepo.Object,
                new Mock<ILegacyErrorReportingService>().Object,
                new Mock<IOrdenExternaService>().Object,
                mockCurrentUser.Object);

            // Act
            await handler.Handle(new CloseAccountCommand
            {
                CuentaId = cuenta.Id,
                TasaCambio = 400m,
                UsuarioCajero = "cajero1",
                UsuarioId = Guid.NewGuid().ToString(),
                ConfirmarEgresoDefinitivo = false,
                Pagos = new List<DetallePagoDto>
                {
                    new()
                    {
                        MetodoPago = "EFECTIVO_USD",
                        ReferenciaBancaria = "EF-060",
                        MontoAbonadoMoneda = 60m,
                        EquivalenteAbonadoBase = 60m
                    }
                }
            }, CancellationToken.None);

            // Assert
            Assert.False(cuenta.EstaAbierta);
            Assert.Equal(EstadoCuentaConstants.FacturadaId, cuenta.EstadoId);
            mockBillingRepo.Verify(
                r => r.ForzarCierreCuentaAsync(cuenta.Id, It.IsAny<DateTime>(), null, null, It.IsAny<CancellationToken>()),
                Times.Once);
        }
    }
}
