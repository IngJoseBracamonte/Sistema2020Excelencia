using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class GetKardexQueryHandlerTests
    {
        [Fact]
        public async Task Handle_Should_Show_Devolucion_As_Positive_Entry()
        {
            // Arrange
            var movimiento = CrearMovimiento(TipoMovimientoInsumo.Devolucion, 4m);
            var context = new Mock<IApplicationDbContext>();
            context.Setup(x => x.MovimientosInsumo)
                .Returns(new List<MovimientoInsumo> { movimiento }.BuildMockDbSet().Object);

            var userResolver = new Mock<IUserResolverService>();
            userResolver
                .Setup(x => x.GetDisplayNameMapAsync(
                    It.IsAny<IEnumerable<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<Guid, string>());

            var handler = new GetKardexQueryHandler(context.Object, userResolver.Object);

            // Act
            var result = await handler.Handle(new GetKardexQuery(), CancellationToken.None);

            // Assert
            Assert.Single(result.Movimientos);
            Assert.Equal("Devolucion", result.Movimientos[0].TipoMovimiento);
            Assert.True(result.Movimientos[0].EsEntrada);
            Assert.Equal(4m, result.Movimientos[0].CantidadBase);
            Assert.Equal(4m, result.TotalEntradas);
            Assert.Equal(0m, result.TotalSalidas);
            Assert.Equal(4m, result.FinalBalance);
        }

        [Fact]
        public async Task Handle_Should_Include_Previous_Devolucion_In_Initial_Balance()
        {
            // Arrange
            var fechaConsulta = new DateTime(2026, 12, 24);
            var inicioDiaServidorUtc = TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(fechaConsulta.Date, DateTimeKind.Unspecified),
                TimeZoneInfo.Local);

            var movimiento = CrearMovimiento(TipoMovimientoInsumo.Devolucion, 3m);
            SetPrivateProperty(movimiento, nameof(MovimientoInsumo.Fecha), inicioDiaServidorUtc.AddMinutes(-1));

            var context = new Mock<IApplicationDbContext>();
            context.Setup(x => x.MovimientosInsumo)
                .Returns(new List<MovimientoInsumo> { movimiento }.BuildMockDbSet().Object);

            var userResolver = new Mock<IUserResolverService>();
            userResolver
                .Setup(x => x.GetDisplayNameMapAsync(
                    It.IsAny<IEnumerable<Guid>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<Guid, string>());

            var handler = new GetKardexQueryHandler(context.Object, userResolver.Object);

            // Act
            var result = await handler.Handle(new GetKardexQuery
            {
                FechaDesde = fechaConsulta,
                FechaHasta = fechaConsulta
            }, CancellationToken.None);

            // Assert
            Assert.Empty(result.Movimientos);
            Assert.Equal(3m, result.InitialBalance);
            Assert.Equal(0m, result.TotalEntradas);
            Assert.Equal(3m, result.FinalBalance);
        }

        private static MovimientoInsumo CrearMovimiento(TipoMovimientoInsumo tipo, decimal cantidad)
        {
            var sede = new Sede("PRN", "Almacén Principal", esPrincipal: true);
            var insumo = new Insumo(
                "KARDEX-TEST",
                "INSUMO DE PRUEBA",
                0m,
                UnidadMedidaEnum.UNIDAD,
                0m,
                targetSedeId: sede.Id);

            var unidad = new UnidadMedidaCatalogo(1, "UNIDAD", "Unidad", "UND", esFraccionable: false);
            SetPrivateProperty(insumo, nameof(Insumo.UnidadMedidaNav), unidad);

            var movimiento = new MovimientoInsumo(
                insumo.Id,
                sede.Id,
                tipo,
                new MovimientoCantidades(cantidad, UnidadMedidaEnum.UNIDAD),
                "Prueba Kárdex");

            SetPrivateProperty(movimiento, nameof(MovimientoInsumo.Insumo), insumo);
            SetPrivateProperty(movimiento, nameof(MovimientoInsumo.Sede), sede);
            return movimiento;
        }

        private static void SetPrivateProperty<T>(object target, string propertyName, T value)
        {
            var property = target.GetType().GetProperty(
                propertyName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            Assert.NotNull(property);
            property!.SetValue(target, value);
        }
    }
}
