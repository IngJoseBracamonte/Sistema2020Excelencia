using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class ControlCitasHonorarioTests
    {
        [Fact]
        public async Task Handle_ProcedimientoCobrado800ConHonorario200_RetornaHonorario200YNo800()
        {
            // Arrange: Caso reportado — Dra. Ivonne Zea / Julio González: cobrado $800, honorario $200
            var especialidad = new Especialidad("Cirugía General");
            var medico = new Medico("DRA. IVONNE ZEA", especialidad.Id, honorarioBase: 60m, telefono: "04141234567");
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);

            var paciente = new PacienteAdmision("27655085", "JULIO GONZALEZ", "5779238");
            var cuentaId = Guid.NewGuid();
            var fechaCita = new DateTime(2026, 12, 14, 16, 5, 0, DateTimeKind.Unspecified);

            var cita = new CitaMedica(medico.Id, paciente.Id, cuentaId, fechaCita, "Procedimiento");
            typeof(CitaMedica).GetProperty(nameof(CitaMedica.Medico))?.SetValue(cita, medico);

            var detalleProcedimiento = new DetalleServicioCuenta(
                cuentaId,
                Guid.NewGuid(),
                "CIRUGIA MENOR / PROCEDIMIENTO",
                new ServicioItemPrecios(Precio: 800m, Honorario: 200m, Cantidad: 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            detalleProcedimiento.AsignarMedicoResponsable(medico.Id, 200m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(new List<CitaMedica> { cita }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta> { detalleProcedimiento }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(new List<SeguroConvenio>().BuildMockDbSet().Object);

            var handler = new GetControlCitasQueryHandler(mockContext.Object);

            // Act
            var result = await handler.Handle(new GetControlCitasQuery { Date = new DateTime(2026, 12, 14) }, CancellationToken.None);

            // Assert
            var row = Assert.Single(result);
            Assert.Equal(800m, row.MontoUSD);
            Assert.Equal(200m, row.MontoHonorario);
        }

        [Fact]
        public async Task Handle_DetalleSinHonorarioExplicito_UsaHonorarioBaseDelMedicoEnParidadConCalculoHonorarios()
        {
            // Arrange
            var especialidad = new Especialidad("Cirugía General");
            var medico = new Medico("DRA. IVONNE ZEA", especialidad.Id, honorarioBase: 200m, telefono: "04141234567");
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);

            var paciente = new PacienteAdmision("27655085", "JULIO GONZALEZ", "5779238");
            var cuentaId = Guid.NewGuid();
            var fechaCita = new DateTime(2026, 12, 14, 16, 5, 0, DateTimeKind.Unspecified);

            var cita = new CitaMedica(medico.Id, paciente.Id, cuentaId, fechaCita, "Consulta");
            typeof(CitaMedica).GetProperty(nameof(CitaMedica.Medico))?.SetValue(cita, medico);

            var detalle = new DetalleServicioCuenta(
                cuentaId,
                Guid.NewGuid(),
                "PAQUETE PROCEDIMIENTO",
                new ServicioItemPrecios(Precio: 800m, Honorario: 0m, Cantidad: 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            detalle.AsignarMedicoResponsable(medico.Id, 0m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(new List<CitaMedica> { cita }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta> { detalle }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(new List<SeguroConvenio>().BuildMockDbSet().Object);

            var handler = new GetControlCitasQueryHandler(mockContext.Object);

            // Act
            var result = await handler.Handle(new GetControlCitasQuery { Date = new DateTime(2026, 12, 14) }, CancellationToken.None);

            // Assert
            var row = Assert.Single(result);
            Assert.Equal(800m, row.MontoUSD);
            Assert.Equal(200m, row.MontoHonorario);
        }

        [Fact]
        public async Task Handle_CuentaConDetalleAsignadoAlMedicoYServicioSinMedico_NoSumaElServicioNoAsignado()
        {
            // Arrange
            var especialidad = new Especialidad("Cirugía General");
            var medico = new Medico("DRA. IVONNE ZEA", especialidad.Id, honorarioBase: 60m, telefono: "04141234567");
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);

            var paciente = new PacienteAdmision("15546944", "RODOLFO JESUS PARRA ZERPA", "04168691883");
            var cuentaId = Guid.NewGuid();
            var fechaCita = new DateTime(2026, 12, 14, 14, 48, 0, DateTimeKind.Unspecified);

            var cita = new CitaMedica(medico.Id, paciente.Id, cuentaId, fechaCita, "Cirugía");
            typeof(CitaMedica).GetProperty(nameof(CitaMedica.Medico))?.SetValue(cita, medico);

            var detalleAsignado = new DetalleServicioCuenta(
                cuentaId,
                Guid.NewGuid(),
                "CIRUGIA PRINCIPAL",
                new ServicioItemPrecios(Precio: 800m, Honorario: 200m, Cantidad: 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            detalleAsignado.AsignarMedicoResponsable(medico.Id, 200m);

            var detalleSinMedico = new DetalleServicioCuenta(
                cuentaId,
                Guid.NewGuid(),
                "DERECHO DE QUIROFANO",
                new ServicioItemPrecios(Precio: 620m, Honorario: 0m, Cantidad: 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(new List<CitaMedica> { cita }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta> { detalleAsignado, detalleSinMedico }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(new List<SeguroConvenio>().BuildMockDbSet().Object);

            var handler = new GetControlCitasQueryHandler(mockContext.Object);

            // Act
            var result = await handler.Handle(new GetControlCitasQuery { Date = new DateTime(2026, 12, 14) }, CancellationToken.None);

            // Assert
            var row = Assert.Single(result);
            Assert.Equal(800m, row.MontoUSD);
            Assert.Equal(200m, row.MontoHonorario);
        }

        [Fact]
        public async Task Handle_ProcedimientoConMultiplesMedicosResponsables_RetornaHonorarioPropioDelMedico()
        {
            // Arrange
            var especialidad = new Especialidad("Cirugía General");
            var medico = new Medico("DRA. IVONNE ZEA", especialidad.Id, honorarioBase: 60m, telefono: "04141234567");
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);

            var otroMedicoId = Guid.NewGuid();
            var paciente = new PacienteAdmision("27655085", "JULIO GONZALEZ", "5779238");
            var cuentaId = Guid.NewGuid();
            var fechaCita = new DateTime(2026, 12, 14, 16, 5, 0, DateTimeKind.Unspecified);

            var cita = new CitaMedica(medico.Id, paciente.Id, cuentaId, fechaCita, "Cirugía");
            typeof(CitaMedica).GetProperty(nameof(CitaMedica.Medico))?.SetValue(cita, medico);

            var detalleCirugia = new DetalleServicioCuenta(
                cuentaId,
                Guid.NewGuid(),
                "CIRUGIA COMPLEJA",
                new ServicioItemPrecios(Precio: 800m, Honorario: 500m, Cantidad: 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            detalleCirugia.AgregarMedicoResponsable(medico.Id, "Cirujano Principal", 200m);
            detalleCirugia.AgregarMedicoResponsable(otroMedicoId, "Anestesiólogo", 300m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(new List<CitaMedica> { cita }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta> { detalleCirugia }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(new List<SeguroConvenio>().BuildMockDbSet().Object);

            var handler = new GetControlCitasQueryHandler(mockContext.Object);

            // Act
            var result = await handler.Handle(new GetControlCitasQuery { Date = new DateTime(2026, 12, 14) }, CancellationToken.None);

            // Assert
            var row = Assert.Single(result);
            Assert.Equal(800m, row.MontoUSD);
            Assert.Equal(200m, row.MontoHonorario);
        }
    }
}
