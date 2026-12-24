using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class SetEspecialidadConsultaDefaultCommandHandlerTests
    {
        [Fact]
        public async Task Handle_WhenConsultationIsValid_SavesDefaultAndAssignsServiceSpecialty()
        {
            var specialty = new Especialidad("Ginecología");
            var consultation = new ServicioClinico("CONS-GIN", "Consulta Ginecología", 20m, "CONSULTA");
            var specialties = new List<Especialidad> { specialty }.BuildMockDbSet();
            var services = new List<ServicioClinico> { consultation }.BuildMockDbSet();
            var context = new Mock<IApplicationDbContext>();
            context.Setup(c => c.Especialidades).Returns(specialties.Object);
            context.Setup(c => c.ServiciosClinicos).Returns(services.Object);
            context.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
            var handler = new SetEspecialidadConsultaDefaultCommandHandler(context.Object);
            var result = await handler.Handle(new SetEspecialidadConsultaDefaultCommand
            { EspecialidadId = specialty.Id, ServicioId = consultation.Id }, CancellationToken.None);
            Assert.True(result.Success);
            Assert.Equal(consultation.Id, specialty.ServicioConsultaDefaultId);
            Assert.Equal(specialty.Id, consultation.EspecialidadId);
            context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Handle_WhenServiceBelongsToAnotherSpecialty_ReturnsConflictWithoutSaving()
        {
            var specialty = new Especialidad("Ginecología");
            var other = new Especialidad("Cardiología");
            var consultation = new ServicioClinico("CONS-CARD", "Consulta Cardiología", 20m, "CONSULTA");
            consultation.SetEspecialidad(other.Id);
            var specialties = new List<Especialidad> { specialty, other }.BuildMockDbSet();
            var services = new List<ServicioClinico> { consultation }.BuildMockDbSet();
            var context = new Mock<IApplicationDbContext>();
            context.Setup(c => c.Especialidades).Returns(specialties.Object);
            context.Setup(c => c.ServiciosClinicos).Returns(services.Object);
            var handler = new SetEspecialidadConsultaDefaultCommandHandler(context.Object);
            var result = await handler.Handle(new SetEspecialidadConsultaDefaultCommand
            { EspecialidadId = specialty.Id, ServicioId = consultation.Id }, CancellationToken.None);
            Assert.False(result.Success);
            Assert.Equal(SetEspecialidadConsultaDefaultErrorCode.ServicioAssignedToAnotherEspecialidad, result.ErrorCode);
            context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Handle_WhenServiceIsNotAConsultation_RejectsIt()
        {
            var specialty = new Especialidad("Ginecología");
            var lab = new ServicioClinico("LAB-001", "Hemograma", 10m, "Laboratorio");
            var specialties = new List<Especialidad> { specialty }.BuildMockDbSet();
            var services = new List<ServicioClinico> { lab }.BuildMockDbSet();
            var context = new Mock<IApplicationDbContext>();
            context.Setup(c => c.Especialidades).Returns(specialties.Object);
            context.Setup(c => c.ServiciosClinicos).Returns(services.Object);
            var handler = new SetEspecialidadConsultaDefaultCommandHandler(context.Object);
            var result = await handler.Handle(new SetEspecialidadConsultaDefaultCommand
            { EspecialidadId = specialty.Id, ServicioId = lab.Id }, CancellationToken.None);
            Assert.False(result.Success);
            Assert.Equal(SetEspecialidadConsultaDefaultErrorCode.ServicioNotConsultation, result.ErrorCode);
            context.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
