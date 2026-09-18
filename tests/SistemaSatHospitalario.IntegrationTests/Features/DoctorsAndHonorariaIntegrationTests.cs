using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Commands.Admin.HonorariumRules;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class DoctorsAndHonorariaIntegrationTests : IntegrationTestBase
    {
        public DoctorsAndHonorariaIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task Especialidades_CRUD_ShouldManageCatalogIn3FN()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var uniqueName = $"NEUMONOLOGIA-{Guid.NewGuid():N}"[..18].ToUpper();

            // Act 1: Crear especialidad
            var createCmd = new CreateEspecialidadCommand { Nombre = uniqueName };
            var postRes = await client.PostAsJsonAsync("/api/Especialidades", createCmd);
            postRes.EnsureSuccessStatusCode();
            var espId = await postRes.Content.ReadFromJsonAsync<Guid>();
            Assert.NotEqual(Guid.Empty, espId);

            // Act 2: Listar especialidades
            var getRes = await client.GetAsync("/api/Especialidades");
            getRes.EnsureSuccessStatusCode();
            var list = await getRes.Content.ReadFromJsonAsync<List<EspecialidadDto>>();
            Assert.NotNull(list);
            Assert.Contains(list, e => e.Id == espId && e.Nombre == uniqueName);

            // Act 3: Actualizar especialidad
            var updatedName = $"{uniqueName}_MOD";
            var updateCmd = new UpdateEspecialidadCommand { Id = espId, Nombre = updatedName };
            var putRes = await client.PutAsJsonAsync($"/api/Especialidades/{espId}", updateCmd);
            Assert.True(putRes.IsSuccessStatusCode);

            // Act 4: Eliminar especialidad
            var delRes = await client.DeleteAsync($"/api/Especialidades/{espId}");
            Assert.True(delRes.IsSuccessStatusCode);

            await ExecuteDbContextAsync(async db =>
            {
                var espDb = await db.Especialidades.FindAsync(espId);
                Assert.NotNull(espDb);
                Assert.False(espDb.Activo);
            });
        }

        [Fact]
        public async Task Medicos_CRUD_ShouldPersistDoctorWithSpecialtyAndHonorarium()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            Guid espId = Guid.Empty;
            var docName = $"DR. TEST MEDICOS {Guid.NewGuid():N}"[..20].ToUpper();

            await ExecuteDbContextAsync(async db =>
            {
                var esp = new Especialidad($"ESP-{Guid.NewGuid():N}"[..12].ToUpper());
                await db.Especialidades.AddAsync(esp);
                await db.SaveChangesAsync();
                espId = esp.Id;
            });

            // Act 1: Crear médico con especialidad normalizada
            var createCmd = new CreateMedicoCommand
            {
                Nombre = docName,
                EspecialidadId = espId,
                HonorarioBase = 45.00m
            };
            var createRes = await client.PostAsJsonAsync("/api/Medicos", createCmd);
            createRes.EnsureSuccessStatusCode();
            var docId = await createRes.Content.ReadFromJsonAsync<Guid>();
            Assert.NotEqual(Guid.Empty, docId);

            // Act 2: Consultar directorio de médicos
            var getRes = await client.GetAsync("/api/Medicos");
            getRes.EnsureSuccessStatusCode();
            var doctors = await getRes.Content.ReadFromJsonAsync<List<MedicoDto>>();
            Assert.NotNull(doctors);
            var doctor = doctors.FirstOrDefault(d => d.Id == docId);
            Assert.NotNull(doctor);
            Assert.Equal(docName, doctor.Nombre);
            Assert.Equal(45.00m, doctor.HonorarioBase);
            Assert.True(doctor.Activo);

            // Act 3: Actualizar médico
            var updateCmd = new UpdateMedicoCommand
            {
                Id = docId,
                Nombre = $"{docName} ACTUALIZADO",
                EspecialidadId = espId,
                HonorarioBase = 60.00m,
                Activo = true
            };
            var updateRes = await client.PutAsJsonAsync("/api/Medicos", updateCmd);
            Assert.True(updateRes.IsSuccessStatusCode);

            // Act 4: Desactivación lógica (Delete)
            var delRes = await client.DeleteAsync($"/api/Medicos/{docId}");
            Assert.True(delRes.IsSuccessStatusCode);

            await ExecuteDbContextAsync(async db =>
            {
                var docDb = await db.Medicos.FindAsync(docId);
                Assert.NotNull(docDb);
                Assert.False(docDb.Activo);
            });
        }

        [Fact]
        public async Task Medicos_CreateWithoutSpecialty_ShouldReturnError()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var createCmd = new CreateMedicoCommand
            {
                Nombre = "DR. SIN ESPECIALIDAD",
                EspecialidadId = Guid.Empty, // Violación de 3FN
                HonorarioBase = 30.00m
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Medicos", createCmd);

            // Assert: Debe rechazar la creación sin especialidad
            Assert.False(response.IsSuccessStatusCode);
        }

        [Fact]
        public async Task HonorariumSummary_ShouldCalculateEarningsForAttendedConsultations()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var docId = Guid.NewGuid();
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var citaId = Guid.NewGuid();
            var fechaConsulta = DateTime.Today.AddHours(11);

            await ExecuteDbContextAsync(async db =>
            {
                var esp = await db.Especialidades.FirstOrDefaultAsync();
                var espId = esp?.Id ?? Guid.NewGuid();

                var doc = new Medico("DR. LIQUIDACION TEST", espId, 50.00m, "04141112299");
                typeof(Medico).GetProperty("Id")!.SetValue(doc, docId);
                await db.Medicos.AddAsync(doc);

                var pac = new PacienteAdmision("V-33445566", "PACIENTE LIQUIDACION", "04128887766", 9944, new DateTime(1989, 4, 12), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(pac, patientId);
                await db.PacientesAdmision.AddAsync(pac);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                cuenta.Facturar();
                await db.CuentasServicios.AddAsync(cuenta);

                // Servicio médico en la cuenta
                var detalle = new DetalleServicioCuenta(
                    cuentaId,
                    Guid.NewGuid(),
                    "CONSULTA ESPECIALIZADA",
                    60.00m,
                    50.00m,
                    1,
                    "Medico",
                    null,
                    null,
                    null,
                    TipoServicioConstants.Medico);
                typeof(DetalleServicioCuenta).GetProperty("MedicoResponsableId")!.SetValue(detalle, docId);
                await db.DetallesServicioCuenta.AddAsync(detalle);

                // Cita marcada como Atendida
                var cita = new CitaMedica(docId, patientId, cuentaId, fechaConsulta, "Consulta liquidada");
                typeof(CitaMedica).GetProperty("Id")!.SetValue(cita, citaId);
                cita.MarcarComoAtendida();
                await db.CitasMedicas.AddAsync(cita);

                await db.SaveChangesAsync();
            });

            // Act: Consultar resumen de honorarios para la fecha
            var startStr = fechaConsulta.Date.ToString("yyyy-MM-dd");
            var endStr = fechaConsulta.Date.ToString("yyyy-MM-dd");
            var response = await client.GetAsync($"/api/Medicos/reporte/calculo-honorarios?startDate={startStr}&endDate={endStr}");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en calculo-honorarios ({response.StatusCode}): {content}");
            var report = await response.Content.ReadFromJsonAsync<List<DoctorHonorariumSummaryDto>>();
            Assert.NotNull(report);
            Assert.Contains(report, r => r.MedicoId == docId && r.TotalHonorarios >= 50.00m);
        }

        [Fact]
        public async Task HonorariumRules_And_Config_ShouldManageDefaults()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);

            // Act 1: Get mapping rules
            var rulesRes = await client.GetAsync("/api/HonorariumRules");
            rulesRes.EnsureSuccessStatusCode();

            // Act 2: Create mapping rule
            var ruleCmd = new CreateMappingRuleCommand
            {
                Pattern = "RX-ESP",
                Category = "IMAGENOLOGIA",
                MatchType = SistemaSatHospitalario.Core.Domain.Entities.Admision.MappingRuleType.StartsWith,
                Priority = 10
            };
            var createRuleRes = await client.PostAsJsonAsync("/api/HonorariumRules", ruleCmd);
            createRuleRes.EnsureSuccessStatusCode();
            var ruleId = await createRuleRes.Content.ReadFromJsonAsync<Guid>();
            Assert.NotEqual(Guid.Empty, ruleId);

            // Act 3: Get config list
            var configRes = await client.GetAsync("/api/HonorarioConfig");
            configRes.EnsureSuccessStatusCode();

            // Act 4: Delete mapping rule
            var delRuleRes = await client.DeleteAsync($"/api/HonorariumRules/{ruleId}");
            Assert.True(delRuleRes.IsSuccessStatusCode);
        }
    }
}
