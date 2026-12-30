using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;
using SistemaSatHospitalario.Infrastructure.Services;
using SistemaSatHospitalario.UnitTests.Common;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class CierreCajaTrasladoYDinamicoTests
    {
        private static SatHospitalarioDbContext CreateInMemoryContext()
        {
            var options = new DbContextOptionsBuilder<SatHospitalarioDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            var context = new SatHospitalarioDbContext(options);
            context.Monedas.AddRange(
                new Moneda(1, "USD", "Dólar Estadounidense", "$", true),
                new Moneda(2, "VES", "Bolívar Soberano", "Bs.", false));
            context.SaveChanges();
            return context;
        }

        private static Mock<IUserResolverService> CreateUserResolverMock(Guid userId, string displayName = "Cajero Guardia")
        {
            var mock = new Mock<IUserResolverService>();
            mock.Setup(r => r.ResolveUserIdAsync(It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(displayName);
            mock.Setup(r => r.GetDisplayNameMapAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<Guid, string> { { userId, displayName } });
            return mock;
        }

        [Fact]
        public async Task CerrarCaja_TrasladaMontosDeclaradosAlTableroBovedaYExcelGuardia_InclusoEnGuardiaNocturna()
        {
            using var context = CreateInMemoryContext();
            var cajeroId = Guid.NewGuid();
            var userResolver = CreateUserResolverMock(cajeroId, "Dra. Guardia Nocturna");
            var currentUser = new FakeCurrentUserService(cajeroId, "guardia.nocturna", "Admin");

            var zelle = new CatalogoMetodoPago("ZELLE", "Zelle", 1, esVuelto: false, orden: 1);
            var pagoMovil = new CatalogoMetodoPago("PAGO MÓVIL", "Pago Movil", 2, esVuelto: false, orden: 2);
            var vueltoEfectivoUsd = new CatalogoMetodoPago("VUELTO EFECTIVO ($)", "Vuelto Efectivo USD", 1, esVuelto: true, orden: 3);
            var cashea = new CatalogoMetodoPago("cashea", "Cashea", 1, esVuelto: false, orden: 4);
            context.CatalogoMetodosPago.AddRange(zelle, pagoMovil, vueltoEfectivoUsd, cashea);

            // Guardia nocturna abierta el 28/12 a las 19:30 local y cerrada el 29/12 a las 06:50 local
            var aperturaLocal = new DateTime(2026, 12, 28, 19, 30, 0, DateTimeKind.Unspecified);
            var cierreLocal = new DateTime(2026, 12, 29, 6, 50, 0, DateTimeKind.Unspecified);
            var caja = new CajaDiaria(100m, 0m, cajeroId.ToString(), "guardia.nocturna", aperturaLocal);
            context.CajasDiarias.Add(caja);

            var recibo = new ReciboFactura(
                Guid.NewGuid(),
                Guid.NewGuid(),
                caja.Id,
                new ReciboFacturaMontos(50m, 90m, 10m),
                EstadoConstants.Borrador,
                "281226-01");
            recibo.AgregarDetallePago(zelle.Valor, zelle.Id, "ZEL-901", 100m, 100m, 1m, cajeroId);
            recibo.AgregarDetallePago(vueltoEfectivoUsd.Valor, vueltoEfectivoUsd.Id, "EFE-V1", 10m, 10m, 1m, cajeroId);
            recibo.AgregarDetallePago(pagoMovil.Valor, pagoMovil.Id, "PM-777", 2500m, 50m, 50m, cajeroId);
            context.RecibosFactura.Add(recibo);
            await context.SaveChangesAsync();

            // 1. Verificar GetMiTurnoCaja: marca TieneMovimientos solo en los 3 métodos con actividad (cashea queda en false)
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Caja:ArqueoCiegoCajeros"] = "true" })
                .Build();
            var cajeroCiego = new FakeCurrentUserService(cajeroId, "guardia.nocturna", "Cajero");
            var miTurnoCiego = await new GetMiTurnoCajaQueryHandler(context, cajeroCiego, config)
                .Handle(new GetMiTurnoCajaQuery(), CancellationToken.None);

            Assert.Equal(3, miTurnoCiego.Metodos.Count(m => m.TieneMovimientos));
            Assert.False(miTurnoCiego.Metodos.Single(m => m.MetodoPagoId == cashea.Id).TieneMovimientos);

            // 2. Confirmar cierre de turno (con vuelto en efectivo USD mayor que ingreso en efectivo USD, cubierto con FondoInicial = $100)
            var serverTime = new Mock<IServerTimeProvider>();
            serverTime.Setup(s => s.GetNowAsync(It.IsAny<CancellationToken>())).ReturnsAsync(cierreLocal);

            var cerrarHandler = new CerrarCajaCommandHandler(context, userResolver.Object, currentUser, serverTime.Object);
            var cierreResult = await cerrarHandler.Handle(new CerrarCajaCommand
            {
                CajaId = caja.Id,
                UsuarioId = cajeroId.ToString(),
                TasaReferenciaCierre = 50m,
                ConsolidarInmediatamente = true,
                Declaraciones = new List<MetodoDeclaradoDto>
                {
                    new() { MetodoPagoId = zelle.Id, MetodoPago = zelle.Valor, MontoIngreso = 100m },
                    new() { MetodoPagoId = vueltoEfectivoUsd.Id, MetodoPago = vueltoEfectivoUsd.Valor, MontoVueltos = 10m },
                    new() { MetodoPagoId = pagoMovil.Id, MetodoPago = pagoMovil.Valor, MontoIngreso = 2500m, TasaCambioAplicada = 50m }
                }
            }, CancellationToken.None);

            Assert.Equal(140m, cierreResult.TotalDeclaradoBaseUSD);
            Assert.Equal(0m, cierreResult.DiferenciaBaseUSD);
            Assert.Equal(90m, cierreResult.EfectivoFisicoUSD); // $100 fondo inicial - $10 vuelto entregado

            // 3. Verificar traslado al Tablero Administrativo y Bóveda del día de cierre (29/12)
            var tableroHandler = new GetTableroAdminCajaQueryHandler(context, userResolver.Object);
            var tablero = await tableroHandler.Handle(new GetTableroAdminCajaQuery
            {
                Desde = new DateTime(2026, 12, 29),
                Hasta = new DateTime(2026, 12, 29)
            }, CancellationToken.None);

            var turnoCerrado = Assert.Single(tablero.Turnos);
            Assert.Equal(caja.Id, turnoCerrado.CajaId);
            Assert.Equal(140m, turnoCerrado.TotalDeclaradoBaseUsd);
            Assert.Equal(90m, tablero.EfectivoFisicoUsd);
            Assert.Equal(100m, tablero.BancosUsd);
            Assert.Equal(2500m, tablero.BancosBs);
            Assert.Equal(50m, tablero.BancosBsEquivalenteUsd);

            // 4. Verificar traslado al Excel de Guardia del turno cerrado
            var guardiaHandler = new ExportCierreGuardiaQueryHandler(context, new ExcelService(), userResolver.Object);
            var excelBytes = await guardiaHandler.Handle(new ExportCierreGuardiaQuery
            {
                CajaId = caja.Id
            }, CancellationToken.None);

            Assert.NotEmpty(excelBytes);
            using var stream = new MemoryStream(excelBytes);
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheet("Cierre de Guardia");

            // TOTAL PAGO MOVIL (fila 4) y TOTAL ZELLE (fila 9) deben reflejar los montos trasladados
            var resumenDump = string.Join(" | ", Enumerable.Range(2, 12).Select(r => $"{r}:{sheet.Cell(r, 3).GetString()}='{sheet.Cell(r, 4).GetFormattedString()}'"));
            Assert.True(sheet.Cell("D4").TryGetValue<double>(out var pagoMovilVal), $"D4 sin número. Resumen: {resumenDump}");
            Assert.Equal(2500d, pagoMovilVal, 2);
            Assert.True(sheet.Cell("D9").TryGetValue<double>(out var zelleVal), $"D9 sin número. Resumen: {resumenDump}");
            Assert.Equal(100d, zelleVal, 2);
        }

        [Fact]
        public async Task ExportCierreGuardia_TrasladaMontoDeclaradoManualCuandoNoHayRecibosPrevios()
        {
            using var context = CreateInMemoryContext();
            var cajeroId = Guid.NewGuid();
            var userResolver = CreateUserResolverMock(cajeroId, "Cajero Diurno");
            var currentUser = new FakeCurrentUserService(cajeroId, "cajero.diurno", "Admin");

            var zelle = new CatalogoMetodoPago("ZELLE", "Zelle", 1, esVuelto: false, orden: 1);
            context.CatalogoMetodosPago.Add(zelle);

            var aperturaLocal = new DateTime(2026, 12, 29, 8, 0, 0, DateTimeKind.Unspecified);
            var cierreLocal = new DateTime(2026, 12, 29, 18, 0, 0, DateTimeKind.Unspecified);
            var caja = new CajaDiaria(0m, 0m, cajeroId.ToString(), "cajero.diurno", aperturaLocal);
            context.CajasDiarias.Add(caja);
            await context.SaveChangesAsync();

            var serverTime = new Mock<IServerTimeProvider>();
            serverTime.Setup(s => s.GetNowAsync(It.IsAny<CancellationToken>())).ReturnsAsync(cierreLocal);

            var cerrarHandler = new CerrarCajaCommandHandler(context, userResolver.Object, currentUser, serverTime.Object);
            await cerrarHandler.Handle(new CerrarCajaCommand
            {
                CajaId = caja.Id,
                UsuarioId = cajeroId.ToString(),
                TasaReferenciaCierre = 50m,
                Observaciones = "Declaración directa de lote",
                ConsolidarInmediatamente = true,
                Declaraciones = new List<MetodoDeclaradoDto>
                {
                    new() { MetodoPagoId = zelle.Id, MetodoPago = zelle.Valor, MontoIngreso = 75m, NumeroLoteReferencia = "LOTE-75" }
                }
            }, CancellationToken.None);

            var guardiaHandler = new ExportCierreGuardiaQueryHandler(context, new ExcelService(), userResolver.Object);
            var excelBytes = await guardiaHandler.Handle(new ExportCierreGuardiaQuery { CajaId = caja.Id }, CancellationToken.None);

            using var stream = new MemoryStream(excelBytes);
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheet("Cierre de Guardia");

            Assert.Equal(75d, sheet.Cell("D9").GetDouble(), 2);

            // También debe trasladarse al exportar por rango de guardia diurna (07:00 - 19:00)
            var excelRangoBytes = await guardiaHandler.Handle(new ExportCierreGuardiaQuery
            {
                FechaDesde = new DateTime(2026, 12, 29),
                HoraDesde = new TimeSpan(7, 0, 0),
                FechaHasta = new DateTime(2026, 12, 29),
                HoraHasta = new TimeSpan(19, 0, 0)
            }, CancellationToken.None);

            using var streamRango = new MemoryStream(excelRangoBytes);
            using var workbookRango = new XLWorkbook(streamRango);
            var sheetRango = workbookRango.Worksheet("Cierre de Guardia");
            Assert.Equal(75d, sheetRango.Cell("D9").GetDouble(), 2);
        }
    }
}
