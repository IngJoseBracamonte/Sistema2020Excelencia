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
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class CrearOrdenCirugiaCommandHandlerTests
    {
        private readonly Mock<IApplicationDbContext> _mockContext;
        private readonly Mock<ILogger<CrearOrdenCirugiaCommandHandler>> _mockLogger;
        private readonly Mock<ICurrentUserService> _mockCurrentUser;
        private readonly CrearOrdenCirugiaCommandHandler _handler;

        public CrearOrdenCirugiaCommandHandlerTests()
        {
            _mockContext = new Mock<IApplicationDbContext>();
            _mockLogger = new Mock<ILogger<CrearOrdenCirugiaCommandHandler>>();
            _mockCurrentUser = new Mock<ICurrentUserService>();
            _mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            _handler = new CrearOrdenCirugiaCommandHandler(
                _mockContext.Object,
                _mockLogger.Object,
                _mockCurrentUser.Object);
        }

        [Fact]
        public async Task Handle_Should_ThrowInvalidOperationException_When_PacienteDoesNotExist()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var pacientesDbSet = new List<PacienteAdmision>().BuildMockDbSet();
            _mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesDbSet.Object);

            var command = new CrearOrdenCirugiaCommand
            {
                PacienteId = pacienteId,
                DescripcionCirugia = "Hernioplastia Inguinal",
                PrecioBaseUsd = 600m
            };

            // Act & Assert
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _handler.Handle(command, CancellationToken.None));

            Assert.Contains("El paciente seleccionado no existe", ex.Message);
        }

        [Fact]
        public async Task Handle_Should_ReuseExistingOpenAccount_When_Available()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-12345678", "Juan Pérez", "0414-1234567");
            typeof(PacienteAdmision).GetProperty(nameof(PacienteAdmision.Id))!.SetValue(paciente, pacienteId);

            var pacientesDbSet = new List<PacienteAdmision> { paciente }.BuildMockDbSet();
            _mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesDbSet.Object);

            var cuentaExistente = new CuentaServicios(pacienteId, "Hospitalizacion");
            var cuentasDbSet = new List<CuentaServicios> { cuentaExistente }.BuildMockDbSet();
            _mockContext.Setup(c => c.CuentasServicios).Returns(cuentasDbSet.Object);

            var medicosDbSet = new List<Medico>().BuildMockDbSet();
            _mockContext.Setup(c => c.Medicos).Returns(medicosDbSet.Object);

            var especialidadesDbSet = new List<Especialidad>().BuildMockDbSet();
            _mockContext.Setup(c => c.Especialidades).Returns(especialidadesDbSet.Object);

            var requisitosDbSet = new List<RequisitoCirugia>().BuildMockDbSet();
            _mockContext.Setup(c => c.RequisitosCirugia).Returns(requisitosDbSet.Object);

            OrdenCirugia? ordenCreada = null;
            var ordenesDbSet = new List<OrdenCirugia>().BuildMockDbSet();
            _mockContext.Setup(c => c.OrdenesCirugia).Returns(ordenesDbSet.Object);
            _mockContext.Setup(c => c.OrdenesCirugia.Add(It.IsAny<OrdenCirugia>()))
                .Callback<OrdenCirugia>(o => ordenCreada = o);

            var command = new CrearOrdenCirugiaCommand
            {
                PacienteId = pacienteId,
                MedicoId = Guid.NewGuid(),
                DescripcionCirugia = "Laparoscopia Diagnóstica",
                PrecioBaseUsd = 750m,
                FechaHoraProgramada = DateTime.UtcNow.AddDays(2)
            };

            // Act
            var result = await _handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotEqual(Guid.Empty, result);
            Assert.NotNull(ordenCreada);
            Assert.Equal(cuentaExistente.Id, ordenCreada.CuentaServicioId);
            Assert.Equal(pacienteId, ordenCreada.PacienteId);
            Assert.Equal("Laparoscopia Diagnóstica", ordenCreada.DescripcionCirugia);
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Handle_Should_CreateNewAccount_When_NoAccountExists()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-87654321", "María Gómez", "0424-9876543");
            typeof(PacienteAdmision).GetProperty(nameof(PacienteAdmision.Id))!.SetValue(paciente, pacienteId);

            var pacientesDbSet = new List<PacienteAdmision> { paciente }.BuildMockDbSet();
            _mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesDbSet.Object);

            var cuentasDbSet = new List<CuentaServicios>().BuildMockDbSet();
            _mockContext.Setup(c => c.CuentasServicios).Returns(cuentasDbSet.Object);

            CuentaServicios? nuevaCuenta = null;
            _mockContext.Setup(c => c.CuentasServicios.Add(It.IsAny<CuentaServicios>()))
                .Callback<CuentaServicios>(c => nuevaCuenta = c);

            var medicosDbSet = new List<Medico>().BuildMockDbSet();
            _mockContext.Setup(c => c.Medicos).Returns(medicosDbSet.Object);

            var especialidadesDbSet = new List<Especialidad>().BuildMockDbSet();
            _mockContext.Setup(c => c.Especialidades).Returns(especialidadesDbSet.Object);

            var requisitosDbSet = new List<RequisitoCirugia>().BuildMockDbSet();
            _mockContext.Setup(c => c.RequisitosCirugia).Returns(requisitosDbSet.Object);

            var ordenesDbSet = new List<OrdenCirugia>().BuildMockDbSet();
            _mockContext.Setup(c => c.OrdenesCirugia).Returns(ordenesDbSet.Object);

            var command = new CrearOrdenCirugiaCommand
            {
                PacienteId = pacienteId,
                MedicoId = Guid.NewGuid(),
                DescripcionCirugia = "Apendicectomía",
                PrecioBaseUsd = 900m,
                FechaHoraProgramada = DateTime.UtcNow.AddDays(1)
            };

            // Act
            var result = await _handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotEqual(Guid.Empty, result);
            Assert.NotNull(nuevaCuenta);
            Assert.Equal(pacienteId, nuevaCuenta.PacienteId);
            _mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2)); // 1 for cuenta, 1 for orden
        }

        [Fact]
        public async Task Handle_Should_AssignMainSurgeonAndActiveRequirements()
        {
            // Arrange
            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-11223344", "Carlos Ruiz", "0412-1122334");
            typeof(PacienteAdmision).GetProperty(nameof(PacienteAdmision.Id))!.SetValue(paciente, pacienteId);

            var pacientesDbSet = new List<PacienteAdmision> { paciente }.BuildMockDbSet();
            _mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesDbSet.Object);

            var cuentaExistente = new CuentaServicios(pacienteId, "Hospitalizacion");
            var cuentasDbSet = new List<CuentaServicios> { cuentaExistente }.BuildMockDbSet();
            _mockContext.Setup(c => c.CuentasServicios).Returns(cuentasDbSet.Object);

            var especialidadId = Guid.NewGuid();
            var medicoId = Guid.NewGuid();
            var medico = new Medico("Dr. Gregory House", especialidadId, 300m);
            typeof(Medico).GetProperty(nameof(Medico.Id))!.SetValue(medico, medicoId);

            var medicosDbSet = new List<Medico> { medico }.BuildMockDbSet();
            _mockContext.Setup(c => c.Medicos).Returns(medicosDbSet.Object);

            var req1 = new RequisitoCirugia("Consentimiento Informado", "Firma requerida", esActivo: true);
            var reqInactivo = new RequisitoCirugia("Requisito Obsoleto", "No usar", esActivo: false);
            var requisitosDbSet = new List<RequisitoCirugia> { req1, reqInactivo }.BuildMockDbSet();
            _mockContext.Setup(c => c.RequisitosCirugia).Returns(requisitosDbSet.Object);

            OrdenCirugia? ordenCreada = null;
            var ordenesDbSet = new List<OrdenCirugia>().BuildMockDbSet();
            _mockContext.Setup(c => c.OrdenesCirugia).Returns(ordenesDbSet.Object);
            _mockContext.Setup(c => c.OrdenesCirugia.Add(It.IsAny<OrdenCirugia>()))
                .Callback<OrdenCirugia>(o => ordenCreada = o);

            var command = new CrearOrdenCirugiaCommand
            {
                PacienteId = pacienteId,
                MedicoId = medicoId,
                DescripcionCirugia = "Colecistectomía",
                PrecioBaseUsd = 800m,
                FechaHoraProgramada = DateTime.UtcNow.AddHours(5)
            };

            // Act
            var result = await _handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotEqual(Guid.Empty, result);
            Assert.NotNull(ordenCreada);
            Assert.Single(ordenCreada.MedicosHonorarios);
            Assert.Equal(medicoId, ordenCreada.MedicosHonorarios.First().MedicoId);
            Assert.Equal(especialidadId, ordenCreada.MedicosHonorarios.First().EspecialidadId);
            Assert.Single(ordenCreada.Requisitos);
            Assert.Equal(req1.Id, ordenCreada.Requisitos.First().RequisitoCirugiaId);
        }
    }
}
