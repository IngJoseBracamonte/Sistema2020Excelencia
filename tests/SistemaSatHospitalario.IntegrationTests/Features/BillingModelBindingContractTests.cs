using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class BillingModelBindingContractTests : IntegrationTestBase
    {
        public BillingModelBindingContractTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task CargarServiciosMasivo_WithRawJsonContainingEmptyStringsForNullableGuids_BindsSuccessfullyWithout400ModelBindingError()
        {
            // Arrange: aseguramos base de datos y autenticación
            await EnsureDatabasesInitializedAsync();
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);

            var patientId = Guid.NewGuid();
            var serviceId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-88990011", "PEDRO MODEL BINDING", "04141112233", 9090, new DateTime(1992, 5, 15), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var servicio = new ServicioClinico("INJ-001", "INYECCION INTRAMUSCULAR", 15.00m, "Medicamento");
                typeof(ServicioClinico).GetProperty("Id")!.SetValue(servicio, serviceId);
                await db.ServiciosClinicos.AddAsync(servicio);

                var cuenta = new CuentaServicios(patientId, "Emergencia", null, SeedConstants.AreaId_Emergencia);
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            // JSON RAW que simula exactamente lo que un frontend web (o select no seleccionado) envía al backend:
            // "cuentaId": "", "convenioId": null, "sedeId": "", "medicoId": "", "areaClinicaId": ""
            // NullableGuidJsonConverter debe manejar los strings vacíos transformándolos a null sin lanzar JsonException/400.
            var rawJsonPayload = $$"""
            {
                "cuentaId": "{{cuentaId}}",
                "pacienteId": "{{patientId}}",
                "tipoIngreso": "Emergencia",
                "convenioId": null,
                "origenCarga": "Emergencia",
                "sedeId": "",
                "items": [
                    {
                        "servicioId": "{{serviceId}}",
                        "descripcion": "INYECCION INTRAMUSCULAR",
                        "precio": 15.00,
                        "honorario": 0.00,
                        "cantidad": 1.0,
                        "tipoServicio": "Medicamento",
                        "medicoId": "",
                        "horaCita": null,
                        "areaClinicaId": "",
                        "sedeId": ""
                    }
                ]
            }
            """;

            var content = new StringContent(rawJsonPayload, Encoding.UTF8, "application/json");

            // Act: Invocación HTTP real enviando el payload en texto plano JSON
            var response = await client.PostAsync("/api/Billing/CargarServiciosMasivo", content);
            var responseBody = await response.Content.ReadAsStringAsync();

            // Assert: NO debe devolver 400 Bad Request por fallo de Model Binding o formato de GUID
            Assert.True(response.IsSuccessStatusCode, 
                $"El endpoint falló ante strings vacíos en campos Guid?. Status: {response.StatusCode}. Response: {responseBody}");

            // Verificamos que el detalle se persistió en la cuenta
            await ExecuteDbContextAsync(async db =>
            {
                var cuentaVerificada = await db.CuentasServicios
                    .Include(c => c.Detalles)
                    .FirstOrDefaultAsync(c => c.Id == cuentaId);

                Assert.NotNull(cuentaVerificada);
                Assert.Contains(cuentaVerificada.Detalles, d => d.ServicioId == serviceId);
            });
        }

        [Fact]
        public async Task CargarServiciosMasivo_WithSanitizedNullGuids_BindsSuccessfullyAndPersistsServices()
        {
            // Arrange
            await EnsureDatabasesInitializedAsync();
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);

            var patientId = Guid.NewGuid();
            var serviceId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-77665544", "ANA CONTRATO NULL", "04124445566", 9091, new DateTime(1994, 8, 20), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var servicio = new ServicioClinico("CUR-001", "CURA SIMPLE", 20.00m, "Tratamiento");
                typeof(ServicioClinico).GetProperty("Id")!.SetValue(servicio, serviceId);
                await db.ServiciosClinicos.AddAsync(servicio);

                var cuenta = new CuentaServicios(patientId, "Emergencia", null, SeedConstants.AreaId_Emergencia);
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            // JSON con campos nulos explícitos (el formato emitido tras sanitización en Angular)
            var rawJsonPayload = $$"""
            {
                "cuentaId": "{{cuentaId}}",
                "pacienteId": "{{patientId}}",
                "tipoIngreso": "Emergencia",
                "convenioId": null,
                "origenCarga": "Emergencia",
                "sedeId": null,
                "items": [
                    {
                        "servicioId": "{{serviceId}}",
                        "descripcion": "CURA SIMPLE",
                        "precio": 20.00,
                        "honorario": 0.00,
                        "cantidad": 1.0,
                        "tipoServicio": "Tratamiento",
                        "medicoId": null,
                        "horaCita": null,
                        "areaClinicaId": null,
                        "sedeId": null
                    }
                ]
            }
            """;

            var content = new StringContent(rawJsonPayload, Encoding.UTF8, "application/json");

            // Act
            var response = await client.PostAsync("/api/Billing/CargarServiciosMasivo", content);
            var responseBody = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, 
                $"El endpoint falló ante nulls en campos Guid?. Status: {response.StatusCode}. Response: {responseBody}");

            await ExecuteDbContextAsync(async db =>
            {
                var cuentaVerificada = await db.CuentasServicios
                    .Include(c => c.Detalles)
                    .FirstOrDefaultAsync(c => c.Id == cuentaId);

                Assert.NotNull(cuentaVerificada);
                Assert.Contains(cuentaVerificada.Detalles, d => d.ServicioId == serviceId);
            });
        }
    }
}
