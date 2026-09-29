using System;
using System.Linq;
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
using SistemaSatHospitalario.WebAPI.Controllers.Admision;
using SistemaSatHospitalario.WebAPI.DTOs.Pabellon;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class PabellonQuirurgicoFullLifecycleIntegrationTests : IntegrationTestBase
    {
        public PabellonQuirurgicoFullLifecycleIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task CrearOrdenCirugia_ShouldPersistWithNormalized3FNTeam_AndScheduledState()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var medicoId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-60111222", "CIRUGIA PACIENTE TEST", "04141234567", 9701, new DateTime(1989, 7, 10), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var esp = await db.Especialidades.FirstOrDefaultAsync();
                var espId = esp?.Id ?? Guid.NewGuid();
                if (esp == null)
                {
                    esp = new Especialidad("Cirugía General");
                    typeof(Especialidad).GetProperty("Id")!.SetValue(esp, espId);
                    await db.Especialidades.AddAsync(esp);
                }

                var medico = new Medico("DR. CIRUJANO PRINCIPAL", espId, 50.00m, "04149876543");
                typeof(Medico).GetProperty("Id")!.SetValue(medico, medicoId);
                await db.Medicos.AddAsync(medico);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            var command = new CrearOrdenCirugiaCommand
            {
                PacienteId = patientId,
                CuentaServicioId = cuentaId,
                DescripcionCirugia = "APENDICECTOMIA LAPAROSCOPICA",
                PrecioBaseUsd = 800.00m,
                PrecioDerechoSalaUsd = 200.00m,
                MedicoId = medicoId,
                FechaHoraProgramada = DateTime.UtcNow.AddDays(1),
                SalaQuirofano = "Quirófano 1",
                ModalidadAnestesia = "General",
                EsAlquilado = false
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Pabellon/Ordenes", command);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en CrearOrdenCirugia ({response.StatusCode}): {content}");
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.TryGetProperty("id", out var idProp));
            var ordenId = Guid.Parse(idProp.GetString()!);

            await ExecuteDbContextAsync(async db =>
            {
                var orden = await db.OrdenesCirugia.FirstOrDefaultAsync(o => o.Id == ordenId);
                Assert.NotNull(orden);
                Assert.Equal("APENDICECTOMIA LAPAROSCOPICA", orden.DescripcionCirugia);
                Assert.Equal(800.00m, orden.PrecioBaseUsd);
                Assert.Equal(EstadoCirugiaConstants.Programada, orden.Estado);
            });
        }

        [Fact]
        public async Task CambiarEstadoCirugia_Workflow_EnEspera_EnCirugia_Finalizado()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var medicoId = Guid.NewGuid();
            Guid ordenId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-60222333", "TRANSICIONES CIRUGIA TEST", "04142345678", 9702, new DateTime(1995, 2, 14), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var esp = await db.Especialidades.FirstOrDefaultAsync();
                if (esp == null)
                {
                    esp = new Especialidad("TRAUMATOLOGIA");
                    await db.Especialidades.AddAsync(esp);
                    await db.SaveChangesAsync();
                }
                var espId = esp.Id;
                var medico = new Medico("DR. TRAUMATOLOGO", espId, 60.00m, "04143456789");
                typeof(Medico).GetProperty("Id")!.SetValue(medico, medicoId);
                await db.Medicos.AddAsync(medico);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var orden = new OrdenCirugia(cuentaId, patientId, "ARTROSCOPIA DE RODILLA", 950.00m, medicoId, DateTime.UtcNow.AddHours(2), "admin");
                typeof(OrdenCirugia).GetProperty("Id")!.SetValue(orden, Guid.NewGuid());
                ordenId = orden.Id;
                await db.OrdenesCirugia.AddAsync(orden);

                await db.SaveChangesAsync();
            });

            // 1. Iniciar Espera (Preoperatorio)
            var cmdEspera = new CambiarEstadoCirugiaCommand
            {
                OrdenCirugiaId = ordenId,
                NuevoEstado = EstadoCirugiaConstants.EnEspera
            };
            var resEspera = await client.PostAsJsonAsync("/api/Pabellon/Ordenes/Estado", cmdEspera);
            resEspera.EnsureSuccessStatusCode();

            // 2. Iniciar Cirugía (Intraoperatorio)
            var cmdCirugia = new CambiarEstadoCirugiaCommand
            {
                OrdenCirugiaId = ordenId,
                NuevoEstado = EstadoCirugiaConstants.EnCirugia
            };
            var resCirugia = await client.PostAsJsonAsync("/api/Pabellon/Ordenes/Estado", cmdCirugia);
            resCirugia.EnsureSuccessStatusCode();

            // 3. Finalizar Cirugía (Postoperatorio)
            var cmdFinalizar = new CambiarEstadoCirugiaCommand
            {
                OrdenCirugiaId = ordenId,
                NuevoEstado = EstadoCirugiaConstants.Finalizado
            };
            var resFinalizar = await client.PostAsJsonAsync("/api/Pabellon/Ordenes/Estado", cmdFinalizar);
            resFinalizar.EnsureSuccessStatusCode();

            // Assert final en base de datos
            await ExecuteDbContextAsync(async db =>
            {
                var orden = await db.OrdenesCirugia.FirstOrDefaultAsync(o => o.Id == ordenId);
                Assert.NotNull(orden);
                Assert.Equal(EstadoCirugiaConstants.Finalizado, orden.Estado);
            });
        }

        [Fact]
        public async Task RequisitosCirugia_AddToggleRemove_ShouldManageChecklistDynamically()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var medicoId = Guid.NewGuid();
            Guid ordenId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-60333444", "CHECKLIST CIRUGIA TEST", "04144567890", 9703, new DateTime(1982, 10, 5), "Valencia");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var esp = await db.Especialidades.FirstOrDefaultAsync();
                if (esp == null)
                {
                    esp = new Especialidad("CIRUGIA GENERAL");
                    await db.Especialidades.AddAsync(esp);
                    await db.SaveChangesAsync();
                }
                var espId = esp.Id;
                var medico = new Medico("DR. EVALUADOR", espId, 40.00m, "04145678901");
                typeof(Medico).GetProperty("Id")!.SetValue(medico, medicoId);
                await db.Medicos.AddAsync(medico);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var orden = new OrdenCirugia(cuentaId, patientId, "HERNIOPLASTIA INGUINAL", 700.00m, medicoId, DateTime.UtcNow.AddHours(3), "admin");
                typeof(OrdenCirugia).GetProperty("Id")!.SetValue(orden, Guid.NewGuid());
                ordenId = orden.Id;
                await db.OrdenesCirugia.AddAsync(orden);

                await db.SaveChangesAsync();
            });

            // Act 1: Agregar Requisito
            var addReq = new AddRequisitoToOrdenCirugiaRequest
            {
                Nombre = "Consentimiento Informado Firmado",
                Descripcion = "Firma legal del paciente o representante"
            };
            var addRes = await client.PostAsJsonAsync($"/api/Pabellon/Ordenes/{ordenId}/Requisitos", addReq);
            addRes.EnsureSuccessStatusCode();
            var addJson = await addRes.Content.ReadFromJsonAsync<JsonElement>();
            var requisitoId = Guid.Parse(addJson.GetProperty("id").GetString()!);

            // Act 2: Marcar como cumplido (Toggle)
            var toggleReq = new ToggleRequisitoRequest { Cumplido = true };
            var toggleRes = await client.PatchAsJsonAsync($"/api/Pabellon/Ordenes/{ordenId}/Requisitos/{requisitoId}", toggleReq);
            toggleRes.EnsureSuccessStatusCode();

            await ExecuteDbContextAsync(async db =>
            {
                var req = await db.OrdenesCirugiaRequisitos.FirstOrDefaultAsync(r => r.Id == requisitoId);
                Assert.NotNull(req);
                Assert.True(req.Cumplido);
            });

            // Act 3: Remover Requisito
            var delRes = await client.DeleteAsync($"/api/Pabellon/Ordenes/{ordenId}/Requisitos/{requisitoId}");
            delRes.EnsureSuccessStatusCode();

            await ExecuteDbContextAsync(async db =>
            {
                var req = await db.OrdenesCirugiaRequisitos.FirstOrDefaultAsync(r => r.Id == requisitoId);
                Assert.Null(req);
            });
        }

        [Fact]
        public async Task ReprogramarCirugia_ShouldRequireNewDateAndMotive()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var medicoId = Guid.NewGuid();
            Guid ordenId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-60444555", "REPROGRAMAR CIRUGIA TEST", "04146789012", 9704, new DateTime(1990, 8, 22), "Maracay");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var esp = await db.Especialidades.FirstOrDefaultAsync();
                var espId = esp?.Id ?? Guid.NewGuid();
                var medico = new Medico("DR. REPROGRAMADOR", espId, 50.00m, "04147890123");
                typeof(Medico).GetProperty("Id")!.SetValue(medico, medicoId);
                await db.Medicos.AddAsync(medico);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var orden = new OrdenCirugia(cuentaId, patientId, "COLECISTECTOMIA", 850.00m, medicoId, DateTime.UtcNow.AddDays(1), "admin");
                typeof(OrdenCirugia).GetProperty("Id")!.SetValue(orden, Guid.NewGuid());
                ordenId = orden.Id;
                await db.OrdenesCirugia.AddAsync(orden);

                await db.SaveChangesAsync();
            });

            var nuevaFecha = DateTime.UtcNow.AddDays(3);
            var command = new ReprogramarCirugiaCommand
            {
                OrdenCirugiaId = ordenId,
                NuevaFechaHora = nuevaFecha,
                Motivo = "Paciente en ayuno incompleto por recomendación médica"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Pabellon/Reprogramar", command);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en ReprogramarCirugia ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var orden = await db.OrdenesCirugia.FirstOrDefaultAsync(o => o.Id == ordenId);
                Assert.NotNull(orden);
                Assert.Equal(nuevaFecha.Date, orden.FechaHoraProgramada.Date);
            });
        }

        [Fact]
        public async Task TrasladarPacienteCirugia_PreQuirurgico_TrasladoA_Quirofano_DebeRetenerCamaOrigen_Y_PonerEnEspera()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var medicoId = Guid.NewGuid();
            var camaOrigenId = Guid.NewGuid();
            var quirofanoId = Guid.NewGuid();
            Guid ordenId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-60555666", "PACIENTE TRASLADO QUIROFANO", "04141112233", 9705, new DateTime(1992, 3, 15), "Valencia");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var esp = await db.Especialidades.FirstOrDefaultAsync();
                var espId = esp?.Id ?? Guid.NewGuid();
                var medico = new Medico("DR. TRASLADO CIRUJANO", espId, 60.00m, "04142223344");
                typeof(Medico).GetProperty("Id")!.SetValue(medico, medicoId);
                await db.Medicos.AddAsync(medico);

                var camaOrigen = new AreaClinica(SeedConstants.SedeId_Hospitalizacion, "HAB-TEST-101", "Habitación 101 Test", true, null, camaOrigenId, SeedConstants.ClasificacionId_Cama);
                camaOrigen.MarcarComoOcupada();
                await db.AreasClinicas.AddAsync(camaOrigen);

                var quirofano = new AreaClinica(SeedConstants.SedeId_Cirugia, "QUIRO-TEST-01", "Quirófano 1 Test", true, null, quirofanoId, SeedConstants.ClasificacionId_Quirofano);
                await db.AreasClinicas.AddAsync(quirofano);

                var cuenta = new CuentaServicios(patientId, "Particular", convenioId: null, areaClinicaId: camaOrigenId, subAreaClinica: "Hospitalizacion - Habitación 101 Test");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var orden = new OrdenCirugia(cuentaId, patientId, "HERNIOPLASTIA INGUINAL", 700.00m, medicoId, DateTime.UtcNow.AddHours(2), "admin");
                typeof(OrdenCirugia).GetProperty("Id")!.SetValue(orden, Guid.NewGuid());
                ordenId = orden.Id;
                await db.OrdenesCirugia.AddAsync(orden);

                await db.SaveChangesAsync();
            });

            var request = new TrasladarPacienteCirugiaRequest
            {
                SedeDestinoId = SeedConstants.SedeId_Cirugia,
                AreaClinicaCamaId = quirofanoId,
                Observacion = "Traslado a Pabellón Quirófano 1 para inicio de acto quirúrgico"
            };

            // Act
            var response = await client.PostAsJsonAsync($"/api/Pabellon/Ordenes/{ordenId}/Traslado", request);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en TrasladarPaciente pre-quirúrgico ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var orden = await db.OrdenesCirugia.FirstOrDefaultAsync(o => o.Id == ordenId);
                Assert.NotNull(orden);
                Assert.Equal(EstadoCirugiaConstants.EnEspera, orden.Estado);
                Assert.Equal(quirofanoId, orden.AreaClinicaId);
                Assert.Equal(camaOrigenId, orden.AreaClinicaOrigenId);

                var camaOrig = await db.AreasClinicas.FirstOrDefaultAsync(a => a.Id == camaOrigenId);
                Assert.NotNull(camaOrig);
                Assert.Equal(EstadoUbicacion.RetencionQuirurgica, camaOrig.Estado);

                var quiro = await db.AreasClinicas.FirstOrDefaultAsync(a => a.Id == quirofanoId);
                Assert.NotNull(quiro);
                Assert.Equal(EstadoUbicacion.Ocupada, quiro.Estado);

                var cta = await db.CuentasServicios.FirstOrDefaultAsync(c => c.Id == cuentaId);
                Assert.NotNull(cta);
                Assert.Equal(quirofanoId, cta.AreaClinicaId);
                Assert.Equal(camaOrigenId, cta.CamaRetenidaId);
            });
        }

        [Fact]
        public async Task TrasladarPacienteCirugia_PostQuirurgico_TrasladoA_UCI_DebeLiberarQuirofano_Y_OcuparNuevaCama()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var medicoId = Guid.NewGuid();
            var quirofanoId = Guid.NewGuid();
            var uciCamaId = Guid.NewGuid();
            Guid ordenId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-60777888", "PACIENTE POST-OPERATORIO UCI", "04143334455", 9706, new DateTime(1975, 11, 20), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var esp = await db.Especialidades.FirstOrDefaultAsync();
                var espId = esp?.Id ?? Guid.NewGuid();
                var medico = new Medico("DR. CIRUJANO POSTOP", espId, 70.00m, "04145556677");
                typeof(Medico).GetProperty("Id")!.SetValue(medico, medicoId);
                await db.Medicos.AddAsync(medico);

                var quirofano = new AreaClinica(SeedConstants.SedeId_Cirugia, "QUIRO-POST-01", "Quirófano 1 Post", true, null, quirofanoId, SeedConstants.ClasificacionId_Quirofano);
                quirofano.MarcarComoOcupada();
                await db.AreasClinicas.AddAsync(quirofano);

                var uciCama = new AreaClinica(SeedConstants.SedeId_UCI, "UCI-TEST-01", "Cama UCI 1 Test", true, null, uciCamaId, SeedConstants.ClasificacionId_Cama);
                await db.AreasClinicas.AddAsync(uciCama);

                var cuenta = new CuentaServicios(patientId, "Particular", convenioId: null, areaClinicaId: quirofanoId, subAreaClinica: "Cirugía - Quirófano 1 Post");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var orden = new OrdenCirugia(cuentaId, patientId, "BYPASS CORONARIO", 3500.00m, medicoId, DateTime.UtcNow, "admin", areaClinicaId: quirofanoId, sedeQuirofanoId: SeedConstants.SedeId_Cirugia);
                typeof(OrdenCirugia).GetProperty("Id")!.SetValue(orden, Guid.NewGuid());
                typeof(OrdenCirugia).GetProperty("Estado")!.SetValue(orden, EstadoCirugiaConstants.Finalizado);
                ordenId = orden.Id;
                await db.OrdenesCirugia.AddAsync(orden);

                await db.SaveChangesAsync();
            });

            var request = new TrasladarPacienteCirugiaRequest
            {
                SedeDestinoId = SeedConstants.SedeId_UCI,
                AreaClinicaCamaId = uciCamaId,
                Observacion = "Traslado a UCI para vigilancia post-operatoria intensiva",
                MontoEstanciaUsd = 150.00m
            };

            // Act
            var response = await client.PostAsJsonAsync($"/api/Pabellon/Ordenes/{ordenId}/Traslado", request);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en TrasladarPaciente post-quirúrgico ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var orden = await db.OrdenesCirugia.FirstOrDefaultAsync(o => o.Id == ordenId);
                Assert.NotNull(orden);
                Assert.Equal(uciCamaId, orden.AreaClinicaId);

                var quiro = await db.AreasClinicas.FirstOrDefaultAsync(a => a.Id == quirofanoId);
                Assert.NotNull(quiro);
                Assert.Equal(EstadoUbicacion.Disponible, quiro.Estado);

                var uci = await db.AreasClinicas.FirstOrDefaultAsync(a => a.Id == uciCamaId);
                Assert.NotNull(uci);
                Assert.Equal(EstadoUbicacion.Ocupada, uci.Estado);

                var cta = await db.CuentasServicios.FirstOrDefaultAsync(c => c.Id == cuentaId);
                Assert.NotNull(cta);
                Assert.Equal(uciCamaId, cta.AreaClinicaId);
                Assert.Null(cta.CamaRetenidaId);
            });
        }
    }
}
