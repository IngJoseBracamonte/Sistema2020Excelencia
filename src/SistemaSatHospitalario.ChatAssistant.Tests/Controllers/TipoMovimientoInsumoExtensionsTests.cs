using System;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using Xunit;

namespace SistemaSatHospitalario.ChatAssistant.Tests.Controllers;

public sealed class TipoMovimientoInsumoExtensionsTests
{
    [Theory]
    [InlineData(TipoMovimientoInsumo.Ingreso)]
    [InlineData(TipoMovimientoInsumo.TransferenciaEntrada)]
    [InlineData(TipoMovimientoInsumo.Devolucion)]
    public void EsEntrada_RecognizesInventoryIncreases(TipoMovimientoInsumo type)
    {
        var movement = CreateMovement(type, 2m);

        Assert.True(movement.EsEntrada());
    }

    [Fact]
    public void EsEntrada_TreatsPositiveAdjustmentAsEntry()
    {
        var movement = CreateMovement(TipoMovimientoInsumo.AjusteCierre, 3m);

        Assert.True(movement.EsEntrada());
    }

    [Fact]
    public void EsEntrada_TreatsNegativeAdjustmentAsExit()
    {
        var movement = CreateMovement(TipoMovimientoInsumo.AjusteCierre, -3m);

        Assert.False(movement.EsEntrada());
    }

    [Theory]
    [InlineData(TipoMovimientoInsumo.Consumo)]
    [InlineData(TipoMovimientoInsumo.Descarte)]
    [InlineData(TipoMovimientoInsumo.TransferenciaSalida)]
    [InlineData(TipoMovimientoInsumo.EnvioInterno)]
    public void EsEntrada_RecognizesInventoryDecreases(TipoMovimientoInsumo type)
    {
        var movement = CreateMovement(type, 2m);

        Assert.False(movement.EsEntrada());
    }

    private static MovimientoInsumo CreateMovement(TipoMovimientoInsumo type, decimal quantity) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            type,
            new MovimientoCantidades(quantity, UnidadMedidaEnum.UNIDAD),
            "Prueba de clasificación");
}
