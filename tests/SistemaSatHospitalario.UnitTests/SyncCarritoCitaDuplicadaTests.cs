using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Application.Common.Strategies;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Legacy;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class SyncCarritoCitaDuplicadaTests
    {
        private static Mock<IApplicationDbContext> CreateBaseContext(
            List<PacienteAdmision> pacientes,
            List<ServicioClinico> servicios,
            List<Medico> medicos,
            List<CitaMedica> citas)
        {
            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacientes.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosClinicos).Returns(servicios.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Medicos).Returns(medicos.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CitasMedicas).Returns(citas.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Insumos).Returns(new List<Insumo>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ConvenioPerfilPrecios).Returns(new List<ConvenioPerfilPrecio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.HonorariosMedicosServicios).Returns(new List<HonorarioMedicoServicio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.PreciosServicioConvenio).Returns(new List<PrecioServicioConvenio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.AuditLogsPrecios).Returns(new List<LogAuditoriaPrecio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ConfiguracionGeneral).Returns(new List<ConfiguracionGeneral>().BuildMockDbSet().Object);
            return mockContext;
        }

        [Fact]
        public async Task SyncCarrito_ConConsultationLoadingStrategyFactory_DebeCrearSoloUnaCitaYUnSoloTurnoEnControlCitas()
        {
            // Arrange: Simula el grafo real de DI donde SyncCarritoCommandHandler recibe IServiceLoadingStrategyFactory con ConsultationLoadingStrategy
            var especialidad = new Especialidad("GINECOLOGIA");
            var medico = new Medico("DRA. LISBETH HERRERA", especialidad.Id, honorarioBase: 40m, telefono: "04141112233");
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);

            var paciente = new PacienteAdmision("27655805", "JULIO GONZALEZ", "5779238");
            var cuenta = new CuentaServicios(paciente.Id, EstadoConstants.Particular);
            var servicio = new ServicioClinico("CONS-GIN", "CONSULTA GINECOLOGIA", 20m, "Consulta")
            {
                Category = ServiceCategoryConstants.Consultation,
                TipoServicioId = TipoServicioConstants.Medico,
                HonorarioBase = 20m
            };
            servicio.SetEspecialidad(especialidad.Id);

            var citasPersistidas = new List<CitaMedica>();
            var mockContext = CreateBaseContext(
                new List<PacienteAdmision> { paciente },
                new List<ServicioClinico> { servicio },
                new List<Medico> { medico },
                citasPersistidas);

            var mockRepo = new Mock<IBillingRepository>();
            mockRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuenta.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(cuenta);
            mockRepo.Setup(r => r.ExisteCitaSimultaneaAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid medId, DateTime hora, CancellationToken _) =>
                    citasPersistidas.Any(c => c.MedicoId == medId && c.HoraPautada == hora && c.EstadoId != EstadoCitaConstants.CanceladaId));
            mockRepo.Setup(r => r.AgregarCitaMedicaAsync(It.IsAny<CitaMedica>(), It.IsAny<CancellationToken>()))
                .Callback<CitaMedica, CancellationToken>((c, _) =>
                {
                    typeof(CitaMedica).GetProperty(nameof(CitaMedica.Medico))?.SetValue(c, medico);
                    typeof(CitaMedica).GetProperty(nameof(CitaMedica.CuentaServicio))?.SetValue(c, cuenta);
                    citasPersistidas.Add(c);
                })
                .Returns(Task.CompletedTask);

            var mockMediator = new Mock<IMediator>();
            var strategies = new IServiceLoadingStrategy[]
            {
                new ConsultationLoadingStrategy(mockRepo.Object, mockContext.Object, mockMediator.Object),
                new FallbackLoadingStrategy()
            };
            var strategyFactory = new ServiceLoadingStrategyFactory(strategies);

            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new SyncCarritoCommandHandler(
                mockRepo.Object,
                mockContext.Object,
                new Mock<ILegacyLabRepository>().Object,
                new Mock<IHonorariumMapperService>().Object,
                new Mock<IInventoryService>().Object,
                new Mock<ILogger<SyncCarritoCommandHandler>>().Object,
                mockUser.Object,
                strategyFactory);

            var horaCita = new DateTime(2026, 11, 23, 8, 0, 0, DateTimeKind.Unspecified);
            var command = new SyncCarritoCommand
            {
                PacienteId = paciente.Id,
                CuentaId = cuenta.Id,
                TipoIngreso = EstadoConstants.Particular,
                IsPrivilegedUser = true,
                Items = new List<ServicioCarritoDto>
                {
                    new ServicioCarritoDto
                    {
                        ServicioId = servicio.Id.ToString(),
                        Descripcion = servicio.Descripcion,
                        Precio = 60m,
                        Honorario = 40m,
                        Cantidad = 1,
                        TipoServicio = "CONSULTA",
                        MedicoId = medico.Id,
                        HoraCita = horaCita
                    }
                }
            };

            // Act
            var syncResult = await handler.Handle(command, CancellationToken.None);

            // Assert: Una sola cita registrada (sin duplicado a las 08:00)
            Assert.NotNull(syncResult);
            mockRepo.Verify(r => r.AgregarCitaMedicaAsync(It.IsAny<CitaMedica>(), It.IsAny<CancellationToken>()), Times.Once);
            Assert.Single(citasPersistidas);
            Assert.Equal(horaCita, citasPersistidas[0].HoraPautada);

            // Control de citas debe listar un único Turno #1 a las 08:00
            var controlCitasContext = new Mock<IApplicationDbContext>();
            var detallesDb = cuenta.Detalles.ToList();
            detallesDb.ForEach(d => d.AsignarMedicoResponsable(medico.Id, 40m));
            controlCitasContext.Setup(c => c.CitasMedicas).Returns(citasPersistidas.BuildMockDbSet().Object);
            controlCitasContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            controlCitasContext.Setup(c => c.DetallesServicioCuenta).Returns(detallesDb.BuildMockDbSet().Object);
            controlCitasContext.Setup(c => c.SegurosConvenios).Returns(new List<SeguroConvenio>().BuildMockDbSet().Object);

            var controlHandler = new GetControlCitasQueryHandler(controlCitasContext.Object);
            var rows = await controlHandler.Handle(new GetControlCitasQuery { Date = horaCita.Date }, CancellationToken.None);

            Assert.Single(rows);
            Assert.Equal(1, rows[0].Turno);
            Assert.Equal(horaCita, rows[0].Hora);
        }

        [Fact]
        public async Task ConsultationLoadingStrategy_CuandoYaExisteCitaActivaEnCuentaYMedico_DebeOmitirDuplicado()
        {
            var especialidad = new Especialidad("GINECOLOGIA");
            var medico = new Medico("DRA. LISBETH HERRERA", especialidad.Id, honorarioBase: 40m);
            var paciente = new PacienteAdmision("27655805", "JULIO GONZALEZ", "5779238");
            var cuenta = new CuentaServicios(paciente.Id, EstadoConstants.Particular);
            var horaCita = new DateTime(2026, 11, 23, 8, 0, 0, DateTimeKind.Unspecified);

            var citaExistente = new CitaMedica(medico.Id, paciente.Id, cuenta.Id, horaCita);
            var citasDb = new List<CitaMedica> { citaExistente };

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(citasDb.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica>().BuildMockDbSet().Object);

            var mockRepo = new Mock<IBillingRepository>();
            var strategy = new ConsultationLoadingStrategy(mockRepo.Object, mockContext.Object, new Mock<IMediator>().Object);

            var request = new CargarServicioACuentaCommand
            {
                PacienteId = paciente.Id,
                TipoIngreso = EstadoConstants.Particular,
                Descripcion = "CONSULTA GINECOLOGIA",
                MedicoId = medico.Id,
                HoraCita = horaCita
            };
            var detalle = cuenta.AgregarServicio(Guid.NewGuid(), "CONSULTA GINECOLOGIA", new ServicioItemPrecios(60m, 40m, 1m));

            await strategy.ExecuteAsync(request, cuenta, paciente, detalle, null, CancellationToken.None);

            mockRepo.Verify(r => r.AgregarCitaMedicaAsync(It.IsAny<CitaMedica>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ConsultationLoadingStrategy_CuandoCitaPreviaFueCancelada_DebePermitirAgendarNuevaCita()
        {
            var especialidad = new Especialidad("GINECOLOGIA");
            var medico = new Medico("DRA. LISBETH HERRERA", especialidad.Id, honorarioBase: 40m);
            var paciente = new PacienteAdmision("27655805", "JULIO GONZALEZ", "5779238");
            var cuenta = new CuentaServicios(paciente.Id, EstadoConstants.Particular);
            var horaCita = new DateTime(2026, 11, 23, 8, 0, 0, DateTimeKind.Unspecified);

            var citaCancelada = new CitaMedica(medico.Id, paciente.Id, cuenta.Id, horaCita);
            citaCancelada.Cancelar();
            var citasDb = new List<CitaMedica> { citaCancelada };

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(citasDb.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica>().BuildMockDbSet().Object);

            var mockRepo = new Mock<IBillingRepository>();
            mockRepo.Setup(r => r.ExisteCitaSimultaneaAsync(medico.Id, horaCita, It.IsAny<CancellationToken>())).ReturnsAsync(false);

            var strategy = new ConsultationLoadingStrategy(mockRepo.Object, mockContext.Object, new Mock<IMediator>().Object);
            var request = new CargarServicioACuentaCommand
            {
                PacienteId = paciente.Id,
                TipoIngreso = EstadoConstants.Particular,
                Descripcion = "CONSULTA GINECOLOGIA",
                MedicoId = medico.Id,
                HoraCita = horaCita,
                Comentario = "Reagendada"
            };
            var detalle = cuenta.AgregarServicio(Guid.NewGuid(), "CONSULTA GINECOLOGIA", new ServicioItemPrecios(60m, 40m, 1m));

            await strategy.ExecuteAsync(request, cuenta, paciente, detalle, null, CancellationToken.None);

            mockRepo.Verify(r => r.AgregarCitaMedicaAsync(
                It.Is<CitaMedica>(c => c.HoraPautada == horaCita && c.Comentario == "Reagendada"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task UpdateCatalogItem_Y_GetUnifiedCatalog_ConsultaConPrecio20YHonorario20_DebeMantenerValoresSeparados()
        {
            var servicio = new ServicioClinico("CONS-01", "CONSULTA GENERAL", 10m, "CONSULTA")
            {
                Category = ServiceCategoryConstants.Consultation,
                TipoServicioId = TipoServicioConstants.Medico,
                HonorarioBase = 5m,
                Activo = true
            };

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.ServiciosClinicos).Returns(new List<ServicioClinico> { servicio }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosSugerencias).Returns(new List<ServicioSugerencia>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.HonorariosMedicosServicios).Returns(new List<HonorarioMedicoServicio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(new List<ServicioInsumoReceta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.Insumos).Returns(new List<Insumo>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.PreciosServicioConvenio).Returns(new List<PrecioServicioConvenio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.TasaCambio).Returns(new List<TasaCambio> { new TasaCambio(50m) }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var updateHandler = new UpdateCatalogItemCommandHandler(mockContext.Object, mockUser.Object);
            var updated = await updateHandler.Handle(new UpdateCatalogItemCommand
            {
                Id = servicio.Id,
                Codigo = "CONS-01",
                Descripcion = "CONSULTA GENERAL",
                PrecioUsd = 20m,
                HonorarioBase = 20m,
                Tipo = "CONSULTA",
                TipoServicioId = TipoServicioConstants.Medico,
                Activo = true
            }, CancellationToken.None);

            Assert.True(updated);
            Assert.Equal(20m, servicio.PrecioBase);
            Assert.Equal(20m, servicio.HonorarioBase);

            var mockLegacy = new Mock<ILegacyLabRepository>();
            mockLegacy.Setup(l => l.GetAvailableProfilesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<PerfilLegacy>());

            var catalogHandler = new GetUnifiedCatalogQueryHandler(mockContext.Object, mockLegacy.Object, new Mock<ILogger<GetUnifiedCatalogQueryHandler>>().Object);
            var dtoList = await catalogHandler.Handle(new GetUnifiedCatalogQuery(), CancellationToken.None);

            var dto = Assert.Single(dtoList, x => x.Id == servicio.Id.ToString());
            Assert.Equal(20m, dto.PrecioUsd);
            Assert.Equal(20m, dto.HonorarioBase);
        }

        [Fact]
        public async Task SyncCarrito_ParticularSinHoraCita_DebeCrearCitaOrdenDeLlegadaYAsignarMedicoResponsable()
        {
            var especialidad = new Especialidad("GINECOLOGIA");
            var medico = new Medico("DRA. KARELIS RAMIREZ", especialidad.Id, honorarioBase: 40m, telefono: "04141112233");
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);

            var paciente = new PacienteAdmision("27655805", "JULIO GONZALEZ", "5779238");
            var cuenta = new CuentaServicios(paciente.Id, EstadoConstants.Particular);
            var servicio = new ServicioClinico("CONS-GIN", "CONSULTA GINECOLOGIA", 20m, "Consulta")
            {
                Category = ServiceCategoryConstants.Consultation,
                TipoServicioId = TipoServicioConstants.Medico,
                HonorarioBase = 20m
            };
            servicio.SetEspecialidad(especialidad.Id);

            var citasPersistidas = new List<CitaMedica>();
            var mockContext = CreateBaseContext(
                new List<PacienteAdmision> { paciente },
                new List<ServicioClinico> { servicio },
                new List<Medico> { medico },
                citasPersistidas);

            var mockRepo = new Mock<IBillingRepository>();
            mockRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuenta.Id, It.IsAny<CancellationToken>())).ReturnsAsync(cuenta);
            mockRepo.Setup(r => r.ExisteCitaSimultaneaAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Guid medId, DateTime hora, CancellationToken _) =>
                    citasPersistidas.Any(c => c.MedicoId == medId && c.HoraPautada == hora && c.EstadoId != EstadoCitaConstants.CanceladaId));
            mockRepo.Setup(r => r.AgregarCitaMedicaAsync(It.IsAny<CitaMedica>(), It.IsAny<CancellationToken>()))
                .Callback<CitaMedica, CancellationToken>((c, _) => citasPersistidas.Add(c))
                .Returns(Task.CompletedTask);

            var strategyFactory = new ServiceLoadingStrategyFactory(new IServiceLoadingStrategy[]
            {
                new ConsultationLoadingStrategy(mockRepo.Object, mockContext.Object, new Mock<IMediator>().Object),
                new FallbackLoadingStrategy()
            });

            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new SyncCarritoCommandHandler(
                mockRepo.Object,
                mockContext.Object,
                new Mock<ILegacyLabRepository>().Object,
                new Mock<IHonorariumMapperService>().Object,
                new Mock<IInventoryService>().Object,
                new Mock<ILogger<SyncCarritoCommandHandler>>().Object,
                mockUser.Object,
                strategyFactory);

            var command = new SyncCarritoCommand
            {
                PacienteId = paciente.Id,
                CuentaId = cuenta.Id,
                TipoIngreso = EstadoConstants.Particular,
                IsPrivilegedUser = true,
                Items = new List<ServicioCarritoDto>
                {
                    new ServicioCarritoDto
                    {
                        ServicioId = servicio.Id.ToString(),
                        Descripcion = servicio.Descripcion,
                        Precio = 60m,
                        Honorario = 40m,
                        Cantidad = 1,
                        TipoServicio = "CONSULTA",
                        MedicoId = medico.Id,
                        HoraCita = null
                    }
                }
            };

            var result = await handler.Handle(command, CancellationToken.None);

            Assert.NotNull(result);
            var cita = Assert.Single(citasPersistidas);
            Assert.Equal("Orden de llegada", cita.Comentario);
            Assert.Equal(VenezuelaTimeHelper.Now().Date, cita.HoraPautada.Date);
            var detalle = Assert.Single(cuenta.Detalles);
            Assert.Equal(medico.Id, detalle.MedicoResponsableId);
        }

        [Fact]
        public async Task ConsultationLoadingStrategy_SinHoraCita_CuandoYaExisteCitaActivaEnCuenta_DebeOmitirDuplicado()
        {
            var especialidad = new Especialidad("MEDICINA INTERNA");
            var medico = new Medico("DR. PEREZ", especialidad.Id, honorarioBase: 35m);
            var paciente = new PacienteAdmision("20111222", "ANA ROJAS", "04140001122");
            var cuenta = new CuentaServicios(paciente.Id, EstadoConstants.Particular);

            var citaExistente = new CitaMedica(medico.Id, paciente.Id, cuenta.Id, VenezuelaTimeHelper.Now(), "Orden de llegada");
            var citasDb = new List<CitaMedica> { citaExistente };

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(citasDb.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica>().BuildMockDbSet().Object);

            var mockRepo = new Mock<IBillingRepository>();
            var strategy = new ConsultationLoadingStrategy(mockRepo.Object, mockContext.Object, new Mock<IMediator>().Object);

            var request = new CargarServicioACuentaCommand
            {
                PacienteId = paciente.Id,
                TipoIngreso = EstadoConstants.Particular,
                Descripcion = "CONSULTA MEDICINA INTERNA",
                MedicoId = medico.Id,
                HoraCita = null
            };
            var detalle = cuenta.AgregarServicio(Guid.NewGuid(), "CONSULTA MEDICINA INTERNA", new ServicioItemPrecios(55m, 35m, 1m));

            await strategy.ExecuteAsync(request, cuenta, paciente, detalle, null, CancellationToken.None);

            mockRepo.Verify(r => r.AgregarCitaMedicaAsync(It.IsAny<CitaMedica>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task RemoveServicioDeCuenta_ConsultaSinHoraCita_DebeCancelarCitaActivaPorCuentaYMedico()
        {
            var pacienteId = Guid.NewGuid();
            var medicoId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, EstadoConstants.Particular);
            var detalle = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "CONSULTA GINECOLOGIA",
                new ServicioItemPrecios(60m, 40m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            detalle.AsignarMedicoResponsable(medicoId, 40m);

            var mockRepo = new Mock<IBillingRepository>();
            mockRepo.Setup(r => r.ObtenerCuentaPorIdAsync(cuenta.Id, It.IsAny<CancellationToken>())).ReturnsAsync(cuenta);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.OrdenesImagenes).Returns(new List<OrdenImagen>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);

            var handler = new RemoveServicioDeCuentaCommandHandler(mockRepo.Object, mockContext.Object);

            var ok = await handler.Handle(new RemoveServicioDeCuentaCommand
            {
                CuentaId = cuenta.Id,
                DetalleId = detalle.Id,
                MedicoId = null,
                HoraCita = null
            }, CancellationToken.None);

            Assert.True(ok);
            mockRepo.Verify(r => r.CancelarCitaMedicaAsync(cuenta.Id, medicoId, null, It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
