using System;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Domain.Enums
{
    public static class TipoMovimientoInsumoExtensions
    {
        /// <summary>
        /// Clasificación única de movimientos que incrementan existencias.
        /// Los ajustes usan el signo de CantidadBase; las devoluciones incrementan stock.
        /// </summary>
        public static bool EsEntrada(this MovimientoInsumo movimiento)
        {
            ArgumentNullException.ThrowIfNull(movimiento);

            return movimiento.TipoMovimiento switch
            {
                TipoMovimientoInsumo.Ingreso
                    or TipoMovimientoInsumo.TransferenciaEntrada
                    or TipoMovimientoInsumo.Devolucion => true,
                TipoMovimientoInsumo.AjusteCierre => movimiento.CantidadBase > 0m,
                _ => false
            };
        }

        public static TipoMovimientoInsumo? Parse(string? value)
        {
            return value?.Trim().ToUpperInvariant() switch
            {
                "ENV" => TipoMovimientoInsumo.Consumo,
                "INGRESO" => TipoMovimientoInsumo.Ingreso,
                "DESCARTE" => TipoMovimientoInsumo.Descarte,
                "CONSUMO" => TipoMovimientoInsumo.Consumo,
                "AJUSTECIERRE" => TipoMovimientoInsumo.AjusteCierre,
                "TRANSFERENCIAENTRADA" => TipoMovimientoInsumo.TransferenciaEntrada,
                "TRANSFERENCIASALIDA" => TipoMovimientoInsumo.TransferenciaSalida,
                "DEVOLUCION" => TipoMovimientoInsumo.Devolucion,
                "ENVIOINTERNO" => TipoMovimientoInsumo.EnvioInterno,
                _ => null
            };
        }
    }
}