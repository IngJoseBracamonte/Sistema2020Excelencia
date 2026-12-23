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
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class ConsultaDespuesDeTresRxTests
    {
        [Fact]
        public async Task CargarServicioACuenta_TresRxDiferentesYConsultaTraumatologica_DebeCargarTodosSinError()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var medicoId = Guid.NewGuid();
            var rx1Id = Guid.NewGuid();
            var rx2Id = Guid.NewGuid();
            var rx3Id = Guid.NewGuid();
            var consultaId = Guid.NewGuid();

            var paciente = new PacienteAdmision("V-20555111", "PACIENTE TRAUMA", "04145551111");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(pacienteId, "Particular", null, null, null, null, Guid.NewGuid());
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            var medico = new Medico("DR. TRAUMATOLOGO", Guid.NewGuid(), 30m);
            typeof(Medico).GetProperty("Id")!.SetValue(medico, medicoId);

            var rx1 = new ServicioClinico("RX-TORAX", "RX TORAX", 15m, "RX") { TipoServicioId = TipoServicioConstants.RX };
            var rx2 = new ServicioClinico("RX-RODILLA", "RX RODILLA", 18m, "RX") { TipoServicioId = TipoServicioConstants.RX };
            var rx3 = new ServicioClinico("RX-COLUMNA", "RX COLUMNA", 20m, "RX") { TipoServicioId = TipoServicioConstants.RX };
            var consulta = new ServicioClinico("CONS-TRAUMA", "CONSULTA TRAUMATOLOGIA", 10m, "Medico") { TipoServicioId = TipoServicioConstants.Medico };
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(rx1, rx1Id);
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(rx2, rx2Id);
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(rx3, rx3Id);
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(consulta, consultaId);

            var citas = new List<CitaMedica>();

            var mockBillingRepo = new Mock<IBillingRepository>();
            mockBillingRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuentaId, It.IsAny<CancellationToken>())).ReturnsAsync(cuenta);
            mockBillingRepo.Setup(r => r.ExisteCitaSimultaneaAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
            mockBillingRepo.Setup(r => r.AgregarCitaMedicaAsync(It.IsAny<CitaMedica>(), It.IsAny<CancellationToken>()))
                .Callback<CitaMedica, CancellationToken>((c, _) => citas.Add(c))
                .Returns(Task.CompletedTask);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosClinicos).Returns(new List<ServicioClinico> { rx1, rx2, rx3, consulta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { cuenta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Insumos).Returns(new List<Insumo>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Medicos).Returns(new List<Medico> { medico }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CitasMedicas).Returns(citas.BuildMockDbSet().Object);
            mockContext.Setup(c => c.OrdenesImagenes).Returns(new List<OrdenImagen>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.HonorariosMedicosServicios).Returns(new List<HonorarioMedicoServicio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.HonorariosConfig).Returns(new List<HonorarioConfig>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.PreciosServicioConvenio).Returns(new List<PrecioServicioConvenio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.LogsAsignacionHonorario).Returns(new List<LogAsignacionHonorario>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ConfiguracionGeneral).Returns(new List<ConfiguracionGeneral>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new CargarServicioACuentaCommandHandler(
                mockBillingRepo.Object,
                new Mock<IOrdenExternaService>().Object,
                mockContext.Object,
                new Mock<IHonorariumMapperService>().Object,
                new Mock<IInventoryService>().Object,
                new Mock<ILegacyLabRepository>().Object,
                new Mock<ILogger<CargarServicioACuentaCommandHandler>>().Object,
                mockCurrentUser.Object,
                new Mock<IAreaClinicaValidationService>().Object);

            // Act: 3 RX diferentes + 1 Consulta Traumatológica con médico seleccionado
            await handler.Handle(new CargarServicioACuentaCommand { CuentaId = cuentaId, PacienteId = pacienteId, TipoIngreso = "Particular", ServicioId = rx1Id.ToString(), Descripcion = "RX TORAX", Precio = 15m, Honorario = 0m, Cantidad = 1m, TipoServicio = "RX" }, CancellationToken.None);
            await handler.Handle(new CargarServicioACuentaCommand { CuentaId = cuentaId, PacienteId = pacienteId, TipoIngreso = "Particular", ServicioId = rx2Id.ToString(), Descripcion = "RX RODILLA", Precio = 18m, Honorario = 0m, Cantidad = 1m, TipoServicio = "RX" }, CancellationToken.None);
            await handler.Handle(new CargarServicioACuentaCommand { CuentaId = cuentaId, PacienteId = pacienteId, TipoIngreso = "Particular", ServicioId = rx3Id.ToString(), Descripcion = "RX COLUMNA", Precio = 20m, Honorario = 0m, Cantidad = 1m, TipoServicio = "RX" }, CancellationToken.None);
            var resConsulta = await handler.Handle(new CargarServicioACuentaCommand
            {
                CuentaId = cuentaId,
                PacienteId = pacienteId,
                TipoIngreso = "Particular",
                ServicioId = consultaId.ToString(),
                Descripcion = "CONSULTA TRAUMATOLOGIA",
                Precio = 40m,
                Honorario = 30m,
                Cantidad = 1m,
                TipoServicio = "Medico",
                MedicoId = medicoId
            }, CancellationToken.None);

            // Assert
            Assert.Equal(4, cuenta.Detalles.Count);
            var detConsulta = cuenta.Detalles.Single(d => d.Id == resConsulta.DetalleId);
            Assert.Equal(40m, detConsulta.Precio);
            Assert.Equal(30m, detConsulta.Honorario);
            Assert.Equal(medicoId, detConsulta.MedicoResponsableId);
            Assert.Single(citas);
            Assert.Equal(medicoId, citas[0].MedicoId);
        }
    }
}
