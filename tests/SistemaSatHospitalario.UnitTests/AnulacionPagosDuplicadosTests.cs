using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Commands.Inventario;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Inventario;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class AnulacionPagosDuplicadosTests
    {
        private readonly Guid _adminUserId = Guid.NewGuid();

        private Mock<ICurrentUserService> CreateAdminUserMock()
        {
            var mock = new Mock<ICurrentUserService>();
            mock.Setup(u => u.UserId).Returns(_adminUserId);
            mock.Setup(u => u.UserName).Returns("admin.hospital");
            mock.Setup(u => u.IsAdmin()).Returns(true);
            return mock;
        }

        [Fact]
        public async Task AnularDetallePago_CuandoExisteSobrepagoDuplicado_EliminaExcedenteYMantieneCuentaCobrada()
        {
            // Arrange (AAA): Cuenta de $100 con dos pagos idénticos de $100 (total pagado $200 por doble clic)
            var cuentaId = Guid.NewGuid();
            var pacienteId = Guid.NewGuid();
            var metodoZelle = new CatalogoMetodoPago("Zelle", "ZELLE", 1);

            var recibo = new ReciboFactura(
                cuentaId,
                pacienteId,
                null,
                new ReciboFacturaMontos(50.00m, 100.00m, 100.00m),
                EstadoConstants.Borrador,
                "281126-01");

            recibo.AgregarDetallePago("ZELLE", metodoZelle.Id, "REF-DUP-001", 100.00m, 100.00m, 1.0m, _adminUserId);
            recibo.AgregarDetallePago("ZELLE", metodoZelle.Id, "REF-DUP-001", 100.00m, 100.00m, 1.0m, _adminUserId);

            var pagoOriginal = recibo.DetallesPago.First();
            var pagoDuplicado = recibo.DetallesPago.Last();
            typeof(DetallePago).GetProperty(nameof(DetallePago.ReciboFactura))?.SetValue(pagoOriginal, recibo);
            typeof(DetallePago).GetProperty(nameof(DetallePago.ReciboFactura))?.SetValue(pagoDuplicado, recibo);

            var ar = new CuentaPorCobrar(cuentaId, pacienteId, 100.00m, 100.00m);

            var mockContext = new Mock<IApplicationDbContext>();
            var mockAudit = new Mock<IUserAuditLogger>();
            var mockNotification = new Mock<INotificationService>();
            var mockUser = CreateAdminUserMock();

            var detallesList = recibo.DetallesPago.ToList();
            mockContext.Setup(c => c.DetallesPago).Returns(detallesList.BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura> { recibo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { ar }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new AnularDetallePagoCommandHandler(
                mockContext.Object,
                mockUser.Object,
                mockAudit.Object,
                mockNotification.Object);

            // Act
            var result = await handler.Handle(new AnularDetallePagoCommand
            {
                DetallePagoId = pagoDuplicado.Id,
                Motivo = "Pago duplicado por error de doble clic en taquilla"
            }, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.True(pagoDuplicado.Anulado);
            Assert.Equal(_adminUserId, pagoDuplicado.UsuarioAnulacionId);
            Assert.Equal("Pago duplicado por error de doble clic en taquilla", pagoDuplicado.MotivoAnulacion);
            Assert.False(pagoOriginal.Anulado);

            Assert.Equal(100.00m, recibo.ObtenerTotalPagadoBase());
            Assert.Equal(0.00m, recibo.MontoVueltoUSD);
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.Equal(0.00m, ar.SaldoPendienteBase);

            mockAudit.Verify(a => a.LogActionAsync(
                "admin.hospital",
                "ANULACION_PAGO_PACIENTE",
                cuentaId,
                It.Is<string>(s => s.Contains("REF-DUP-001"))), Times.Once);
        }

        [Fact]
        public async Task AnularDetallePago_CuandoDejaSaldoPendiente_ReabreCuentaPorCobrarAParcialYPuedeRestaurarse()
        {
            // Arrange: Cuenta de $200 con dos abonos de $100 (estaba Cobrada). Se anula uno -> queda Parcial ($100 pendiente).
            var cuentaId = Guid.NewGuid();
            var pacienteId = Guid.NewGuid();
            var metodoPagoMovil = new CatalogoMetodoPago("Pago Móvil", "PAGO_MOVIL", 2);

            var recibo = new ReciboFactura(
                cuentaId,
                pacienteId,
                null,
                new ReciboFacturaMontos(80.00m, 200.00m, 0.00m),
                EstadoConstants.Borrador,
                "281126-02");

            recibo.AgregarDetallePago("PAGO_MOVIL", metodoPagoMovil.Id, "998877", 8000.00m, 100.00m, 80.00m, _adminUserId);
            recibo.AgregarDetallePago("PAGO_MOVIL", metodoPagoMovil.Id, "998878", 8000.00m, 100.00m, 80.00m, _adminUserId);

            foreach (var dp in recibo.DetallesPago)
            {
                typeof(DetallePago).GetProperty(nameof(DetallePago.ReciboFactura))?.SetValue(dp, recibo);
            }

            var segundoAbono = recibo.DetallesPago.Last();
            var ar = new CuentaPorCobrar(cuentaId, pacienteId, 200.00m, 200.00m);

            var mockContext = new Mock<IApplicationDbContext>();
            var mockAudit = new Mock<IUserAuditLogger>();
            var mockNotification = new Mock<INotificationService>();
            var mockUser = CreateAdminUserMock();

            mockContext.Setup(c => c.DetallesPago).Returns(recibo.DetallesPago.ToList().BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura> { recibo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { ar }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var anularHandler = new AnularDetallePagoCommandHandler(
                mockContext.Object,
                mockUser.Object,
                mockAudit.Object,
                mockNotification.Object);

            // Act 1: Anular segundo abono
            var resAnular = await anularHandler.Handle(new AnularDetallePagoCommand
            {
                DetallePagoId = segundoAbono.Id,
                Motivo = "Referencia cargada en cuenta equivocada"
            }, CancellationToken.None);

            // Assert 1: Pasa a Parcial con $100 pendientes y notifica por SignalR
            Assert.Equal(100.00m, resAnular.NuevoTotalPagadoUSD);
            Assert.Equal(100.00m, resAnular.NuevoSaldoPendienteUSD);
            Assert.Equal(EstadoConstants.Parcial, ar.Estado);
            Assert.Equal(100.00m, ar.SaldoPendienteBase);
            mockNotification.Verify(n => n.BroadcastARBalanceUpdateAsync(
                It.Is<ARBalanceUpdateNotificationDto>(dto => dto.ArId == ar.Id && dto.SaldoPendiente == 100.00m),
                It.IsAny<CancellationToken>()), Times.Once);

            // Act 2: Restaurar el abono anulado por error
            var restaurarHandler = new RestaurarDetallePagoCommandHandler(
                mockContext.Object,
                mockUser.Object,
                mockAudit.Object,
                mockNotification.Object);

            var restaurado = await restaurarHandler.Handle(new RestaurarDetallePagoCommand
            {
                DetallePagoId = segundoAbono.Id
            }, CancellationToken.None);

            // Assert 2: Vuelve a Cobrada ($0 pendiente)
            Assert.True(restaurado);
            Assert.False(segundoAbono.Anulado);
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.Equal(0.00m, ar.SaldoPendienteBase);
        }

        [Fact]
        public async Task AnularDetallePago_EnCajaCerrada_RecalculaDeclaracionesPostCierreYRegistraAuditLogPersistente()
        {
            // Arrange: Caja Diaria ya cerrada con sobrepago duplicado ($40 físicos declarados vs $80 en sistema -> -$40 diferencia)
            var cajaCerrada = new CajaDiaria(0m, 0m, _adminUserId.ToString(), "cajero1");
            cajaCerrada.CerrarPorAsistente(40.00m, 80.00m, -40.00m);

            var cuentaId = Guid.NewGuid();
            var pacienteId = Guid.NewGuid();
            var metodoEfectivo = new CatalogoMetodoPago("Efectivo USD", "Dolar Efectivo", 1);

            var declaracionCaja = new CajaDeclaracionMetodo(
                cajaCerrada.Id,
                metodoEfectivo.Id,
                new CajaDeclaracionMontos(
                    MontoIngresado: 40.00m,
                    MontoVueltos: 0.00m,
                    MontoEsperadoIngreso: 80.00m,
                    MontoEsperadoVueltos: 0.00m,
                    DiferenciaOriginal: -40.00m,
                    DiferenciaBase: -40.00m));

            var recibo = new ReciboFactura(
                cuentaId,
                pacienteId,
                cajaCerrada.Id,
                new ReciboFacturaMontos(50.00m, 40.00m, 40.00m),
                EstadoConstants.Borrador,
                "281126-03");
            typeof(ReciboFactura).GetProperty(nameof(ReciboFactura.CajaDiaria))?.SetValue(recibo, cajaCerrada);

            recibo.AgregarDetallePago("Dolar Efectivo", metodoEfectivo.Id, "S/R", 40.00m, 40.00m, 1.0m, _adminUserId);
            recibo.AgregarDetallePago("Dolar Efectivo", metodoEfectivo.Id, "S/R", 40.00m, 40.00m, 1.0m, _adminUserId);

            foreach (var dp in recibo.DetallesPago)
            {
                typeof(DetallePago).GetProperty(nameof(DetallePago.ReciboFactura))?.SetValue(dp, recibo);
                typeof(DetallePago).GetProperty(nameof(DetallePago.MetodoPagoNav))?.SetValue(dp, metodoEfectivo);
            }

            var duplicado = recibo.DetallesPago.Last();
            var auditLogsMemory = new List<AuditLog>();
            var mockAuditDbSet = auditLogsMemory.BuildMockDbSet();
            mockAuditDbSet
                .Setup(d => d.AddAsync(It.IsAny<AuditLog>(), It.IsAny<CancellationToken>()))
                .Callback<AuditLog, CancellationToken>((log, _) => auditLogsMemory.Add(log))
                .Returns((AuditLog log, CancellationToken _) => ValueTask.FromResult<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<AuditLog>>(null!));

            var mockContext = new Mock<IApplicationDbContext>();
            var mockAudit = new Mock<IUserAuditLogger>();
            var mockNotification = new Mock<INotificationService>();

            mockContext.Setup(c => c.DetallesPago).Returns(recibo.DetallesPago.ToList().BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura> { recibo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(new List<CatalogoMetodoPago> { metodoEfectivo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CajasDeclaracionesMetodos).Returns(new List<CajaDeclaracionMetodo> { declaracionCaja }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AuditLogs).Returns(mockAuditDbSet.Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new AnularDetallePagoCommandHandler(
                mockContext.Object,
                CreateAdminUserMock().Object,
                mockAudit.Object,
                mockNotification.Object);

            // Act 1: Anular duplicado después de haber hecho el cierre de caja
            var result = await handler.Handle(new AnularDetallePagoCommand
            {
                DetallePagoId = duplicado.Id,
                Motivo = "Corrección post-cierre autorizada por administración"
            }, CancellationToken.None);

            // Assert 1: Permite anular, recalcula esperado del cierre a $40 (diferencia $0) y deja log en BD + archivo
            Assert.True(result.CajaEstabaCerrada);
            Assert.True(duplicado.Anulado);
            Assert.Equal(40.00m, declaracionCaja.MontoEsperadoIngreso);
            Assert.Equal(0.00m, declaracionCaja.DiferenciaOriginal);
            Assert.Equal(0.00m, declaracionCaja.DiferenciaBase);

            Assert.Single(auditLogsMemory);
            Assert.Equal("ANULACION_PAGO_PACIENTE", auditLogsMemory[0].ActionType);
            Assert.Contains("CAJA CERRADA", auditLogsMemory[0].NewValue, StringComparison.OrdinalIgnoreCase);

            mockAudit.Verify(a => a.LogActionAsync(
                "admin.hospital",
                "ANULACION_PAGO_PACIENTE",
                cuentaId,
                It.Is<string>(s => s.Contains("CAJA CERRADA", StringComparison.OrdinalIgnoreCase))), Times.Once);

            // Act 2: Consultar bitácora de logs desde GetLogsAnulacionesQueryHandler
            mockContext.Setup(c => c.AuditLogs).Returns(auditLogsMemory.BuildMockDbSet().Object);
            var logsQueryHandler = new GetLogsAnulacionesQueryHandler(mockContext.Object);
            var logs = await logsQueryHandler.Handle(new GetLogsAnulacionesQuery(), CancellationToken.None);

            Assert.Single(logs);
            Assert.True(logs[0].EsPostCierreCaja);
            Assert.False(logs[0].EsRestauracion);
            Assert.Equal("admin.hospital", logs[0].UsuarioNombre);
            Assert.Contains("Corrección post-cierre", logs[0].Detalle);
        }

        [Fact]
        public async Task AnularDetallePago_EnReciboEmitidoSinControlFiscalSeniat_PermiteAnulacionPostCierre()
        {
            // Arrange: Recibo marcado con EstadoFiscalId = EmitidaId por flujo administrativo pero SIN NroControlFiscal SENIAT
            var cuentaId = Guid.NewGuid();
            var pacienteId = Guid.NewGuid();
            var metodo = new CatalogoMetodoPago("Pago Móvil", "Pago Movil", 2);

            var recibo = new ReciboFactura(
                cuentaId,
                pacienteId,
                null,
                new ReciboFacturaMontos(60.00m, 50.00m, 50.00m),
                EstadoConstants.Emitida,
                "291126-01");

            recibo.AgregarDetallePago("Pago Movil", metodo.Id, "REF-111", 3000.00m, 50.00m, 60.00m, _adminUserId);
            recibo.AgregarDetallePago("Pago Movil", metodo.Id, "REF-111", 3000.00m, 50.00m, 60.00m, _adminUserId);

            foreach (var dp in recibo.DetallesPago)
            {
                typeof(DetallePago).GetProperty(nameof(DetallePago.ReciboFactura))?.SetValue(dp, recibo);
                typeof(DetallePago).GetProperty(nameof(DetallePago.MetodoPagoNav))?.SetValue(dp, metodo);
            }

            var duplicado = recibo.DetallesPago.Last();
            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.DetallesPago).Returns(recibo.DetallesPago.ToList().BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura> { recibo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new AnularDetallePagoCommandHandler(
                mockContext.Object,
                CreateAdminUserMock().Object,
                new Mock<IUserAuditLogger>().Object,
                new Mock<INotificationService>().Object);

            // Act
            var res = await handler.Handle(new AnularDetallePagoCommand
            {
                DetallePagoId = duplicado.Id,
                Motivo = "Pago duplicado en recibo cerrado sin máquina fiscal"
            }, CancellationToken.None);

            // Assert
            Assert.True(duplicado.Anulado);
            Assert.Equal(50.00m, res.NuevoTotalPagadoUSD);
            Assert.Equal(0.00m, res.NuevoSaldoPendienteUSD);
        }

        [Fact]
        public async Task AnularDetallePago_EnFacturaFiscalEmitida_BloqueaConInvalidOperationException()
        {
            // Arrange: Recibo ya emitido con NroControlFiscal SENIAT
            var cuentaId = Guid.NewGuid();
            var pacienteId = Guid.NewGuid();
            var metodo = new CatalogoMetodoPago("Zelle", "ZELLE", 1);

            var recibo = new ReciboFactura(
                cuentaId,
                pacienteId,
                null,
                new ReciboFacturaMontos(50.00m, 50.00m, 0m),
                EstadoConstants.Borrador,
                "281126-04");
            recibo.AgregarDetallePago("ZELLE", metodo.Id, "REF-FISCAL", 50.00m, 50.00m, 1m, _adminUserId);
            recibo.Emitir("00-001234", _adminUserId);

            var pago = recibo.DetallesPago.Single();
            typeof(DetallePago).GetProperty(nameof(DetallePago.ReciboFactura))?.SetValue(pago, recibo);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.DetallesPago).Returns(new List<DetallePago> { pago }.BuildMockDbSet().Object);

            var handler = new AnularDetallePagoCommandHandler(
                mockContext.Object,
                CreateAdminUserMock().Object,
                new Mock<IUserAuditLogger>().Object,
                new Mock<INotificationService>().Object);

            // Act & Assert
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new AnularDetallePagoCommand
                {
                    DetallePagoId = pago.Id,
                    Motivo = "Intento en factura fiscal"
                }, CancellationToken.None));

            Assert.Contains("fiscal", ex.Message, StringComparison.OrdinalIgnoreCase);
            Assert.False(pago.Anulado);
        }

        [Fact]
        public async Task AnularYRestaurarPagoProveedor_RecalculaSaldoYEstadoDeOrdenCompra()
        {
            // Arrange: Orden de $80 pagada con 2 abonos de $40; se anula el segundo -> vuelve a PorPagar ($40 pendiente)
            var proveedor = new Proveedor("FARMACEUTICA SUR", "J-40999888-7", "02129990000", "Valencia");
            var orden = new OrdenCompraInventario("FAC-PROV-77", DateTime.UtcNow, 80.00m, proveedor.Id);
            orden.AsignarProveedor(proveedor);

            var pago1 = orden.RegistrarAbono(40.00m, 75.00m, "Transferencia", "REF-P1", _adminUserId.ToString());
            var pago2 = orden.RegistrarAbono(40.00m, 75.00m, "Transferencia", "REF-P1", _adminUserId.ToString());

            typeof(PagoProveedor).GetProperty(nameof(PagoProveedor.OrdenCompra))?.SetValue(pago1, orden);
            typeof(PagoProveedor).GetProperty(nameof(PagoProveedor.OrdenCompra))?.SetValue(pago2, orden);

            Assert.Equal("Pagado", orden.Estado);
            Assert.Equal(0.00m, orden.SaldoPendienteUSD);

            var mockContext = new Mock<IApplicationDbContext>();
            var mockAudit = new Mock<IUserAuditLogger>();
            mockContext.Setup(c => c.PagosProveedores).Returns(new List<PagoProveedor> { pago1, pago2 }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(new List<OrdenCompraInventario> { orden }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var anularHandler = new AnularPagoProveedorCommandHandler(
                mockContext.Object,
                CreateAdminUserMock().Object,
                mockAudit.Object);

            // Act 1: Anular pago duplicado
            var anulado = await anularHandler.Handle(new AnularPagoProveedorCommand
            {
                PagoId = pago2.Id,
                Motivo = "Abono registrado dos veces por error"
            }, CancellationToken.None);

            // Assert 1
            Assert.True(anulado);
            Assert.True(pago2.Anulado);
            Assert.Equal(_adminUserId, pago2.UsuarioAnulacionId);
            Assert.Equal(40.00m, orden.TotalAbonadoUSD);
            Assert.Equal(40.00m, orden.SaldoPendienteUSD);
            Assert.Equal("PorPagar", orden.Estado);

            // Act 2: Si entretanto se registra otro pago de $40 que liquida la orden, intentar restaurar pago2 debe bloquear sobrepago
            var pago3 = orden.RegistrarAbono(40.00m, 75.00m, "Zelle", "REF-P3", _adminUserId.ToString());
            typeof(PagoProveedor).GetProperty(nameof(PagoProveedor.OrdenCompra))?.SetValue(pago3, orden);
            mockContext.Setup(c => c.PagosProveedores).Returns(new List<PagoProveedor> { pago1, pago2, pago3 }.BuildMockDbSet().Object);

            var restaurarHandler = new RestaurarPagoProveedorCommandHandler(
                mockContext.Object,
                CreateAdminUserMock().Object,
                mockAudit.Object);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                restaurarHandler.Handle(new RestaurarPagoProveedorCommand { PagoId = pago2.Id }, CancellationToken.None));
        }

        [Fact]
        public async Task GetPagosPacientesQuery_MarcaEsPosibleDuplicadoCuandoCoincideCuentaMontoYMetodoMismoDia()
        {
            // Arrange
            var cuentaId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-15222333", "CARLOS MENDOZA", "04141234567");
            var metodo = new CatalogoMetodoPago("Pago Móvil", "PAGO_MOVIL", 2);

            var recibo = new ReciboFactura(
                cuentaId,
                paciente.Id,
                null,
                new ReciboFacturaMontos(60.00m, 50.00m, 50.00m),
                EstadoConstants.Borrador,
                "281126-09");

            recibo.AgregarDetallePago("PAGO_MOVIL", metodo.Id, "554433", 3000.00m, 50.00m, 60.00m, _adminUserId);
            recibo.AgregarDetallePago("PAGO_MOVIL", metodo.Id, "554433", 3000.00m, 50.00m, 60.00m, _adminUserId);

            foreach (var dp in recibo.DetallesPago)
            {
                typeof(DetallePago).GetProperty(nameof(DetallePago.ReciboFactura))?.SetValue(dp, recibo);
                typeof(DetallePago).GetProperty(nameof(DetallePago.MetodoPagoNav))?.SetValue(dp, metodo);
            }

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.DetallesPago).Returns(recibo.DetallesPago.ToList().BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);

            var queryHandler = new GetPagosPacientesQueryHandler(mockContext.Object);

            // Act
            var items = await queryHandler.Handle(new GetPagosPacientesQuery
            {
                SoloPosiblesDuplicados = true
            }, CancellationToken.None);

            // Assert
            Assert.Equal(2, items.Count);
            Assert.All(items, i => Assert.True(i.EsPosibleDuplicado));
        }
    }
}
