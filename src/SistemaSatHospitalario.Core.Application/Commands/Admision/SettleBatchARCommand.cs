using System;
using System.Collections.Generic;
using MediatR;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class BatchARAllocationItem
    {
        public Guid ArId { get; set; }
        public decimal MontoAplicadoUSD { get; set; }
    }

    public class SettleBatchARCommand : IRequest<SettleBatchARResultDto>
    {
        public List<BatchARAllocationItem> Cuentas { get; set; } = new();
        public List<PaymentItem> Payments { get; set; } = new();
        public string? NombrePagador { get; set; }
        public string? IdentificacionPagador { get; set; }
        public string? TipoAgrupacion { get; set; } // PACIENTE | CONVENIO | RESPONSABLE
        public string? Observaciones { get; set; }
        public Guid? UsuarioCarga { get; set; }
        public string? IdempotencyKey { get; set; }
    }

    public class SettleBatchARResultDto
    {
        public Guid LiquidacionLoteId { get; set; }
        public string CodigoLote { get; set; } = string.Empty;
        public int CantidadCuentas { get; set; }
        public decimal MontoTotalAplicadoUSD { get; set; }
        public decimal MontoTotalAplicadoBs { get; set; }
        public bool EsTasaFija { get; set; }
    }
}
