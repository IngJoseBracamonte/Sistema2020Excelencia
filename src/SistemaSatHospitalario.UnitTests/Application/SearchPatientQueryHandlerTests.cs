using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Legacy;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class SearchPatientQueryHandlerTests
    {
        private readonly Mock<IApplicationDbContext> _mockContext;
        private readonly Mock<ILegacyLabRepository> _mockLegacyRepo;
        private readonly Mock<ILogger<SearchPatientQueryHandler>> _mockLogger;

        public SearchPatientQueryHandlerTests()
        {
            _mockContext = new Mock<IApplicationDbContext>();
            _mockLegacyRepo = new Mock<ILegacyLabRepository>();
            _mockLogger = new Mock<ILogger<SearchPatientQueryHandler>>();
        }

        [Fact]
        public async Task Handle_ShouldReturnNativePatient_When_PatientExistsInNativeDb_And_NotInLegacy()
        {
            // Arrange
            var term = "24556681";
            var nativePatient = new PacienteAdmision(
                cedulaPasaporte: "24556681",
                nombreCorto: "JOSE GREGORIO BRACAMONTE GIL",
                telefonoContact: "04121234567",
                idLegacy: null,
                fechaNacimiento: new DateTime(1995, 8, 10),
                direccion: "Calle Principal"
            );

            var pacientesList = new List<PacienteAdmision> { nativePatient }.BuildMockDbSet();
            _mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesList.Object);

            _mockLegacyRepo
                .Setup(r => r.SearchPatientsLimitedAsync(term, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DatosPersonalesLegacy>());

            var handler = new SearchPatientQueryHandler(_mockContext.Object, _mockLegacyRepo.Object, _mockLogger.Object);

            // Act
            var result = await handler.Handle(new SearchPatientQuery { SearchTerm = term }, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Single(result);
            var found = result[0];
            Assert.Equal("24556681", found.Cedula);
            Assert.Equal("JOSE GREGORIO BRACAMONTE GIL", found.Nombre);
            Assert.Equal(nativePatient.Id, found.Id);
            Assert.Equal("Nativo", found.Source);
        }

        [Fact]
        public async Task Handle_ShouldDeduplicate_When_PatientExistsInBothLegacyAndNative()
        {
            // Arrange
            var term = "24556681";
            var legacyId = 777;

            var nativePatient = new PacienteAdmision(
                cedulaPasaporte: "24556681",
                nombreCorto: "JOSE GREGORIO BRACAMONTE GIL",
                telefonoContact: "04121234567",
                idLegacy: legacyId,
                fechaNacimiento: new DateTime(1995, 8, 10),
                direccion: "Calle Principal"
            );

            var legacyPatient = new DatosPersonalesLegacy
            {
                IdPersona = legacyId,
                Cedula = "24556681",
                Nombre = "JOSE GREGORIO",
                Apellidos = "BRACAMONTE GIL",
                Fecha = "1995-08-10",
                Celular = "04121234567"
            };

            var pacientesList = new List<PacienteAdmision> { nativePatient }.BuildMockDbSet();
            _mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesList.Object);

            _mockLegacyRepo
                .Setup(r => r.SearchPatientsLimitedAsync(term, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DatosPersonalesLegacy> { legacyPatient });

            var handler = new SearchPatientQueryHandler(_mockContext.Object, _mockLegacyRepo.Object, _mockLogger.Object);

            // Act
            var result = await handler.Handle(new SearchPatientQuery { SearchTerm = term }, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Single(result); // Exactamente 1, sin duplicar
            Assert.Equal("24556681", result[0].Cedula);
            Assert.Equal(legacyId, result[0].IdPacienteLegacy);
            Assert.Equal(nativePatient.Id, result[0].Id);
        }

        [Fact]
        public async Task Handle_ShouldReturnLegacyPatientWithOnboarding_When_PatientOnlyInLegacy()
        {
            // Arrange
            var term = "12345678";
            var legacyId = 888;

            var legacyPatient = new DatosPersonalesLegacy
            {
                IdPersona = legacyId,
                Cedula = "12345678",
                Nombre = "MARIA",
                Apellidos = "PEREZ",
                Fecha = "1990-01-01",
                Celular = "04149998877",
                Direccion = "Av. Bolivar"
            };

            var pacientesList = new List<PacienteAdmision>().BuildMockDbSet();
            _mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesList.Object);

            _mockLegacyRepo
                .Setup(r => r.SearchPatientsLimitedAsync(term, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DatosPersonalesLegacy> { legacyPatient });

            var handler = new SearchPatientQueryHandler(_mockContext.Object, _mockLegacyRepo.Object, _mockLogger.Object);

            // Act
            var result = await handler.Handle(new SearchPatientQuery { SearchTerm = term }, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Single(result);
            Assert.Equal("12345678", result[0].Cedula);
            Assert.Equal(legacyId, result[0].IdPacienteLegacy);
            Assert.Equal("Legacy", result[0].Source);
            _mockContext.Verify(c => c.PacientesAdmision.AddAsync(It.IsAny<PacienteAdmision>(), It.IsAny<CancellationToken>()), Times.Once);
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Handle_ShouldFindPatient_When_SearchTermContainsDotsOrDashes()
        {
            // Arrange
            var rawTerm = "24.556.681";
            var nativePatient = new PacienteAdmision(
                cedulaPasaporte: "24556681",
                nombreCorto: "JOSE GREGORIO BRACAMONTE GIL",
                telefonoContact: "04121234567"
            );

            var pacientesList = new List<PacienteAdmision> { nativePatient }.BuildMockDbSet();
            _mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesList.Object);

            _mockLegacyRepo
                .Setup(r => r.SearchPatientsLimitedAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DatosPersonalesLegacy>());

            var handler = new SearchPatientQueryHandler(_mockContext.Object, _mockLegacyRepo.Object, _mockLogger.Object);

            // Act
            var result = await handler.Handle(new SearchPatientQuery { SearchTerm = rawTerm }, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Single(result);
            Assert.Equal("24556681", result[0].Cedula);
        }
    }
}
