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

            // Detalle 2: Insumo / Medicamento / Estudio diagnóstico adicional ($70)
            var detalleEco = new DetalleServicioCuenta(
                cuentaId,
                Guid.NewGuid(),
                "ECOCARDIOGRAMA",
                new ServicioItemPrecios(Precio: 70.00m, Honorario: 0.00m, Cantidad: 1.0m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Insumo)
            );

            var citasDb = new List<CitaMedica> { cita };
            var pacientesDb = new List<PacienteAdmision> { paciente };
            var detallesDb = new List<DetalleServicioCuenta> { detalleConsulta, detalleEco };
            var conveniosDb = new List<SeguroConvenio>();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(citasDb.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesDb.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detallesDb.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(conveniosDb.BuildMockDbSet().Object);

            var handler = new GetControlCitasQueryHandler(mockContext.Object);
            var query = new GetControlCitasQuery { Date = new DateTime(2026, 11, 2) };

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

            // CRÍTICO: Debe arrastrar exclusivamente los $60 de la consulta, NO los $130 acumulados
            Assert.Equal(60.00m, item.MontoUSD);
            Assert.Equal(60.00m, item.MontoHonorario);
        }
    }
}

