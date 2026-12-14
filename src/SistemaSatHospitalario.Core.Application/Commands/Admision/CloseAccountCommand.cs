using System;
using System.Collections.Generic;
using MediatR;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class CloseAccountCommand : IRequest<CloseAccountResult>
    {
        public Guid CuentaId { get; set; }
        public decimal TasaCambio { get; set; }
        public List<DetallePagoDto> Pagos { get; set; } = new();
        public string UsuarioCajero { get; set; }
        public string UsuarioId { get; set; }
        public bool Consolidar { get; set; }
        public string? DestinoPaciente { get; set; }
        public string? PersonalRelevo { get; set; }
        public bool MantenerCuentaAbierta { get; set; }
        public bool CerrarConSaldoPendiente { get; set; }
        public bool ConfirmarEgresoDefinitivo { get; set; }
        public string? QuienAutorizo { get; set; }
        public string? DoctorProcedimiento { get; set; }
        public string? InformacionAdicional { get; set; }
        public int? DiasLiquidar { get; set; }
        public int? Cuotas { get; set; }
        public DateTime? FechaCompromiso { get; set; }
        public DateTime? FechaVencimiento { get; set; }
    }
}
