using System;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class BillingAndAdmissionIntegrationTests : IntegrationTestBase
    {
        public BillingAndAdmissionIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task AbrirCuenta_WithNativePatientId_CreatesAccountInDatabase()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var nativePatientId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision(
                    "V-30111222",
                    "JUAN PEREZ INTEGRACION",
                    "04149998877",
                    9001,
                    new DateTime(1990, 1, 1),
                    "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, nativePatientId);
                await db.PacientesAdmision.AddAsync(paciente);
                await db.SaveChangesAsync();
            });

            var payload = new
            {
                pacienteId = nativePatientId.ToString(),
                tipoIngreso = "Hospitalizacion",
                areaClinicaId = SeedConstants.AreaId_Hospitalizacion.ToString()
            };

            // Act: Invocación HTTP de Admisión / Facturación
            var response = await client.PostAsJsonAsync("/api/Billing/abrir-cuenta", payload);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en abrir-cuenta ({response.StatusCode}): {content}");
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.TryGetProperty("cuentaId", out var cuentaIdProp));
            var cuentaId = Guid.Parse(cuentaIdProp.GetString()!);

            // Verificación en Base de Datos
            await ExecuteDbContextAsync(async db =>
            {
                var cuenta = await db.CuentasServicios.FirstOrDefaultAsync(c => c.Id == cuentaId);
                Assert.NotNull(cuenta);
                Assert.Equal(nativePatientId, cuenta.PacienteId);
                Assert.Equal(TipoIngresoConstants.HospitalizacionId, cuenta.TipoIngresoId);
                Assert.Equal(EstadoCuentaConstants.AbiertaId, cuenta.EstadoId);
            });
        }

        [Fact]
        public async Task AbrirCuenta_WithLegacyNumericId_ResolvesPatientAndOpensAccount()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var legacyNumericId = 7701;
            var nativeId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision(
                    "V-15888999",
                    "MARIA LOPEZ LEGACY",
                    "04245554433",
                    legacyNumericId,
                    new DateTime(1985, 6, 20),
                    "Valencia");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, nativeId);
                await db.PacientesAdmision.AddAsync(paciente);
                await db.SaveChangesAsync();
            });

            var payload = new
            {
                pacienteId = legacyNumericId.ToString(),
                tipoIngreso = "Emergencia",
                areaClinicaId = SeedConstants.AreaId_Emergencia.ToString()
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Billing/abrir-cuenta", payload);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en abrir-cuenta legacy ({response.StatusCode}): {content}");
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.TryGetProperty("cuentaId", out var cuentaIdProp));
            var cuentaId = Guid.Parse(cuentaIdProp.GetString()!);

            await ExecuteDbContextAsync(async db =>
            {
                var cuenta = await db.CuentasServicios.FirstOrDefaultAsync(c => c.Id == cuentaId);
                Assert.NotNull(cuenta);
                Assert.Equal(nativeId, cuenta.PacienteId);
                Assert.Equal(TipoIngresoConstants.EmergenciaId, cuenta.TipoIngresoId);
            });
        }

        [Fact]
        public async Task CargarServicio_ConsultaMedica_PersistsDetailAndCalculatesTotalUSD()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var serviceId = Guid.NewGuid();
            Guid cuentaId = Guid.Empty;

            var medicoId = Guid.NewGuid();
            await ExecuteDbContextAsync(async db =>
            {
                var esp = await db.Especialidades.FirstOrDefaultAsync();
                var espId = esp?.Id ?? Guid.NewGuid();
                if (esp == null)
                {
                    esp = new Especialidad("Medicina Interna");
                    typeof(Especialidad).GetProperty("Id")!.SetValue(esp, espId);
                    await db.Especialidades.AddAsync(esp);
                }

                var medico = new Medico("DR. ANDRADE", espId, 30.00m, "04141234567");
                typeof(Medico).GetProperty("Id")!.SetValue(medico, medicoId);
                await db.Medicos.AddAsync(medico);

                var paciente = new PacienteAdmision("V-22333444", "CARLOS ANDRADE", "04121234567", 9002, new DateTime(1995, 3, 10), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var servicio = new ServicioClinico("CONS-001", "CONSULTA MEDICINA INTERNA", 40.00m, "CONSULTA");
                typeof(ServicioClinico).GetProperty("Id")!.SetValue(servicio, serviceId);
                await db.ServiciosClinicos.AddAsync(servicio);

                await db.SaveChangesAsync();
            });

            // 1. Abrir cuenta
            var abrirRes = await client.PostAsJsonAsync("/api/Billing/abrir-cuenta", new
            {
                pacienteId = patientId.ToString(),
                tipoIngreso = "Particular"
            });
            abrirRes.EnsureSuccessStatusCode();
            var jsonAbrir = await abrirRes.Content.ReadFromJsonAsync<JsonElement>();
            cuentaId = Guid.Parse(jsonAbrir.GetProperty("cuentaId").GetString()!);

            // 2. Cargar servicio
            var cargarPayload = new CargarServicioACuentaCommand
            {
                CuentaId = cuentaId,
                PacienteId = patientId,
                MedicoId = medicoId,
                HoraCita = DateTime.UtcNow.AddHours(2),
                TipoIngreso = "Particular",
                ServicioId = serviceId.ToString(),
                Descripcion = "CONSULTA MEDICINA INTERNA",
                Precio = 40.00m,
                Honorario = 30.00m,
                Cantidad = 1,
                TipoServicio = "Consulta"
            };

            // Act
            client.DefaultRequestHeaders.Remove("X-Idempotency-Key");
            client.DefaultRequestHeaders.Add("X-Idempotency-Key", Guid.NewGuid().ToString());
            var response = await client.PostAsJsonAsync("/api/Billing/CargarServicio", cargarPayload);

            // Assert
            var content = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"Error en CargarServicio ({response.StatusCode}): {content}");

            // Verificación en BD del recálculo USD-First
            await ExecuteDbContextAsync(async db =>
            {
                var cuenta = await db.CuentasServicios
                    .Include(c => c.Detalles)
                    .FirstOrDefaultAsync(c => c.Id == cuentaId);

                Assert.NotNull(cuenta);
                Assert.Single(cuenta.Detalles);
                var detalle = cuenta.Detalles.First();
                Assert.Equal("CONSULTA MEDICINA INTERNA", detalle.Descripcion);
                Assert.Equal(40.00m, detalle.Precio);
                Assert.Equal(40.00m, cuenta.Detalles.Sum(d => d.Precio * d.Cantidad));
            });
        }
    }
}
