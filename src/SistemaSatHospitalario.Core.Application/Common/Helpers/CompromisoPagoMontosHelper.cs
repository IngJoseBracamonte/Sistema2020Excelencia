using System;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;

namespace SistemaSatHospitalario.Core.Application.Common.Helpers
{
    public static class CompromisoPagoMontosHelper
    {
        public static (decimal MontoTotal, decimal MontoAbonado, decimal SaldoPendiente, bool EsPagoCompletado)
            NormalizarMontos(CompromisoPagoDto dto)
        {
            var montoTotal = Math.Max(0m, Math.Round(dto.MontoTotal, 2, MidpointRounding.AwayFromZero));
            decimal montoAbonado;
            decimal saldoPendiente;

            if (dto.EsPagoCompletado &&
                dto.MontoAbonado <= 0m &&
                (!dto.SaldoPendiente.HasValue || dto.SaldoPendiente.Value <= 0m))
            {
                montoAbonado = montoTotal;
                saldoPendiente = 0m;
            }
            else
            {
                var montoAbonadoCalculado = dto.MontoAbonado;
                if (montoAbonadoCalculado <= 0m &&
                    dto.SaldoPendiente.HasValue &&
                    dto.SaldoPendiente.Value >= 0m &&
                    dto.SaldoPendiente.Value < montoTotal)
                {
                    montoAbonadoCalculado = Math.Round(
                        montoTotal - dto.SaldoPendiente.Value,
                        2,
                        MidpointRounding.AwayFromZero);
                }

                montoAbonado = Math.Clamp(
                    Math.Round(montoAbonadoCalculado, 2, MidpointRounding.AwayFromZero),
                    0m,
                    montoTotal);

                var diff = montoTotal - montoAbonado;
                saldoPendiente = diff <= 0.005m
                    ? 0m
                    : Math.Round(diff, 2, MidpointRounding.AwayFromZero);
            }

            var esPagoCompletado = dto.EsPagoCompletado || (montoTotal > 0m && saldoPendiente == 0m);

            dto.MontoTotal = montoTotal;
            dto.MontoAbonado = montoAbonado;
            dto.SaldoPendiente = saldoPendiente;
            dto.EsPagoCompletado = esPagoCompletado;

            return (montoTotal, montoAbonado, saldoPendiente, esPagoCompletado);
        }
    }
}
