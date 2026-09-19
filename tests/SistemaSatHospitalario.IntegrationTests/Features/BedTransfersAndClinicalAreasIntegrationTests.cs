using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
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
    public class BedTransfersAndClinicalAreasIntegrationTests : IntegrationTestBase
    {
        public BedTransfersAndClinicalAreasIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task AreaClinica_CRUD_ShouldManageClinicalAreas()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            Guid sedeId = SeedConstants.SedeId_Principal;
            var uniqueCode = $"AC-{Guid.NewGuid():N}"[..8].ToUpper();
            var uniqueName = $"SALA OBSERVACION {uniqueCode}";

            // Act 1: Crear Área Clínica
            var createCmd = new CreateAreaClinicaCommand
            {
                SedeId = sedeId,
                Codigo = uniqueCode,
                Nombre = uniqueName
            };
            var createRes = await client.PostAsJsonAsync("/api/AreaClinica", createCmd);
            var createContent = await createRes.Content.ReadAsStringAsync();
            Assert.True(createRes.IsSuccessStatusCode, $"Error en create AreaClinica ({createRes.StatusCode}): {createContent}");
            var areaId = await createRes.Content.ReadFromJsonAsync<Guid>();
            Assert.NotEqual(Guid.Empty, areaId);

            // Act 2: Listar por sede
            var listRes = await client.GetAsync($"/api/AreaClinica?sedeId={sedeId}");
            listRes.EnsureSuccessStatusCode();
            var areas = await listRes.Content.ReadFromJsonAsync<List<AreaClinicaDto>>();
            Assert.NotNull(areas);
            Assert.Contains(areas, a => a.Id == areaId && a.Codigo == uniqueCode);

            // Act 3: Monitoreo de camas
            var monRes = await client.GetAsync("/api/AreaClinica/monitoreo");
            monRes.EnsureSuccessStatusCode();

            // Act 4: Actualizar Área Clínica
            var updateCmd = new UpdateAreaClinicaCommand
            {
                Id = areaId,
                Codigo = uniqueCode,
                Nombre = $"{uniqueName} MODIFICADO",
                Activo = true
            };
            var putRes = await client.PutAsJsonAsync($"/api/AreaClinica/{areaId}", updateCmd);
            Assert.True(putRes.IsSuccessStatusCode);

            // Act 5: Desactivar / Eliminar
            var delRes = await client.DeleteAsync($"/api/AreaClinica/{areaId}");
            Assert.True(delRes.IsSuccessStatusCode);

            // Act 6: Reactivar
            var patchRes = await client.PatchAsync($"/api/AreaClinica/{areaId}/activar", null);
            Assert.True(patchRes.IsSuccessStatusCode);
        }

        [Fact]
        public async Task CreateAreaClinica_WhenClasificacionNotSpecified_ShouldDefaultToCamaAndAppearInMonitoreo()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            Guid sedeId = SeedConstants.SedeId_Hospitalizacion;
            var uniqueCode = $"CAMA-{Guid.NewGuid():N}"[..8].ToUpper();
            var uniqueName = $"CAMA TEST {uniqueCode}";

            // Act 1: Crear Cama sin especificar ClasificacionId
            var createCmd = new CreateAreaClinicaCommand
            {
                SedeId = sedeId,
                Codigo = uniqueCode,
                Nombre = uniqueName,
                EsAreaAdmision = true
            };
            var createRes = await client.PostAsJsonAsync("/api/AreaClinica", createCmd);
            Assert.True(createRes.IsSuccessStatusCode);
            var areaId = await createRes.Content.ReadFromJsonAsync<Guid>();

            // Act 2: Verificar que aparece en Monitoreo de Camas
            var monRes = await client.GetAsync("/api/AreaClinica/monitoreo");
            monRes.EnsureSuccessStatusCode();
            var camas = await monRes.Content.ReadFromJsonAsync<List<CamaMonitoreoDto>>();
            Assert.NotNull(camas);
            var nuevaCama = camas.FirstOrDefault(c => c.CamaId == areaId);
            Assert.NotNull(nuevaCama);
            Assert.Equal(SeedConstants.ClasificacionId_Cama, nuevaCama.ClasificacionId);
            Assert.True(nuevaCama.EsAreaAdmision);
        }

        [Fact]
        public async Task CreateAreaClinica_WhenSedeIsCirugia_ShouldDefaultToQuirofano()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            Guid sedeId = SeedConstants.SedeId_Cirugia;
            var uniqueCode = $"QX-{Guid.NewGuid():N}"[..8].ToUpper();
            var uniqueName = $"QUIROFANO TEST {uniqueCode}";

            // Act: Crear Área en Sede Cirugía sin clasificacion explicita
            var createCmd = new CreateAreaClinicaCommand
            {
                SedeId = sedeId,
                Codigo = uniqueCode,
                Nombre = uniqueName
            };
            var createRes = await client.PostAsJsonAsync("/api/AreaClinica", createCmd);
            Assert.True(createRes.IsSuccessStatusCode);
            var areaId = await createRes.Content.ReadFromJsonAsync<Guid>();

            // Assert: Verificar en listado de áreas que tiene ClasificacionId de Quirofano
            var listRes = await client.GetAsync($"/api/AreaClinica?sedeId={sedeId}");
            listRes.EnsureSuccessStatusCode();
            var areas = await listRes.Content.ReadFromJsonAsync<List<AreaClinicaDto>>();
            Assert.NotNull(areas);
            var nuevoQx = areas.FirstOrDefault(a => a.Id == areaId);
            Assert.NotNull(nuevoQx);
            Assert.Equal(SeedConstants.ClasificacionId_Quirofano, nuevoQx.ClasificacionId);
        }

        [Fact]
        public async Task Enfermeria_CambioCama_ShouldSwitchBedsWithoutFinancialCharges()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var bedAId = Guid.NewGuid();
            var bedBId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var pac = new PacienteAdmision($"V-{Guid.NewGuid():N}"[..10], "PACIENTE CAMBIO CAMA", "04140001122", 8840, new DateTime(1988, 5, 10), "Valencia");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(pac, patientId);
                await db.PacientesAdmision.AddAsync(pac);

                var camaA = new AreaClinica(SeedConstants.SedeId_Principal, $"CA-{Guid.NewGuid():N}"[..6], "CAMA HOSP 101");
                typeof(AreaClinica).GetProperty("Id")!.SetValue(camaA, bedAId);
                camaA.MarcarComoOcupada();
                await db.AreasClinicas.AddAsync(camaA);

                var camaB = new AreaClinica(SeedConstants.SedeId_Principal, $"CB-{Guid.NewGuid():N}"[..6], "CAMA HOSP 102");
                typeof(AreaClinica).GetProperty("Id")!.SetValue(camaB, bedBId);
                await db.AreasClinicas.AddAsync(camaB);

                var cuenta = new CuentaServicios(patientId, EstadoConstants.Hospitalizacion);
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                cuenta.AsignarAreaClinica(bedAId, camaA.Nombre);
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            // Act: Ejecutar cambio de cama
            var cambioCmd = new RegistrarCambioCamaCommand
            {
                CuentaId = cuentaId,
                CamaDestinoId = bedBId
            };
            var res = await client.PostAsJsonAsync("/api/Enfermeria/CambioCama", cambioCmd);
            var content = await res.Content.ReadAsStringAsync();
            Assert.True(res.IsSuccessStatusCode, $"Error en CambioCama ({res.StatusCode}): {content}");
            var result = await res.Content.ReadFromJsonAsync<RegistrarCambioCamaResult>();
            Assert.NotNull(result);
            Assert.True(result.Exitoso);

            // Assert: Verificar en BD que camaA se liberó y camaB está ocupada
            await ExecuteDbContextAsync(async db =>
            {
                var camaA = await db.AreasClinicas.FindAsync(bedAId);
                var camaB = await db.AreasClinicas.FindAsync(bedBId);
                var cuenta = await db.CuentasServicios.Include(c => c.Detalles).FirstOrDefaultAsync(c => c.Id == cuentaId);

                Assert.NotNull(camaA);
                Assert.NotNull(camaB);
                Assert.NotNull(cuenta);

                Assert.Equal(EstadoUbicacion.Disponible, camaA.Estado);
                Assert.Equal(EstadoUbicacion.Ocupada, camaB.Estado);
                Assert.Equal(bedBId, cuenta.AreaClinicaId);
                Assert.Empty(cuenta.Detalles); // Cero recargos financieros
            });
        }

        [Fact]
        public async Task Enfermeria_TrasladoArea_ShouldApplyHourlyChargesAndMovePatient()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var bedDestinoId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var pac = new PacienteAdmision($"V-{Guid.NewGuid():N}"[..10], "PACIENTE TRASLADO AREA", "04129998877", 8841, new DateTime(1982, 11, 20), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(pac, patientId);
                await db.PacientesAdmision.AddAsync(pac);

                var camaDest = new AreaClinica(SeedConstants.SedeId_Principal, $"CU-{Guid.NewGuid():N}"[..6], "CAMA UCI 01");
                typeof(AreaClinica).GetProperty("Id")!.SetValue(camaDest, bedDestinoId);
                await db.AreasClinicas.AddAsync(camaDest);

                var cuenta = new CuentaServicios(patientId, EstadoConstants.Emergencia);
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            // Act: Traslado de Emergencia a UCI con recargo de horas
            var trasladoCmd = new RegistrarTrasladoAreaCommand
            {
                CuentaId = cuentaId,
                AreaDestino = "UCI",
                CamaDestinoId = bedDestinoId,
                CantidadHoras = 6,
                MontoACobrarUsd = 180.00m,
                Observacion = "Traslado urgente por descompensación respiratoria"
            };

            var res = await client.PostAsJsonAsync("/api/Enfermeria/TrasladoArea", trasladoCmd);
            var content = await res.Content.ReadAsStringAsync();
            Assert.True(res.IsSuccessStatusCode, $"Error en TrasladoArea ({res.StatusCode}): {content}");
            var result = await res.Content.ReadFromJsonAsync<RegistrarTrasladoAreaResult>();
            Assert.NotNull(result);
            Assert.True(result.Exitoso);

            // Assert: Verificar en BD que se cargó el servicio financiero
            await ExecuteDbContextAsync(async db =>
            {
                var cuentaDb = await db.CuentasServicios
                    .Include(c => c.Detalles)
                    .FirstOrDefaultAsync(c => c.Id == cuentaId);

                Assert.NotNull(cuentaDb);
                Assert.Equal(bedDestinoId, cuentaDb.AreaClinicaId);
                Assert.Contains(cuentaDb.Detalles, d => d.Precio == 180.00m);
            });
        }

        [Fact]
        public async Task Enfermeria_AltaPaciente_ShouldDischargePatientAndFreeBed()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var bedId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var pac = new PacienteAdmision($"V-{Guid.NewGuid():N}"[..10], "PACIENTE ALTA TEST", "04241112233", 8842, new DateTime(1975, 7, 3), "Maracay");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(pac, patientId);
                await db.PacientesAdmision.AddAsync(pac);

                var cama = new AreaClinica(SeedConstants.SedeId_Principal, $"AL-{Guid.NewGuid():N}"[..6], "CAMA HOSP 205");
                typeof(AreaClinica).GetProperty("Id")!.SetValue(cama, bedId);
                cama.MarcarComoOcupada();
                await db.AreasClinicas.AddAsync(cama);

                var cuenta = new CuentaServicios(patientId, EstadoConstants.Hospitalizacion);
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                cuenta.AsignarAreaClinica(bedId, cama.Nombre);
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            // Act: Registrar alta del paciente
            var altaCmd = new RegistrarAltaPacienteCommand
            {
                PacienteId = patientId,
                AdmisionId = cuentaId,
                TipoAlta = TipoAltaEnum.Normal,
                Observaciones = "Alta médica por recuperación total",
                ConfirmadoPorEnfermeriaSinSolvencia = true
            };

            var res = await client.PostAsJsonAsync("/api/Enfermeria/Alta", altaCmd);
            var content = await res.Content.ReadAsStringAsync();
            Assert.True(res.IsSuccessStatusCode, $"Error en Alta ({res.StatusCode}): {content}");
            var result = await res.Content.ReadFromJsonAsync<RegistrarAltaPacienteResult>();
            Assert.NotNull(result);
            Assert.True(result.Exitoso);

            // Assert: Verificar en BD que la cama quedó libre
            await ExecuteDbContextAsync(async db =>
            {
                var camaDb = await db.AreasClinicas.FindAsync(bedId);
                Assert.NotNull(camaDb);
                Assert.Equal(EstadoUbicacion.Disponible, camaDb.Estado);
            });
        }
    }
}
