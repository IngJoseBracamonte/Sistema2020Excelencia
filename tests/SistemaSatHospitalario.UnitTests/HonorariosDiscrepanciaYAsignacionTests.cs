using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admin;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class HonorariosDiscrepanciaYAsignacionTests
    {
        [Fact]
        public async Task GetDoctorHonorariumSummary_Should_NotMultiplySingleAttendedAppointment_WhenAccountHasMultipleConsultationDetails()
        {
            // ARRANGE: 1 cita atendida ($40) en una cuenta que tiene 3 detalles médicos ($40 c/u)
            var especialidad = new Especialidad("Traumatología");
            var medico = new Medico("DR. ANGEL VILLASMIL", especialidad.Id, honorarioBase: 40m);
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);

            var paciente = new PacienteAdmision("12345678", "PACIENTE UNO", "04141112233");
            var cuenta = new CuentaServicios(paciente.Id, "Particular");
            var fechaCita = new DateTime(2026, 11, 20, 9, 0, 0, DateTimeKind.Unspecified);

            var cita = new CitaMedica(medico.Id, paciente.Id, cuenta.Id, fechaCita);
            cita.MarcarComoAtendida();

            var detalle1 = cuenta.AgregarServicio(Guid.NewGuid(), "CONSULTA TRAUMATOLOGIA", new ServicioItemPrecios(40m, 40m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            detalle1.AsignarMedicoResponsable(medico.Id, 40m);

            var detalle2 = cuenta.AgregarServicio(Guid.NewGuid(), "CONSULTA CONTROL", new ServicioItemPrecios(40m, 40m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            detalle2.AsignarMedicoResponsable(medico.Id, 40m);

            var detalle3 = cuenta.AgregarServicio(Guid.NewGuid(), "CONSULTA ADICIONAL", new ServicioItemPrecios(40m, 40m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            detalle3.AsignarMedicoResponsable(medico.Id, 40m);

            var mockContext = BuildHonorariumMockContext(
                new[] { cita },
                new[] { cuenta },
                new[] { paciente },
                new[] { medico },
                new[] { detalle1, detalle2, detalle3 });

            var handler = new GetDoctorHonorariumSummaryQueryHandler(mockContext.Object);

            // ACT
            var result = await handler.Handle(new GetDoctorHonorariumSummaryQuery
            {
                StartDate = new DateTime(2026, 11, 20),
                EndDate = new DateTime(2026, 11, 20)
            }, CancellationToken.None);

            // ASSERT: Debe reportar 1 consulta y $40.00 (no 3 consultas y $120.00)
            var docSummary = Assert.Single(result);
            Assert.Equal(medico.Id, docSummary.MedicoId);
            Assert.Equal(1, docSummary.CantidadServicios);
            Assert.Equal(40m, docSummary.TotalHonorarios);
            Assert.Single(docSummary.Detalles);
        }

        [Fact]
        public async Task GetDoctorHonorariumSummary_Should_FilterByMedicoId_AndPopulateDetalles()
        {
            // ARRANGE
            var especialidad = new Especialidad("Cardiología");
            var medico1 = new Medico("DR. UNO", especialidad.Id, honorarioBase: 45m);
            var medico2 = new Medico("DR. DOS", especialidad.Id, honorarioBase: 60m);
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico1, especialidad);
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico2, especialidad);

            var paciente = new PacienteAdmision("20111222", "MARIA PEREZ", "04140001122");
            var cuenta1 = new CuentaServicios(paciente.Id, "Particular");
            var cuenta2 = new CuentaServicios(paciente.Id, "Particular");
            var fecha = new DateTime(2026, 11, 20, 10, 30, 0, DateTimeKind.Unspecified);

            var cita1 = new CitaMedica(medico1.Id, paciente.Id, cuenta1.Id, fecha);
            cita1.MarcarComoAtendida();
            var cita2 = new CitaMedica(medico2.Id, paciente.Id, cuenta2.Id, fecha);
            cita2.MarcarComoAtendida();

            var d1 = cuenta1.AgregarServicio(Guid.NewGuid(), "CONSULTA MEDICA", new ServicioItemPrecios(45m, 45m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            d1.AsignarMedicoResponsable(medico1.Id, 45m);

            var d2 = cuenta2.AgregarServicio(Guid.NewGuid(), "CONSULTA ESPECIALIDAD", new ServicioItemPrecios(60m, 60m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            d2.AsignarMedicoResponsable(medico2.Id, 60m);

            var mockContext = BuildHonorariumMockContext(
                new[] { cita1, cita2 },
                new[] { cuenta1, cuenta2 },
                new[] { paciente },
                new[] { medico1, medico2 },
                new[] { d1, d2 });

            var handler = new GetDoctorHonorariumSummaryQueryHandler(mockContext.Object);

            // ACT
            var result = await handler.Handle(new GetDoctorHonorariumSummaryQuery
            {
                StartDate = new DateTime(2026, 11, 20),
                EndDate = new DateTime(2026, 11, 20),
                MedicoId = medico2.Id
            }, CancellationToken.None);

            // ASSERT
            var item = Assert.Single(result);
            Assert.Equal(medico2.Id, item.MedicoId);
            Assert.Equal(60m, item.TotalHonorarios);
            var detalle = Assert.Single(item.Detalles);
            Assert.Equal("MARIA PEREZ", detalle.PacienteNombre);
            Assert.Equal("CONSULTA ESPECIALIDAD", detalle.Descripcion);
        }

        [Fact]
        public async Task GetDoctorHonorariumSummary_Should_FilterByHoraPautada()
        {
            var especialidad = new Especialidad("Medicina General");
            var medico = new Medico("DR. HORA", especialidad.Id, honorarioBase: 30m);
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);
            var paciente = new PacienteAdmision("12345678", "PACIENTE HORA", "04140000000");
            var cuenta = new CuentaServicios(paciente.Id, "Particular");
            var cita = new CitaMedica(
                medico.Id,
                paciente.Id,
                cuenta.Id,
                new DateTime(2026, 11, 20, 10, 30, 0, DateTimeKind.Unspecified));
            cita.MarcarComoAtendida();

            var detalle = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "CONSULTA MATUTINA",
                new ServicioItemPrecios(30m, 30m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            detalle.AsignarMedicoResponsable(medico.Id, 30m);

            var mockContext = BuildHonorariumMockContext(
                new[] { cita },
                new[] { cuenta },
                new[] { paciente },
                new[] { medico },
                new[] { detalle });

            var handler = new GetDoctorHonorariumSummaryQueryHandler(mockContext.Object);
            var dentroDeHorario = await handler.Handle(new GetDoctorHonorariumSummaryQuery
            {
                StartDate = new DateTime(2026, 11, 20),
                EndDate = new DateTime(2026, 11, 20),
                StartTime = new TimeSpan(10, 0, 0),
                EndTime = new TimeSpan(11, 0, 0)
            }, CancellationToken.None);

            var fueraDeHorario = await handler.Handle(new GetDoctorHonorariumSummaryQuery
            {
                StartDate = new DateTime(2026, 11, 20),
                EndDate = new DateTime(2026, 11, 20),
                StartTime = new TimeSpan(12, 0, 0),
                EndTime = new TimeSpan(13, 0, 0)
            }, CancellationToken.None);

            Assert.Single(dentroDeHorario);
            Assert.Empty(fueraDeHorario);
        }

        [Fact]
        public async Task MarkAppointmentAtendidaCommand_Should_AssignMedicoResolveHonorario_AndMarkDetailRealizado()
        {
            // ARRANGE
            var especialidad = new Especialidad("Medicina Interna");
            var medico = new Medico("DR. CARLOS RUIZ", especialidad.Id, honorarioBase: 35m);
            var paciente = new PacienteAdmision("19888777", "CARLOS GOMEZ", "04129998877");
            var cuenta = new CuentaServicios(paciente.Id, "Particular");

            var detalle = cuenta.AgregarServicio(Guid.NewGuid(), "CONSULTA MEDICINA INTERNA",
                new ServicioItemPrecios(50m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));

            var cita = new CitaMedica(medico.Id, paciente.Id, cuenta.Id, new DateTime(2026, 11, 20, 11, 0, 0));

            var citasMock = new List<CitaMedica> { cita }.BuildMockDbSet();
            var detallesMock = new List<DetalleServicioCuenta> { detalle }.BuildMockDbSet();
            var medicosMock = new List<Medico> { medico }.BuildMockDbSet();
            var honorariosMock = new List<HonorarioMedicoServicio>().BuildMockDbSet();
            var logsMock = new List<LogAsignacionHonorario>().BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(citasMock.Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detallesMock.Object);
            mockContext.Setup(c => c.Medicos).Returns(medicosMock.Object);
            mockContext.Setup(c => c.HonorariosMedicosServicios).Returns(honorariosMock.Object);
            mockContext.Setup(c => c.LogsAsignacionHonorario).Returns(logsMock.Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var currentUser = new Mock<ICurrentUserService>();
            currentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new MarkAppointmentAtendidaCommandHandler(mockContext.Object, currentUser.Object);

            // ACT
            var ok = await handler.Handle(new MarkAppointmentAtendidaCommand { AppointmentId = cita.Id }, CancellationToken.None);

            // ASSERT
            Assert.True(ok);
            Assert.Equal(EstadoCitaConstants.AtendidaId, cita.EstadoId);
            Assert.True(detalle.Realizado);
            Assert.Equal(medico.Id, detalle.MedicoResponsableId);
            Assert.Equal(35m, detalle.Honorario);
            logsMock.Verify(l => l.Add(It.IsAny<LogAsignacionHonorario>()), Times.Once);
        }

        [Fact]
        public void GenerarReporteHonorariosMedicosPdf_Should_GenerateValidPdf_ForTotalAndIndividualModes()
        {
            // ARRANGE
            var service = new PdfGenerationService();
            var doctorSummary = new DoctorHonorariumSummaryDto
            {
                MedicoId = Guid.NewGuid(),
                MedicoNombre = "DR. ANGEL VILLASMIL",
                Especialidad = "Traumatología",
                CantidadServicios = 1,
                TotalHonorarios = 40.00m,
                Desglose = new List<HonorarioDesgloseCategoriaDto>
                {
                    new() { Categoria = "CONSULTA", Cantidad = 1, Total = 40.00m }
                },
                Detalles = new List<HonorarioServicioDetalleDto>
                {
                    new()
                    {
                        DetalleId = Guid.NewGuid(),
                        Fecha = new DateTime(2026, 11, 20, 9, 0, 0),
                        PacienteNombre = "PACIENTE PRUEBA",
                        PacienteCedula = "V-12345678",
                        Descripcion = "CONSULTA TRAUMATOLOGIA",
                        Categoria = "CONSULTA",
                        PrecioServicio = 40.00m,
                        Cantidad = 1m,
                        MontoHonorario = 40.00m
                    }
                }
            };

            var totalDto = new ReporteHonorariosMedicosPdfDto
            {
                PeriodoDesde = new DateTime(2026, 11, 20),
                PeriodoHasta = new DateTime(2026, 11, 20),
                FechaEmision = new DateTime(2026, 11, 20, 12, 0, 0),
                EsIndividual = false,
                Medicos = new List<DoctorHonorariumSummaryDto> { doctorSummary }
            };

            var individualDto = new ReporteHonorariosMedicosPdfDto
            {
                PeriodoDesde = new DateTime(2026, 11, 20),
                PeriodoHasta = new DateTime(2026, 11, 20),
                FechaEmision = new DateTime(2026, 11, 20, 12, 0, 0),
                EsIndividual = true,
                MedicoNombreFiltro = doctorSummary.MedicoNombre,
                Medicos = new List<DoctorHonorariumSummaryDto> { doctorSummary }
            };

            // ACT
            var totalBytes = service.GenerarReporteHonorariosMedicosPdf(totalDto);
            var individualBytes = service.GenerarReporteHonorariosMedicosPdf(individualDto);

            // ASSERT
            Assert.NotNull(totalBytes);
            Assert.True(totalBytes.Length > 100);
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(totalBytes, 0, 5));

            Assert.NotNull(individualBytes);
            Assert.True(individualBytes.Length > 100);
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(individualBytes, 0, 5));
        }

        private static Mock<IApplicationDbContext> BuildHonorariumMockContext(
            IEnumerable<CitaMedica> citas,
            IEnumerable<CuentaServicios> cuentas,
            IEnumerable<PacienteAdmision> pacientes,
            IEnumerable<Medico> medicos,
            IEnumerable<DetalleServicioCuenta> detalles)
        {
            var citasMock = citas.ToList().BuildMockDbSet();
            var cuentasMock = cuentas.ToList().BuildMockDbSet();
            var pacientesMock = pacientes.ToList().BuildMockDbSet();
            var medicosMock = medicos.ToList().BuildMockDbSet();
            var detallesMock = detalles.ToList().BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(citasMock.Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasMock.Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesMock.Object);
            mockContext.Setup(c => c.Medicos).Returns(medicosMock.Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detallesMock.Object);
            return mockContext;
        }
    }
}
