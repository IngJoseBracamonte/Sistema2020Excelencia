using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Commands;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class PatientsAndAppointmentsIntegrationTests : IntegrationTestBase
    {
        public PatientsAndAppointmentsIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task SearchSurgicalPatients_ShouldReturnMatchingPatients()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var uniqueCedula = $"V-88{Guid.NewGuid():N}"[..11].ToUpper();
            var uniqueNombre = $"PACIENTE CIRUGIA {Guid.NewGuid():N}"[..22].ToUpper();
            var patientId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision(uniqueCedula, uniqueNombre, "04121112233", null, new DateTime(1985, 3, 15), "Maracay");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);
                await db.SaveChangesAsync();
            });

            // Act
            var response = await client.GetAsync($"/api/Patient/search/quirurgico?term={uniqueCedula[..6]}");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en search/quirurgico ({response.StatusCode}): {content}");
            var list = await response.Content.ReadFromJsonAsync<List<PatientDto>>();
            Assert.NotNull(list);
            Assert.Contains(list, p => p.Cedula == uniqueCedula && p.Nombre == uniqueNombre);
        }

        [Fact]
        public async Task RegisterSurgicalPatient_ShouldPersistNativePatient_AndReturnExistingOnDuplicate()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var cedula = $"V-99{Guid.NewGuid():N}"[..11].ToUpper();
            var command = new RegisterSurgicalPatientCommand
            {
                Cedula = cedula,
                Nombre = "CARLOS",
                Apellidos = "MENDOZA",
                Celular = "04245556677",
                Direccion = "Valencia, Carabobo",
                FechaNacimiento = new DateTime(1993, 7, 20)
            };

            // Act 1: Registro inicial
            var res1 = await client.PostAsJsonAsync("/api/Patient/registro-quirurgico", command);
            var content1 = await res1.Content.ReadAsStringAsync();
            Assert.True(res1.IsSuccessStatusCode, $"Error en registro-quirurgico ({res1.StatusCode}): {content1}");
            var dto1 = await res1.Content.ReadFromJsonAsync<PatientDto>();
            Assert.NotNull(dto1);
            Assert.Equal(cedula, dto1.Cedula);
            Assert.Equal("CARLOS MENDOZA", dto1.Nombre);

            // Act 2: Intento con la misma cédula (idempotencia en registro de admisión quirúrgica)
            var res2 = await client.PostAsJsonAsync("/api/Patient/registro-quirurgico", command);
            var dto2 = await res2.Content.ReadFromJsonAsync<PatientDto>();
            Assert.NotNull(dto2);
            Assert.Equal(dto1.Id, dto2.Id);

            // Assert persistence
            await ExecuteDbContextAsync(async db =>
            {
                var p = await db.PacientesAdmision.FirstOrDefaultAsync(x => x.CedulaPasaporte == cedula);
                Assert.NotNull(p);
                Assert.Null(p.IdPacienteLegacy);
            });
        }

        [Fact]
        public async Task UpdatePatient_ShouldModifyDetails_AndEnforceCedulaUniqueness()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var cedula1 = $"V-11{Guid.NewGuid():N}"[..11].ToUpper();
            var cedula2 = $"V-22{Guid.NewGuid():N}"[..11].ToUpper();
            var patientId1 = Guid.NewGuid();
            var patientId2 = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var p1 = new PacienteAdmision(cedula1, "PACIENTE UNO", "04141111111", null, new DateTime(1980, 1, 1), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(p1, patientId1);
                var p2 = new PacienteAdmision(cedula2, "PACIENTE DOS", "04142222222", null, new DateTime(1985, 2, 2), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(p2, patientId2);

                await db.PacientesAdmision.AddRangeAsync(p1, p2);
                await db.SaveChangesAsync();
            });

            // Act 1: Actualización válida de p1
            var updateCmd = new UpdatePatientCommand
            {
                Id = patientId1,
                Cedula = cedula1,
                Nombre = "PACIENTE UNO MODIFICADO",
                Apellidos = "APELLIDO",
                Celular = "99988877",
                CodigoCelular = "0412",
                Direccion = "Nueva Dirección Residencial"
            };
            var updateRes = await client.PutAsJsonAsync("/api/Patient", updateCmd);
            Assert.True(updateRes.IsSuccessStatusCode);

            // Act 2: Intento de cambiar cédula de p1 a la cédula de p2 (Conflicto de unicidad)
            var duplicateCmd = new UpdatePatientCommand
            {
                Id = patientId1,
                Cedula = cedula2, // Ya pertenece a p2
                Nombre = "PACIENTE UNO",
                Apellidos = "APELLIDO"
            };
            var conflictRes = await client.PutAsJsonAsync("/api/Patient", duplicateCmd);
            Assert.False(conflictRes.IsSuccessStatusCode);

            // Assert
            await ExecuteDbContextAsync(async db =>
            {
                var p1Db = await db.PacientesAdmision.FindAsync(patientId1);
                Assert.NotNull(p1Db);
                Assert.Contains("MODIFICADO", p1Db.NombreCorto);
                Assert.Equal("Nueva Dirección Residencial", p1Db.Direccion);
            });
        }

        [Fact]
        public async Task GetPatientHistory_ShouldReturnAccountsAndServiceDetails_WithoutNullReference()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision($"V-33{Guid.NewGuid():N}"[..11], "HISTORIAL PACIENTE TEST", "04143334455", 9901, new DateTime(1994, 6, 10), "Maracay");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                cuenta.AgregarServicio(Guid.NewGuid(), "CONSULTA MEDICINA GENERAL", 35.00m, 15.00m, 1, "CONSULTA", null);
                cuenta.Facturar(); // Facturada
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            // Act
            var response = await client.GetAsync($"/api/Patient/{patientId}/history");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en GetPatientHistory ({response.StatusCode}): {content}");
            var list = await response.Content.ReadFromJsonAsync<List<PatientHistoryDto>>();
            Assert.NotNull(list);
            Assert.NotEmpty(list);
            var historyItem = list.First();
            Assert.Equal(cuentaId, historyItem.CuentaId);
            Assert.Equal(35.00m, historyItem.Total);
            Assert.NotEmpty(historyItem.Servicios);
            Assert.Equal("CONSULTA MEDICINA GENERAL", historyItem.Servicios.First().Descripcion);
        }

        [Fact]
        public async Task Doctors_And_DoctorSchedule_ShouldReturnAvailableSlots()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var doctorId = Guid.NewGuid();
            var espId = Guid.NewGuid();
            var espName = $"PEDIATRIA-{Guid.NewGuid():N}"[..14].ToUpper();

            await ExecuteDbContextAsync(async db =>
            {
                var esp = new Especialidad(espName);
                typeof(Especialidad).GetProperty("Id")!.SetValue(esp, espId);
                await db.Especialidades.AddAsync(esp);

                var doc = new Medico("DR. GUSTAVO PEDIATRA", espId, 40.00m, "04149998877");
                typeof(Medico).GetProperty("Id")!.SetValue(doc, doctorId);
                await db.Medicos.AddAsync(doc);

                await db.SaveChangesAsync();
            });

            // Act 1: Get Doctors by Specialty
            var docRes = await client.GetAsync($"/api/Appointments/Doctors/{espName}");
            var docContent = await docRes.Content.ReadAsStringAsync();
            Assert.True(docRes.IsSuccessStatusCode, $"Error en DoctorsBySpecialty ({docRes.StatusCode}): {docContent}");
            var docList = await docRes.Content.ReadFromJsonAsync<List<DoctorDto>>();
            Assert.NotNull(docList);
            Assert.Contains(docList, d => d.Id == doctorId && d.Nombre == "DR. GUSTAVO PEDIATRA");

            // Act 2: Get Doctor Schedule
            var dateStr = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");
            var schedRes = await client.GetAsync($"/api/Appointments/Schedule/{doctorId}/{dateStr}");
            var schedContent = await schedRes.Content.ReadAsStringAsync();
            Assert.True(schedRes.IsSuccessStatusCode, $"Error en DoctorSchedule ({schedRes.StatusCode}): {schedContent}");
            var schedule = await schedRes.Content.ReadFromJsonAsync<DoctorScheduleResponse>();
            Assert.NotNull(schedule);
            Assert.Equal(doctorId, schedule.MedicoId);
            Assert.Equal("DR. GUSTAVO PEDIATRA", schedule.MedicoNombre);
        }

        [Fact]
        public async Task AgendarTurno_ShouldCreateAppointment_AndPreventCollision()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var doctorId = Guid.NewGuid();
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            int legacyId = 887766;

            await ExecuteDbContextAsync(async db =>
            {
                var esp = await db.Especialidades.FirstOrDefaultAsync();
                var espId = esp?.Id ?? Guid.NewGuid();

                var doc = new Medico("DR. HORARIOS TEST", espId, 50.00m, "04147778899");
                typeof(Medico).GetProperty("Id")!.SetValue(doc, doctorId);
                await db.Medicos.AddAsync(doc);

                var pac = new PacienteAdmision("V-55667788", "PACIENTE TURNO TEST", "04123334455", legacyId, new DateTime(1990, 5, 20), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(pac, patientId);
                await db.PacientesAdmision.AddAsync(pac);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            var fechaTurno = DateTime.Today.AddDays(2).AddHours(10); // 10:00 AM

            var agendarCmd = new AgendarTurnoCommand
            {
                MedicoId = doctorId,
                PacienteId = legacyId,
                CuentaServicioId = cuentaId,
                FechaHoraToma = fechaTurno,
                Comentario = "Consulta de control rutinario"
            };

            // Act 1: Primer agendamiento exitoso
            var res1 = await client.PostAsJsonAsync("/api/Appointments/Agendar", agendarCmd);
            var content1 = await res1.Content.ReadAsStringAsync();
            Assert.True(res1.IsSuccessStatusCode, $"Error en AgendarTurno ({res1.StatusCode}): {content1}");
            var json1 = await res1.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json1.TryGetProperty("turnoId", out var turnoIdProp));
            var turnoId = Guid.Parse(turnoIdProp.GetString()!);

            // Act 2: Intento de colisión en el mismo médico y horario exacto
            var res2 = await client.PostAsJsonAsync("/api/Appointments/Agendar", agendarCmd);
            Assert.Equal(HttpStatusCode.BadRequest, res2.StatusCode);
            var content2 = await res2.Content.ReadAsStringAsync();
            Assert.Contains("ya se encuentra ocupado", content2);

            // Act 3: Verificar visualización en Expediente de Citas
            var expRes = await client.GetAsync($"/api/Expediente/citas?date={fechaTurno:yyyy-MM-dd}");
            var expContent = await expRes.Content.ReadAsStringAsync();
            Assert.True(expRes.IsSuccessStatusCode, $"Error en Expediente/citas ({expRes.StatusCode}): {expContent}");
            var citas = await expRes.Content.ReadFromJsonAsync<List<ControlCitasDto>>();
            Assert.NotNull(citas);
            Assert.Contains(citas, c => c.Id == turnoId && c.Medico == "DR. HORARIOS TEST");

            // Act 4: Marcar cita como atendida
            var atenderRes = await client.PostAsync($"/api/Expediente/citas/{turnoId}/atender", null);
            Assert.True(atenderRes.IsSuccessStatusCode);

            await ExecuteDbContextAsync(async db =>
            {
                var citaDb = await db.CitasMedicas.FindAsync(turnoId);
                Assert.NotNull(citaDb);
                Assert.Equal(EstadoCitaConstants.AtendidaId, citaDb.EstadoId);
            });
        }
    }
}
