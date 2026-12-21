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
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Application.Common.Strategies;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class HonorariosCatalogoServiciosTests
    {
        [Theory]
        [InlineData("RX-TORAX", "RX TORAX", 8, 2, 10, 2)]
        [InlineData("RX-CADERA", "RX CADERA", 10, 3, 13, 3)]
        [InlineData("RX-SIN-HON", "RX TORAX SIN HONORARIO", 60, 0, 60, 0)]
        public async Task CargarServicioACuenta_EstudioImagen_RespetaHonorarioConfiguradoEnCatalogo(
            string codigo,
            string nombre,
            decimal precioBase,
            decimal honorarioBase,
            decimal precioEsperado,
            decimal honorarioEsperado)
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var servicioId = Guid.NewGuid();

            var paciente = new PacienteAdmision("V-20111222", "PACIENTE PRUEBA", "04141112222");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(pacienteId, "Particular", null, null, null, null, Guid.NewGuid());
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            var servicio = new ServicioClinico(codigo, nombre, precioBase, "RX")
            {
                TipoServicioId = TipoServicioConstants.RX,
                HonorarioBase = honorarioBase
            };
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(servicio, servicioId);

            var mockBillingRepo = new Mock<IBillingRepository>();
            mockBillingRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuentaId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(cuenta);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosClinicos).Returns(new List<ServicioClinico> { servicio }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { cuenta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Insumos).Returns(new List<Insumo>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.HonorariosMedicosServicios).Returns(new List<HonorarioMedicoServicio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.HonorariosConfig).Returns(new List<HonorarioConfig>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.PreciosServicioConvenio).Returns(new List<PrecioServicioConvenio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.OrdenesImagenes).Returns(new List<OrdenImagen>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Medicos).Returns(new List<Medico>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.LogsAsignacionHonorario).Returns(new List<LogAsignacionHonorario>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ConfiguracionGeneral).Returns(new List<ConfiguracionGeneral>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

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
                new Mock<IOrdenExternaService>().Object,
                mockContext.Object,
                new Mock<IHonorariumMapperService>().Object,
                new Mock<IInventoryService>().Object,
                new Mock<ILegacyLabRepository>().Object,
                new Mock<ILogger<CargarServicioACuentaCommandHandler>>().Object,
                mockCurrentUser.Object,
                new Mock<IAreaClinicaValidationService>().Object,
                mockStrategyFactory.Object);

            // Act: enviar precio base y honorario 0 (simulando selección de catálogo)
            var result = await handler.Handle(new CargarServicioACuentaCommand
            {
                CuentaId = cuentaId,
                PacienteId = pacienteId,
                TipoIngreso = "Particular",
                ServicioId = servicioId.ToString(),
                Descripcion = nombre,
                Precio = precioBase,
                Honorario = 0m,
                Cantidad = 1m,
                TipoServicio = "IMAGENOLOGIA"
            }, CancellationToken.None);

            // Assert
            var detalle = cuenta.Detalles.Single(d => d.Id == result.DetalleId);
            Assert.Equal(precioEsperado, detalle.Precio);
            Assert.Equal(honorarioEsperado, detalle.Honorario);
        }
    }
}
