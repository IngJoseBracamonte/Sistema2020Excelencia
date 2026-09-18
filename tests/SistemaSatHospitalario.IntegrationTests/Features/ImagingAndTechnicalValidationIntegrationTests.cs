using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class ImagingAndTechnicalValidationIntegrationTests : IntegrationTestBase
    {
        public ImagingAndTechnicalValidationIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task Imaging_GetPendingAndHistory_ShouldReturnRegisteredOrdersWithPatientInfo()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            int orderId = 0;
            var studyName = $"RX TORAX {Guid.NewGuid():N}"[..18];

            await ExecuteDbContextAsync(async db =>
            {
                var pac = new PacienteAdmision($"V-{Guid.NewGuid():N}"[..10], "PACIENTE IMAGING TEST", "04141234567", 8833, new DateTime(1992, 6, 15), "Valencia");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(pac, patientId);
                await db.PacientesAdmision.AddAsync(pac);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var orden = new OrdenImagen(cuentaId, patientId, pac.NombreCompleto, studyName, "RX");
                orden.RequiereInforme = true;
                await db.OrdenesImagenes.AddAsync(orden);
                await db.SaveChangesAsync();
                orderId = orden.Id;
            });

            Assert.True(orderId > 0);

            // Act 1: Obtener órdenes pendientes RX
            var pendingRes = await client.GetAsync("/api/Imaging/pending?type=RX");
            pendingRes.EnsureSuccessStatusCode();
            var pendingOrders = await pendingRes.Content.ReadFromJsonAsync<List<JsonElement>>();
            Assert.NotNull(pendingOrders);
            var matchedOrder = pendingOrders.FirstOrDefault(o => o.GetProperty("id").GetInt32() == orderId);
            Assert.True(matchedOrder.ValueKind != JsonValueKind.Undefined);
            Assert.Equal("PACIENTE IMAGING TEST", matchedOrder.GetProperty("pacienteNombre").GetString());
            Assert.Equal(studyName, matchedOrder.GetProperty("estudio").GetString());

            // Act 2: Obtener historial
            var historyRes = await client.GetAsync($"/api/Imaging/history?type=RX&search={studyName}");
            var historyContent = await historyRes.Content.ReadAsStringAsync();
            Assert.True(historyRes.IsSuccessStatusCode, $"Error en history ({historyRes.StatusCode}): {historyContent}");
            var historyOrders = await historyRes.Content.ReadFromJsonAsync<List<JsonElement>>();
            Assert.NotNull(historyOrders);
            Assert.Contains(historyOrders, o => o.GetProperty("id").GetInt32() == orderId);
        }

        [Fact]
        public async Task Imaging_CompleteOrder_ShouldUpdateStatusAndMarkServiceExecuted()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            int orderId = 0;
            var studyName = $"TOMO CRANEO {Guid.NewGuid():N}"[..18];

            await ExecuteDbContextAsync(async db =>
            {
                var pac = new PacienteAdmision($"V-{Guid.NewGuid():N}"[..10], "PACIENTE TOMO TEST", "04123334455", 8834, new DateTime(1985, 3, 22), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(pac, patientId);
                await db.PacientesAdmision.AddAsync(pac);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var detalle = new DetalleServicioCuenta(
                    cuentaId,
                    Guid.NewGuid(),
                    studyName,
                    150.00m,
                    30.00m,
                    1,
                    "Estudio",
                    null,
                    null,
                    null,
                    TipoServicioConstants.Tomo);
                await db.DetallesServicioCuenta.AddAsync(detalle);

                var orden = new OrdenImagen(cuentaId, patientId, pac.NombreCompleto, studyName, "TOMO");
                orden.RequiereInforme = true;
                await db.OrdenesImagenes.AddAsync(orden);
                await db.SaveChangesAsync();
                orderId = orden.Id;
            });

            // Act: Completar estudio cargando link e informe médico
            var completeDto = new
            {
                LinkInforme = "https://pacs.sat.hospital/viewer/tomo-001.dcm",
                Informe = "Tomografía computarizada de cráneo sin alteraciones patológicas agudas evidenciables.",
                ObservacionesMedico = "Estudio completado satisfactoriamente"
            };

            var postRes = await client.PostAsJsonAsync($"/api/Imaging/{orderId}/complete", completeDto);
            var postContent = await postRes.Content.ReadAsStringAsync();
            Assert.True(postRes.IsSuccessStatusCode, $"Error en complete order ({postRes.StatusCode}): {postContent}");

            // Assert: Verificar estado en BD
            await ExecuteDbContextAsync(async db =>
            {
                var ordenDb = await db.OrdenesImagenes.FindAsync(orderId);
                Assert.NotNull(ordenDb);
                Assert.Equal(EstadoOrdenImagen.Procesado, ordenDb.Estado);
                Assert.Equal("https://pacs.sat.hospital/viewer/tomo-001.dcm", ordenDb.LinkInforme);

                var detalleDb = await db.DetallesServicioCuenta
                    .FirstOrDefaultAsync(d => d.CuentaServicioId == cuentaId && d.Descripcion == studyName);
                Assert.NotNull(detalleDb);
                Assert.True(detalleDb.Realizado);
            });
        }

        [Fact]
        public async Task Imaging_GetUnprocessedReports_ShouldFilterPendingReports()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            int orderId = 0;
            var studyName = $"ECO ABDOMINAL {Guid.NewGuid():N}"[..18];

            await ExecuteDbContextAsync(async db =>
            {
                var pac = new PacienteAdmision($"V-{Guid.NewGuid():N}"[..10], "PACIENTE ECO TEST", "04245556677", 8835, new DateTime(1990, 8, 10), "Valencia");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(pac, patientId);
                await db.PacientesAdmision.AddAsync(pac);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var orden = new OrdenImagen(cuentaId, patientId, pac.NombreCompleto, studyName, "ECO");
                orden.RequiereInforme = true;
                orden.LinkInforme = null;
                orden.Estado = EstadoOrdenImagen.Pendiente;
                await db.OrdenesImagenes.AddAsync(orden);
                await db.SaveChangesAsync();
                orderId = orden.Id;
            });

            // Act: Consultar reportes sin procesar
            var res = await client.GetAsync("/api/Imaging/unprocessed-reports");
            res.EnsureSuccessStatusCode();
            var reports = await res.Content.ReadFromJsonAsync<List<JsonElement>>();

            // Assert
            Assert.NotNull(reports);
            Assert.Contains(reports, r => r.GetProperty("id").GetInt32() == orderId);
        }

        [Fact]
        public async Task Validation_DashboardAndExecute_ShouldValidateAppointmentsAndServices()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var docId = Guid.NewGuid();
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var citaId = Guid.NewGuid();
            var fechaHoy = DateTime.Today.AddHours(14);

            await ExecuteDbContextAsync(async db =>
            {
                var esp = await db.Especialidades.FirstOrDefaultAsync();
                var doc = new Medico("DR. VALIDACION TEST", esp?.Id ?? Guid.NewGuid(), 40.00m, "04149998877");
                typeof(Medico).GetProperty("Id")!.SetValue(doc, docId);
                await db.Medicos.AddAsync(doc);

                var pac = new PacienteAdmision($"V-{Guid.NewGuid():N}"[..10], "PACIENTE VALIDACION TEST", "04167778899", 8836, new DateTime(1995, 12, 1), "Maracay");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(pac, patientId);
                await db.PacientesAdmision.AddAsync(pac);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var cita = new CitaMedica(docId, patientId, cuentaId, fechaHoy, "Cita a validar técnicamente");
                typeof(CitaMedica).GetProperty("Id")!.SetValue(cita, citaId);
                await db.CitasMedicas.AddAsync(cita);

                await db.SaveChangesAsync();
            });

            // Act 1: Dashboard de validación
            var dateStr = fechaHoy.ToString("yyyy-MM-dd");
            var dashRes = await client.GetAsync($"/api/Validation/dashboard?fecha={dateStr}");
            dashRes.EnsureSuccessStatusCode();
            var dashboard = await dashRes.Content.ReadFromJsonAsync<ValidationDashboardDto>();
            Assert.NotNull(dashboard);
            Assert.Contains(dashboard.Citas, c => c.Id == citaId);

            // Act 2: Ejecutar validación técnica de la cita
            var valCmd = new ValidateTechnicalServiceCommand
            {
                TargetId = citaId,
                IsAppointment = true
            };
            var execRes = await client.PostAsJsonAsync("/api/Validation/execute", valCmd);
            var execContent = await execRes.Content.ReadAsStringAsync();
            Assert.True(execRes.IsSuccessStatusCode, $"Error en validation execute ({execRes.StatusCode}): {execContent}");
            var validated = await execRes.Content.ReadFromJsonAsync<bool>();
            Assert.True(validated);

            // Assert: Verificar en BD que la cita pasó a atendida
            await ExecuteDbContextAsync(async db =>
            {
                var citaDb = await db.CitasMedicas.FindAsync(citaId);
                Assert.NotNull(citaDb);
                Assert.Equal(EstadoCitaConstants.AtendidaId, citaDb.EstadoId);
            });
        }
    }
}
