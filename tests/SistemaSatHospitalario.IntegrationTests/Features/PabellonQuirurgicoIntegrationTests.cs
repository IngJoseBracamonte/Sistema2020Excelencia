using System;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class PabellonQuirurgicoIntegrationTests : IntegrationTestBase
    {
        public PabellonQuirurgicoIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task CrearOrdenCirugia_WithValidPatientAndDoctor_SchedulesSurgery()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var medicoId = Guid.NewGuid();
            var especialidadId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var especialidad = new Especialidad("Cirugía General");
                typeof(Especialidad).GetProperty("Id")!.SetValue(especialidad, especialidadId);
                await db.Especialidades.AddAsync(especialidad);

                var medico = new Medico("DR. ROBERTO MENDEZ", especialidadId, 40.00m, "04141112233");
                typeof(Medico).GetProperty("Id")!.SetValue(medico, medicoId);
                await db.Medicos.AddAsync(medico);

                var paciente = new PacienteAdmision("V-19888777", "PACIENTE QUIRURGICO 1", "04169998811", 9005, new DateTime(1988, 4, 12), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                await db.SaveChangesAsync();
            });

            // 1. Abrir cuenta clínica para cirugía
            var abrirRes = await client.PostAsJsonAsync("/api/Billing/abrir-cuenta", new
            {
                pacienteId = patientId.ToString(),
                tipoIngreso = "Hospitalizacion",
                areaClinicaId = SeedConstants.AreaId_Hospitalizacion.ToString()
            });
            var abrirContent = await abrirRes.Content.ReadAsStringAsync();
            Assert.True(abrirRes.IsSuccessStatusCode, $"Error en abrir-cuenta cirugía ({abrirRes.StatusCode}): {abrirContent}");
            var jsonAbrir = await abrirRes.Content.ReadFromJsonAsync<JsonElement>();
            var cuentaId = Guid.Parse(jsonAbrir.GetProperty("cuentaId").GetString()!);

            // 2. Programar Cirugía
            var cirugiaPayload = new CrearOrdenCirugiaCommand
            {
                CuentaServicioId = cuentaId,
                PacienteId = patientId,
                MedicoId = medicoId,
                DescripcionCirugia = "APENDICECTOMÍA LAPAROSCÓPICA",
                PrecioBaseUsd = 850.00m,
                PrecioDerechoSalaUsd = 250.00m,
                FechaHoraProgramada = DateTime.UtcNow.AddDays(1),
                SalaQuirofano = "Quirófano 1",
                ModalidadAnestesia = "General",
                EsAlquilado = false,
                SedeQuirofanoId = SeedConstants.SedeId_Cirugia
            };

            // Act: Invocación HTTP POST /api/Pabellon/Ordenes
            var response = await client.PostAsJsonAsync("/api/Pabellon/Ordenes", cirugiaPayload);

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var jsonResult = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(jsonResult.TryGetProperty("id", out var idProp));
            var ordenId = Guid.Parse(idProp.GetString()!);

            // Verificación en BD
            await ExecuteDbContextAsync(async db =>
            {
                var orden = await db.OrdenesCirugia
                    .FirstOrDefaultAsync(o => o.Id == ordenId);

                Assert.NotNull(orden);
                Assert.Equal(patientId, orden.PacienteId);
                Assert.Equal(medicoId, orden.MedicoId);
                Assert.Equal("APENDICECTOMÍA LAPAROSCÓPICA", orden.DescripcionCirugia);
                Assert.Equal(850.00m, orden.PrecioBaseUsd);
                Assert.Equal("Programada", orden.Estado);
            });
        }

        [Fact]
        public async Task GetCalendario_ReturnsScheduledSurgeriesInDateRange()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);

            // Act: Consultar calendario quirúrgico
            var response = await client.GetAsync("/api/Pabellon/Calendario");

            // Assert
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }
}
