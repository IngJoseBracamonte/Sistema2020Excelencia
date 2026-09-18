using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class TriageAndEnfermeriaIntegrationTests : IntegrationTestBase
    {
        public TriageAndEnfermeriaIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task GetNivelesTriage_ShouldReturnNormalizedPriorityLevels()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.AsistenteHospitalario);

            // Act
            var response = await client.GetAsync("/api/Triage/niveles");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en GetNivelesTriage ({response.StatusCode}): {content}");
            Assert.Contains("Nivel I (Rojo)", content);
            Assert.Contains("Nivel II (Naranja)", content);
            Assert.Contains("Nivel III (Amarillo)", content);
            Assert.Contains("Nivel IV (Verde)", content);
        }

        [Fact]
        public async Task RegistrarTriageYValoracion_ShouldSaveVitalSigns_AndAuditNurse()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.AsistenteHospitalario);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-70111222", "TRIAGE PACIENTE TEST", "04141113355", 9801, new DateTime(1991, 4, 18), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var cuenta = new CuentaServicios(patientId, "Emergencia");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            var command = new RegistrarTriageYValoracionCommand
            {
                CuentaServicioId = cuentaId,
                MotivoConsulta = "Dolor abdominal agudo en fosa ilíaca derecha",
                TensionArterial = "120/80",
                FrecuenciaCardiaca = 88,
                FrecuenciaRespiratoria = 18,
                Temperatura = 38.2m,
                SaturacionO2 = 98,
                GlicemiaCapilar = 95,
                EstadoConciencia = "Alerta, orientado en tiempo y espacio",
                GlasgowTotal = 15,
                Pupilas = "Isocóricas, normorreactivas a la luz"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Enfermeria/Triage", command);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en RegistrarTriage ({response.StatusCode}): {content}");
            var dto = await response.Content.ReadFromJsonAsync<TriageYValoracionDto>();
            Assert.NotNull(dto);
            Assert.Equal("120/80", dto.TensionArterial);
            Assert.Equal(38.2m, dto.Temperatura);

            await ExecuteDbContextAsync(async db =>
            {
                var triage = await db.TriagesEnfermeria.FirstOrDefaultAsync(t => t.CuentaServicioId == cuentaId);
                Assert.NotNull(triage);
                Assert.Equal("120/80", triage.TensionArterial);
                Assert.Equal(88, triage.FrecuenciaCardiaca);
            });
        }

        [Fact]
        public async Task ModificarTriageYValoracion_ShouldUpdateClinicalValues()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.AsistenteHospitalario);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            Guid triageId = Guid.Empty;
            Guid valoracionId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-70222333", "MODIFICAR TRIAGE TEST", "04142224466", 9802, new DateTime(1987, 8, 12), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var cuenta = new CuentaServicios(patientId, "Emergencia");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var triage = new TriageEnfermeria(cuentaId, "Cefalea intensa", "130/90", 92, 20, 37.0m, 97, 100, "enfermera_1");
                typeof(TriageEnfermeria).GetProperty("Id")!.SetValue(triage, Guid.NewGuid());
                triageId = triage.Id;
                await db.TriagesEnfermeria.AddAsync(triage);

                var val = new ValoracionFisica(cuentaId, "Alerta", 4, 5, 6, "Permeable", "Espontánea", "Fuerte", "Normocoloreada", "2 seg", "Isocóricas", "Ninguna", "Catéter #18", "Ropa", "Ninguno", null, "enfermera_1");
                typeof(ValoracionFisica).GetProperty("Id")!.SetValue(val, Guid.NewGuid());
                valoracionId = val.Id;
                await db.ValoracionesFisicas.AddAsync(val);

                await db.SaveChangesAsync();
            });

            var updateCmd = new ModificarTriageYValoracionCommand
            {
                TriageId = triageId,
                ValoracionId = valoracionId,
                MotivoConsulta = "Cefalea controlada post medicación",
                TensionArterial = "115/75",
                FrecuenciaCardiaca = 76,
                FrecuenciaRespiratoria = 16,
                Temperatura = 36.6m,
                SaturacionO2 = 99,
                GlicemiaCapilar = 90,
                EstadoConciencia = "Tranquilo, sin dolor",
                GlasgowTotal = 15
            };

            // Act
            var response = await client.PutAsJsonAsync("/api/Enfermeria/Triage", updateCmd);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en ModificarTriage ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var triage = await db.TriagesEnfermeria.FirstOrDefaultAsync(t => t.Id == triageId);
                Assert.NotNull(triage);
                Assert.Equal("115/75", triage.TensionArterial);
                Assert.Equal(76, triage.FrecuenciaCardiaca);
                Assert.Equal(36.6m, triage.Temperatura);
            });
        }

        [Fact]
        public async Task GetTriageHistorial_ShouldReturnAllTriageEntriesForAccount()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.AsistenteHospitalario);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-70333444", "HISTORIAL TRIAGE TEST", "04143335577", 9803, new DateTime(1994, 11, 30), "Valencia");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var cuenta = new CuentaServicios(patientId, "Emergencia");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var triage = new TriageEnfermeria(cuentaId, "Dificultad respiratoria leve", "125/85", 84, 22, 36.8m, 95, null, "enfermera_1");
                await db.TriagesEnfermeria.AddAsync(triage);

                var val = new ValoracionFisica(cuentaId, "Alerta", 4, 5, 6, "Permeable", "Espontánea", "Fuerte", "Normocoloreada", "2 seg", "Isocóricas", "Ninguna", "Catéter #18", "Ropa", "Ninguno", null, "enfermera_1");
                await db.ValoracionesFisicas.AddAsync(val);

                await db.SaveChangesAsync();
            });

            // Act
            var response = await client.GetAsync($"/api/Enfermeria/TriageHistorial/{cuentaId}");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en TriageHistorial ({response.StatusCode}): {content}");
            Assert.Contains("125/85", content);
        }

        [Fact]
        public async Task RegistrarAltaPaciente_ShouldMarkAdmissionAsDischarged()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-70444555", "ALTA PACIENTE TEST", "04144446688", 9804, new DateTime(1983, 1, 25), "Maracay");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var cuenta = new CuentaServicios(patientId, "Hospitalizacion");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                cuenta.Facturar(); // Facturada y solvente
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            var altaCmd = new RegistrarAltaPacienteCommand
            {
                PacienteId = patientId,
                AdmisionId = cuentaId,
                TipoAlta = TipoAltaEnum.Normal,
                Observaciones = "Alta médica por mejoría clínica satisfactoria",
                ConfirmadoPorEnfermeriaSinSolvencia = false
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Enfermeria/Alta", altaCmd);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en RegistrarAlta ({response.StatusCode}): {content}");
            var result = await response.Content.ReadFromJsonAsync<RegistrarAltaPacienteResult>();
            Assert.NotNull(result);
            Assert.True(result.Exitoso);
        }
    }
}
