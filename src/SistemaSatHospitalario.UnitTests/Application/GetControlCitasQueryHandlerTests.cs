using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class GetControlCitasQueryHandlerTests
    {
        [Fact]
        public async Task Handle_Should_CalculateOnlyConsultationAmount_AndExcludeOtherServicesLikeEcocardiograma()
        {
            // ARRANGE: Reproduce exactamente el caso de Alejandro González y Dr. Ángel Villasmil
            // donde la cuenta tiene una CONSULTA ($60) y un ECOCARDIOGRAMA ($70), sumando $130 en total.
            // Control de Citas DEBE reportar exclusivamente los $60 de la consulta médica.

            var especialidad = new Especialidad("Cirugía General");
            var medico = new Medico("DR. ANGEL VILLASMIL", especialidad.Id, honorarioBase: 60.00m, telefono: "04141234567");

            // Asignar navegación Especialidad mediante reflexión para simular Include EF Core
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);

            var paciente = new PacienteAdmision("27656986", "ALEJANDRO GONZALEZ", "04247654321");
            var cuentaId = Guid.NewGuid();
            var fechaCita = new DateTime(2026, 11, 2, 8, 30, 0, DateTimeKind.Unspecified);

            var cita = new CitaMedica(medico.Id, paciente.Id, cuentaId, fechaCita, "Consulta inicial");
            typeof(CitaMedica).GetProperty(nameof(CitaMedica.Medico))?.SetValue(cita, medico);

            // Detalle 1: Consulta médica ($60)
            var detalleConsulta = new DetalleServicioCuenta(
                cuentaId,
                Guid.NewGuid(),
                "CONSULTA CIRUGIA GENERAL",
                new ServicioItemPrecios(Precio: 60.00m, Honorario: 60.00m, Cantidad: 1.0m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico)
            );
            detalleConsulta.AsignarMedicoResponsable(medico.Id, 60.00m);

            // Detalle 2: Cirugía asignada al mismo médico ($400 de servicio, $200 de honorario).
            var detalleCirugia = new DetalleServicioCuenta(
                cuentaId,
                Guid.NewGuid(),
                "CIRUGIA / PROCEDIMIENTO QUIRURGICO",
                new ServicioItemPrecios(Precio: 400.00m, Honorario: 200.00m, Cantidad: 1.0m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Insumo)
            );
            detalleCirugia.AsignarMedicoResponsable(medico.Id, 200.00m);
            detalleCirugia.AgregarMedicoResponsable(medico.Id, "Cirujano Principal", 200.00m);
            typeof(DetalleServicioCuenta).GetProperty(nameof(DetalleServicioCuenta.FechaCarga))?.SetValue(
                detalleCirugia,
                TimeZoneInfo.ConvertTimeToUtc(
                    new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Unspecified),
                    TimeZoneInfo.Local));

            // Detalle 3: Insumo / Medicamento / Estudio diagnóstico adicional ($70).
            var detalleEco = new DetalleServicioCuenta(
                cuentaId,
                Guid.NewGuid(),
                "ECOCARDIOGRAMA",
                new ServicioItemPrecios(Precio: 70.00m, Honorario: 0.00m, Cantidad: 1.0m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Insumo)
            );

            var citasDb = new List<CitaMedica> { cita };
            var pacientesDb = new List<PacienteAdmision> { paciente };
            var detallesDb = new List<DetalleServicioCuenta> { detalleConsulta, detalleCirugia, detalleEco };
            var conveniosDb = new List<SeguroConvenio>();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(citasDb.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesDb.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detallesDb.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(conveniosDb.BuildMockDbSet().Object);

            var serverTimeProvider = new Mock<IServerTimeProvider>();
            serverTimeProvider
                .Setup(provider => provider.GetNowAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DateTime(2026, 11, 2, 8, 0, 0, DateTimeKind.Unspecified));

            var handler = new GetControlCitasQueryHandler(mockContext.Object, serverTimeProvider.Object);
            var query = new GetControlCitasQuery();

            // ACT
            var result = await handler.Handle(query, CancellationToken.None);

            // ASSERT
            Assert.NotNull(result);
            Assert.Single(result);

            var item = result[0];
            Assert.Equal("ALEJANDRO GONZALEZ", item.PacienteNombre);
            Assert.Equal("DR. ANGEL VILLASMIL", item.Medico);
            Assert.Equal("Cirugía General", item.Especialidad);
            Assert.Equal(fechaCita, item.Hora);

            // Consulta + cirugía del mismo médico; excluye el ecocardiograma sin relación.
            Assert.Equal(460.00m, item.MontoUSD);
            Assert.Equal(260.00m, item.MontoHonorario);
        }
 
        [Theory]
        [InlineData("Particular", null, true, "PARTICULAR")]
        [InlineData("Hospitalización", null, true, "HOSPITALIZACIÓN")]
        [InlineData("Emergencia", null, true, "EMERGENCIA")]
        [InlineData("Seguro", 77, true, "CONVENIO PRUEBA")]
        [InlineData("Seguro", null, true, "SEGURO")]
        [InlineData("Hospitalización", 77, true, "HOSPITALIZACIÓN / CONVENIO PRUEBA")]
        [InlineData("Emergencia", 77, true, "EMERGENCIA / CONVENIO PRUEBA")]
        [InlineData("Hospitalizacion", null, false, "HOSPITALIZACIÓN")]
        [InlineData("Emergencia", null, false, "EMERGENCIA")]
        [InlineData("Seguro", 77, false, "CONVENIO PRUEBA")]
        [InlineData("Seguro", null, false, "SEGURO")]
        [InlineData("UCI", null, true, "UCI")]
        public async Task Handle_Should_Build_FormaPago_From_TipoIngreso_And_Convenio(
            string tipoIngreso,
            int? convenioId,
            bool cargarTipoIngresoNav,
            string formaPagoEsperada)
        {
            // Arrange
            var especialidad = new Especialidad("Medicina General");
            var medico = new Medico("DR. PRUEBA", especialidad.Id, honorarioBase: 50m);
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);

            var paciente = new PacienteAdmision("12345678", "PACIENTE PRUEBA", "04140000000");
            var cuenta = new CuentaServicios(paciente.Id, tipoIngreso, convenioId);

            if (cargarTipoIngresoNav)
            {
                var tipoIngresoNav = new TipoIngreso(
                    cuenta.TipoIngresoId,
                    tipoIngreso.ToUpperInvariant(),
                    tipoIngreso);
                typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.TipoIngresoNav))?.SetValue(cuenta, tipoIngresoNav);
            }

            var cita = new CitaMedica(
                medico.Id,
                paciente.Id,
                cuenta.Id,
                new DateTime(2026, 11, 2, 9, 0, 0, DateTimeKind.Unspecified));
            typeof(CitaMedica).GetProperty(nameof(CitaMedica.Medico))?.SetValue(cita, medico);
            typeof(CitaMedica).GetProperty(nameof(CitaMedica.CuentaServicio))?.SetValue(cita, cuenta);

            var convenios = new List<SeguroConvenio>();
            if (convenioId.HasValue)
            {
                var convenio = new SeguroConvenio("CONVENIO PRUEBA", null, null, null, null);
                typeof(SeguroConvenio).GetProperty(nameof(SeguroConvenio.Id))?.SetValue(convenio, convenioId.Value);
                convenios.Add(convenio);
            }

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas)
                .Returns(new List<CitaMedica> { cita }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision)
                .Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta)
                .Returns(new List<DetalleServicioCuenta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios)
                .Returns(convenios.BuildMockDbSet().Object);

            var handler = new GetControlCitasQueryHandler(mockContext.Object);

            // Act
            var result = await handler.Handle(
                new GetControlCitasQuery { Date = new DateTime(2026, 11, 2) },
                CancellationToken.None);

            // Assert
            Assert.Equal(formaPagoEsperada, Assert.Single(result).FormaPago);
        }


        [Fact]
        public async Task Handle_Should_ShowAssignedProcedureHonorarium_WhenNoMedicalAppointmentExists()
        {
            var especialidad = new Especialidad("Cirugía General");
            var medico = new Medico("DRA. IVONNE ZEA", especialidad.Id, honorarioBase: 200m);
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);

            var paciente = new PacienteAdmision("V-12345678", "PACIENTE QUIRURGICO", "04140000000");
            var cuenta = new CuentaServicios(paciente.Id, "Hospitalización");
            var fechaLocal = new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Unspecified);
            var detalle = new DetalleServicioCuenta(
                cuenta.Id,
                Guid.NewGuid(),
                "CIRUGIA GENERAL",
                new ServicioItemPrecios(Precio: 400m, Honorario: 200m, Cantidad: 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Insumo));

            detalle.AsignarMedicoResponsable(medico.Id, 200m);
            detalle.AgregarMedicoResponsable(medico.Id, "Cirujano Principal", 200m);
            typeof(DetalleServicioCuenta).GetProperty(nameof(DetalleServicioCuenta.CuentaServicio))?.SetValue(detalle, cuenta);
            typeof(DetalleServicioCuenta).GetProperty(nameof(DetalleServicioCuenta.FechaCarga))?.SetValue(
                detalle, TimeZoneInfo.ConvertTimeToUtc(fechaLocal, TimeZoneInfo.Local));

            var tipoIngreso = new TipoIngreso(cuenta.TipoIngresoId, "HOSPITALIZACION", "Hospitalización");
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.TipoIngresoNav))?.SetValue(cuenta, tipoIngreso);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas)
                .Returns(new List<CitaMedica>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision)
                .Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta)
                .Returns(new List<DetalleServicioCuenta> { detalle }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Medicos)
                .Returns(new List<Medico> { medico }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios)
                .Returns(new List<SeguroConvenio>().BuildMockDbSet().Object);

            var serverTimeProvider = new Mock<IServerTimeProvider>();
            serverTimeProvider
                .Setup(provider => provider.GetNowAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DateTime(2026, 11, 2, 8, 0, 0, DateTimeKind.Unspecified));

            var handler = new GetControlCitasQueryHandler(mockContext.Object, serverTimeProvider.Object);
            var result = await handler.Handle(
                new GetControlCitasQuery { Date = new DateTime(2026, 11, 2) },
                CancellationToken.None);

            var row = Assert.Single(result);
            Assert.True(row.EsServicioAsignado);
            Assert.Equal("CIRUGIA GENERAL", row.ServicioDescripcion);
            Assert.Equal("DRA. IVONNE ZEA", row.Medico);
            Assert.Equal(400m, row.MontoUSD);
            Assert.Equal(200m, row.MontoHonorario);
            Assert.Equal("Asignado", row.Estado);
        }
    }
}

