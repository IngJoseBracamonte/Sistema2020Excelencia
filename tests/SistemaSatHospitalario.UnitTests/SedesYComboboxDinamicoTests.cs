using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class SedesYComboboxDinamicoTests
    {
        [Fact]
        public async Task DeleteSede_EsPrincipal_DebeLanzarInvalidOperationException()
        {
            var sedePrincipal = new Sede("SEDE-PRINCIPAL", "Almacén Central", true, SeedConstants.SedeId_Principal);
            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede> { sedePrincipal }.BuildMockDbSet().Object);

            var handler = new DeleteSedeCommandHandler(mockContext.Object);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new DeleteSedeCommand { Id = sedePrincipal.Id }, CancellationToken.None));
        }

        [Fact]
        public async Task DeleteSede_ConCamaOcupada_DebeBloquearDesactivacion()
        {
            var sedeUci = new Sede("SEDE-UCI", "Depósito UCI", false, SeedConstants.SedeId_UCI, TipoIngresoConstants.UciId);
            var camaUci = new AreaClinica(sedeUci.Id, "UCI-1", "Cama UCI 1");
            camaUci.MarcarComoOcupada();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede> { sedeUci }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica> { camaUci }.BuildMockDbSet().Object);

            var handler = new DeleteSedeCommandHandler(mockContext.Object);
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new DeleteSedeCommand { Id = sedeUci.Id }, CancellationToken.None));

            Assert.Contains("ocupados", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.True(sedeUci.Activo);
        }

        [Fact]
        public async Task DeleteSede_ConCuentaAbierta_DebeBloquearDesactivacion()
        {
            var sedePed = new Sede("SEDE-PED", "Pediatría", false, Guid.NewGuid(), TipoIngresoConstants.HospitalizacionId);
            var camaPed = new AreaClinica(sedePed.Id, "PED-1", "Cama Pediatría 1");
            typeof(AreaClinica).GetProperty(nameof(AreaClinica.Sede))?.SetValue(camaPed, sedePed);

            var cuenta = new CuentaServicios(Guid.NewGuid(), "Hospitalizacion", areaClinicaId: camaPed.Id);
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.AreaClinica))?.SetValue(cuenta, camaPed);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede> { sedePed }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica> { camaPed }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { cuenta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.StocksSedes).Returns(new List<StockSede>().BuildMockDbSet().Object);

            var handler = new DeleteSedeCommandHandler(mockContext.Object);
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new DeleteSedeCommand { Id = sedePed.Id }, CancellationToken.None));

            Assert.Contains("cuentas de pacientes abiertas", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task DeleteSede_ConStockMayorACero_DebeBloquearDesactivacion()
        {
            var sedeUci = new Sede("SEDE-UCI", "Depósito UCI", false, SeedConstants.SedeId_UCI, TipoIngresoConstants.UciId);
            var camaLibre = new AreaClinica(sedeUci.Id, "UCI-1", "Cama UCI 1");
            var stock = new StockSede(Guid.NewGuid(), sedeUci.Id, 5.00m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede> { sedeUci }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica> { camaLibre }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.StocksSedes).Returns(new List<StockSede> { stock }.BuildMockDbSet().Object);

            var handler = new DeleteSedeCommandHandler(mockContext.Object);
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new DeleteSedeCommand { Id = sedeUci.Id }, CancellationToken.None));

            Assert.Contains("stock", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task DeleteSede_SinCamasOcupadasNiCuentasNiStock_DebeDesactivarEnCascadaYActivarDebeReactivar()
        {
            var sedeMat = new Sede("SEDE-MAT", "Maternidad", false, Guid.NewGuid(), TipoIngresoConstants.HospitalizacionId);
            var camaLibre = new AreaClinica(sedeMat.Id, "MAT-1", "Sala Maternidad 1");

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede> { sedeMat }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica> { camaLibre }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.StocksSedes).Returns(new List<StockSede>().BuildMockDbSet().Object);

            var delHandler = new DeleteSedeCommandHandler(mockContext.Object);
            await delHandler.Handle(new DeleteSedeCommand { Id = sedeMat.Id }, CancellationToken.None);

            Assert.False(sedeMat.Activo);
            Assert.False(camaLibre.Activo);

            var actHandler = new ActivarSedeCommandHandler(mockContext.Object);
            await actHandler.Handle(new ActivarSedeCommand { Id = sedeMat.Id }, CancellationToken.None);

            Assert.True(sedeMat.Activo);
        }

        [Fact]
        public async Task GetSedesQuery_SoloClinicasActivas_DebeFiltrarPrincipalInactivasYNoClinicas()
        {
            var principal = new Sede("SEDE-PRINCIPAL", "Principal", true, SeedConstants.SedeId_Principal);
            var emergencia = new Sede("SEDE-EMG", "Emergencia", false, SeedConstants.SedeId_Emergencia, TipoIngresoConstants.EmergenciaId);
            var uciInactiva = new Sede("SEDE-UCI", "UCI", false, SeedConstants.SedeId_UCI, TipoIngresoConstants.UciId);
            uciInactiva.SetEstado(false);
            var pediatria = new Sede("SEDE-PED", "Pediatría", false, Guid.NewGuid(), TipoIngresoConstants.HospitalizacionId);
            var quirofano = new Sede("SEDE-CIRUGIA", "Quirófano", false, SeedConstants.SedeId_Cirugia, null);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Sedes).Returns(
                new List<Sede> { principal, emergencia, uciInactiva, pediatria, quirofano }.BuildMockDbSet().Object);

            var handler = new GetSedesQueryHandler(mockContext.Object);
            var clinicas = await handler.Handle(new GetSedesQuery
            {
                IncludeInactive = false,
                SoloClinicas = true
            }, CancellationToken.None);

            Assert.Equal(2, clinicas.Count);
            Assert.Contains(clinicas, s => s.Id == emergencia.Id && s.EsAreaAtencion && s.TipoIngresoId == TipoIngresoConstants.EmergenciaId);
            Assert.Contains(clinicas, s => s.Id == pediatria.Id && s.EsAreaAtencion && s.TipoIngresoId == TipoIngresoConstants.HospitalizacionId);
            Assert.DoesNotContain(clinicas, s => s.Id == uciInactiva.Id);
            Assert.DoesNotContain(clinicas, s => s.Id == principal.Id);
            Assert.DoesNotContain(clinicas, s => s.Id == quirofano.Id);
        }

        [Fact]
        public async Task RegistrarTrasladoArea_ConSedeConTipoIngresoId_DebeUsarTipoIngresoDeSedeEnBd()
        {
            var sedeUci = new Sede("SEDE-UCI", "UCI Adultos", false, SeedConstants.SedeId_UCI, TipoIngresoConstants.UciId);
            var camaUci = new AreaClinica(sedeUci.Id, "UCI-01", "Cama UCI 01");
            typeof(AreaClinica).GetProperty(nameof(AreaClinica.Sede))?.SetValue(camaUci, sedeUci);

            var cuenta = new CuentaServicios(Guid.NewGuid(), "Emergencia");
            var servicio = new ServicioClinico("HOSP-UCI-01", "Estancia UCI", 400m, "Hospitalario");

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { cuenta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica> { camaUci }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede> { sedeUci }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosClinicos).Returns(new List<ServicioClinico> { servicio }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.AuditLogs).Returns(new List<AuditLog>().BuildMockDbSet().Object);

            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new RegistrarTrasladoAreaCommandHandler(mockContext.Object, mockUser.Object);
            await handler.Handle(new RegistrarTrasladoAreaCommand
            {
                CuentaId = cuenta.Id,
                CamaDestinoId = camaUci.Id,
                AreaDestino = "Cama Nueva Sin Keyword",
                MontoACobrarUsd = 400m,
                CantidadHoras = 24
            }, CancellationToken.None);

            Assert.Equal(TipoIngresoConstants.UciId, cuenta.TipoIngresoId);
            Assert.Equal(camaUci.Id, cuenta.AreaClinicaId);
        }
    }
}
