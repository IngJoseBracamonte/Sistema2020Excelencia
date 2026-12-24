using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Strategies;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using SistemaSatHospitalario.Core.Application.Common.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class SyncCarritoCommandHandlerTests
    {
        private readonly Mock<IBillingRepository> _mockBillingRepo;
        private readonly Mock<IApplicationDbContext> _mockContext;
        private readonly Mock<ILegacyLabRepository> _mockLegacyLabRepo;
        private readonly Mock<IHonorariumMapperService> _mockMapperService;
        private readonly Mock<IInventoryService> _mockInventoryService;
        private readonly Mock<ILogger<SyncCarritoCommandHandler>> _mockLogger;
        private readonly Mock<ICurrentUserService> _mockUserService;

        public SyncCarritoCommandHandlerTests()
        {
            _mockBillingRepo = new Mock<IBillingRepository>();
            _mockContext = new Mock<IApplicationDbContext>();
            _mockLegacyLabRepo = new Mock<ILegacyLabRepository>();
            _mockMapperService = new Mock<IHonorariumMapperService>();
            _mockInventoryService = new Mock<IInventoryService>();
            _mockLogger = new Mock<ILogger<SyncCarritoCommandHandler>>();
            _mockUserService = new Mock<ICurrentUserService>();

            _mockUserService.Setup(u => u.UserId).Returns(Guid.NewGuid());
        }

        private static DbSet<T> CreateMockDbSet<T>(List<T> sourceList) where T : class
        {
            return sourceList.BuildMockDbSet().Object;
        }

        [Fact]
        public async Task Handle_WhenDoctorSlotOccupied_ShouldShiftMinuteAndSucceed()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var medicoId = Guid.NewGuid();
            var servicioId = Guid.NewGuid();
            var horaCita = new DateTime(2026, 9, 19, 8, 30, 0);

            var serverTimeProvider = new Mock<IServerTimeProvider>();
            serverTimeProvider
                .Setup(provider => provider.GetNowAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(DateTime.SpecifyKind(horaCita, DateTimeKind.Unspecified));

            var paciente = new PacienteAdmision("V-24556681", "JOSE BRACAMONTE", "04141234567");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(pacienteId, "Particular", null, null, null, null, _mockUserService.Object.UserId);
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            var servicioClinico = new ServicioClinico("MED-001", "CONSULTA MEDICA GENERAL", 50m, "Consulta")
            {
                Category = SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Consultation
            };
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(servicioClinico, servicioId);

            var especialidadId = Guid.NewGuid();
            var medico = new Medico("DR. LOPEZ", especialidadId, 20m, "04141112233");
            typeof(Medico).GetProperty("Id")!.SetValue(medico, medicoId);
            servicioClinico.SetEspecialidad(especialidadId);

            _mockContext.Setup(c => c.PacientesAdmision).Returns(CreateMockDbSet(new List<PacienteAdmision> { paciente }));
            _mockContext.Setup(c => c.ServiciosClinicos).Returns(CreateMockDbSet(new List<ServicioClinico> { servicioClinico }));
            _mockContext.Setup(c => c.Medicos).Returns(CreateMockDbSet(new List<Medico> { medico }));
            _mockContext.Setup(c => c.CitasMedicas).Returns(CreateMockDbSet(new List<CitaMedica>()));
            _mockContext.Setup(c => c.AreasClinicas).Returns(CreateMockDbSet(new List<AreaClinica>()));
            _mockContext.Setup(c => c.Insumos).Returns(CreateMockDbSet(new List<Insumo>()));
            _mockContext.Setup(c => c.Sedes).Returns(CreateMockDbSet(new List<Sede>()));
            _mockContext.Setup(c => c.ConvenioPerfilPrecios).Returns(CreateMockDbSet(new List<ConvenioPerfilPrecio>()));

            _mockBillingRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuentaId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(cuenta);

            // Simular que a las 08:30 está ocupado, pero a las 08:31 está libre
            _mockBillingRepo.Setup(r => r.ExisteCitaSimultaneaAsync(medicoId, It.Is<DateTime>(d => d.Minute == 30), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            _mockBillingRepo.Setup(r => r.ExisteCitaSimultaneaAsync(medicoId, It.Is<DateTime>(d => d.Minute == 31), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            var handler = new SyncCarritoCommandHandler(
                _mockBillingRepo.Object,
                _mockContext.Object,
                _mockLegacyLabRepo.Object,
                _mockMapperService.Object,
                _mockInventoryService.Object,
                _mockLogger.Object,
                _mockUserService.Object,
                serverTimeProvider: serverTimeProvider.Object);

            var command = new SyncCarritoCommand
            {
                PacienteId = pacienteId,
                CuentaId = cuentaId,
                TipoIngreso = "Particular",
                IsPrivilegedUser = true,
                Items = new List<ServicioCarritoDto>
                {
                    new ServicioCarritoDto
                    {
                        ServicioId = servicioId.ToString(),
                        Descripcion = "CONSULTA MEDICA GENERAL",
                        Precio = 50m,
                        Cantidad = 1,
                        TipoServicio = "Consulta",
                        MedicoId = medicoId,
                        HoraCita = null
                    }
                }
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(cuentaId, result.CuentaId);
            _mockBillingRepo.Verify(r => r.AgregarCitaMedicaAsync(
                It.Is<CitaMedica>(c => c.HoraPautada.Minute == 31 && c.MedicoId == medicoId),
                It.IsAny<CancellationToken>()), Times.Once);
            serverTimeProvider.Verify(provider => provider.GetNowAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Handle_WhenCitaAlreadyExistsForSameAccountAndDoctor_ShouldSkipDuplicateWithoutThrowing()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var medicoId = Guid.NewGuid();
            var servicioId = Guid.NewGuid();
            var horaCita = new DateTime(2026, 9, 19, 8, 30, 0);

            var paciente = new PacienteAdmision("V-24556681", "JOSE BRACAMONTE", "04141234567");
            typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, pacienteId);

            var cuenta = new CuentaServicios(pacienteId, "Particular", null, null, null, null, _mockUserService.Object.UserId);
            typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);

            var servicioClinico = new ServicioClinico("MED-001", "CONSULTA MEDICA GENERAL", 50m, "Consulta")
            {
                Category = SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Consultation
            };
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(servicioClinico, servicioId);

            var especialidadId = Guid.NewGuid();
            var medico = new Medico("DR. LOPEZ", especialidadId, 20m, "04141112233");
            typeof(Medico).GetProperty("Id")!.SetValue(medico, medicoId);
            servicioClinico.SetEspecialidad(especialidadId);

            // Cita preexistente en la misma cuenta y mismo médico
            var citaExistente = new CitaMedica(medicoId, pacienteId, cuentaId, horaCita, "Ya registrada");

            _mockContext.Setup(c => c.PacientesAdmision).Returns(CreateMockDbSet(new List<PacienteAdmision> { paciente }));
            _mockContext.Setup(c => c.ServiciosClinicos).Returns(CreateMockDbSet(new List<ServicioClinico> { servicioClinico }));
            _mockContext.Setup(c => c.Medicos).Returns(CreateMockDbSet(new List<Medico> { medico }));
            _mockContext.Setup(c => c.CitasMedicas).Returns(CreateMockDbSet(new List<CitaMedica> { citaExistente }));
            _mockContext.Setup(c => c.AreasClinicas).Returns(CreateMockDbSet(new List<AreaClinica>()));
            _mockContext.Setup(c => c.Insumos).Returns(CreateMockDbSet(new List<Insumo>()));
            _mockContext.Setup(c => c.Sedes).Returns(CreateMockDbSet(new List<Sede>()));
            _mockContext.Setup(c => c.ConvenioPerfilPrecios).Returns(CreateMockDbSet(new List<ConvenioPerfilPrecio>()));

            _mockBillingRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuentaId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(cuenta);

            var handler = new SyncCarritoCommandHandler(
                _mockBillingRepo.Object,
                _mockContext.Object,
                _mockLegacyLabRepo.Object,
                _mockMapperService.Object,
                _mockInventoryService.Object,
                _mockLogger.Object,
                _mockUserService.Object);

            var command = new SyncCarritoCommand
            {
                PacienteId = pacienteId,
                CuentaId = cuentaId,
                TipoIngreso = "Particular",
                IsPrivilegedUser = true,
                Items = new List<ServicioCarritoDto>
                {
                    new ServicioCarritoDto
                    {
                        ServicioId = servicioId.ToString(),
                        Descripcion = "CONSULTA MEDICA GENERAL",
                        Precio = 50m,
                        Cantidad = 1,
                        TipoServicio = "Consulta",
                        MedicoId = medicoId,
                        HoraCita = horaCita
                    }
                }
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            _mockBillingRepo.Verify(r => r.AgregarCitaMedicaAsync(It.IsAny<CitaMedica>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
