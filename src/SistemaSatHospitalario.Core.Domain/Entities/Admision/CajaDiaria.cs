using System;
using System.Collections.Generic;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public class CajaDiaria
    {
        public Guid Id { get; protected set; }
        public DateTime FechaApertura { get; protected set; }
        public DateTime FechaOperativa { get; protected set; }
        public DateTime? FechaCierre { get; protected set; }
        public decimal MontoInicialDivisa { get; protected set; }
        public decimal MontoInicialBs { get; protected set; }
        public int EstadoId { get; protected set; }
        public virtual EstadoCaja EstadoNav { get; protected set; } = null!;
        public Guid? UsuarioIdentityId { get; protected set; }
        public Guid? SedeId { get; protected set; }
        public virtual Sede? SedeNav { get; protected set; }
        public decimal TasaReferenciaCierre { get; protected set; }
        public decimal TotalEsperadoBaseUsd { get; protected set; }
        public decimal TotalDeclaradoBaseUsd { get; protected set; }
        public decimal DiferenciaBaseUsd { get; protected set; }
        public decimal EfectivoFisicoDeclaradoUsd { get; protected set; }
        public decimal EfectivoFisicoDeclaradoBs { get; protected set; }
        public string? ObservacionesCierre { get; protected set; }
        public Guid? CerradoPorUsuarioId { get; protected set; }
        public Guid? ConsolidadoPorUsuarioId { get; protected set; }
        public DateTime? FechaConsolidacion { get; protected set; }
        public virtual ICollection<CajaDeclaracionMetodo> DeclaracionesPorMetodo { get; protected set; } = new List<CajaDeclaracionMetodo>();

        protected CajaDiaria() { }

        public CajaDiaria(decimal montoInicialDivisa, decimal montoInicialBs, string usuarioId, string nombreUsuario)
            : this(montoInicialDivisa, montoInicialBs, usuarioId, nombreUsuario, VenezuelaTimeHelper.Now(), null) { }

        public CajaDiaria(decimal montoInicialDivisa, decimal montoInicialBs, string usuarioId, string nombreUsuario, DateTime fechaAperturaLocal, Guid? sedeId = null)
        {
            if (montoInicialDivisa < 0m) throw new ArgumentOutOfRangeException(nameof(montoInicialDivisa));
            if (montoInicialBs < 0m) throw new ArgumentOutOfRangeException(nameof(montoInicialBs));
            var local = DateTime.SpecifyKind(fechaAperturaLocal, DateTimeKind.Unspecified);
            Id = Guid.NewGuid();
            FechaApertura = TimeZoneInfo.ConvertTimeToUtc(local, TimeZoneInfo.Local);
            FechaOperativa = local.Date;
            MontoInicialDivisa = montoInicialDivisa;
            MontoInicialBs = montoInicialBs;
            EstadoId = EstadoCajaConstants.AbiertaId;
            UsuarioIdentityId = Guid.TryParse(usuarioId, out var parsed) ? parsed : (Guid?)null;
            SedeId = sedeId;
        }

        private void SetEstado(int estadoId) => EstadoId = estadoId;
        public bool EstaAbierta => EstadoId == EstadoCajaConstants.AbiertaId;
        public bool EstaPendienteArqueo => EstadoId == EstadoCajaConstants.VencidaPendienteArqueoId;

        public void CerrarCaja()
        {
            if (EstadoId == EstadoCajaConstants.CerradaId) throw new InvalidOperationException("La caja ya se encuentra cerrada.");
            SetEstado(EstadoCajaConstants.CerradaId);
            FechaCierre = DateTime.UtcNow;
        }

        public void CerrarPorAsistente(decimal totalIngresado, decimal totalCobrado, decimal diferencia)
            => CerrarPorAsistente(totalIngresado, totalCobrado, diferencia, VenezuelaTimeHelper.Now());

        public void CerrarPorAsistente(decimal totalIngresado, decimal totalCobrado, decimal diferencia, DateTime fechaCierreLocal)
            => CerrarPorAsistente(totalIngresado, totalCobrado, diferencia, fechaCierreLocal, null);

        public void CerrarPorAsistente(decimal totalIngresado, decimal totalCobrado, decimal diferencia, DateTime fechaCierreLocal, Guid? usuarioCierreId)
        {
            if (EstadoId == EstadoCajaConstants.CerradaId || EstadoId == EstadoCajaConstants.CerradaPorAsistenteId)
                throw new InvalidOperationException("La caja ya se encuentra cerrada o en proceso de consolidación.");
            SetEstado(EstadoCajaConstants.CerradaPorAsistenteId);
            FechaCierre = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(fechaCierreLocal, DateTimeKind.Unspecified), TimeZoneInfo.Local);
            TotalDeclaradoBaseUsd = totalIngresado;
            TotalEsperadoBaseUsd = totalCobrado;
            DiferenciaBaseUsd = diferencia;
            CerradoPorUsuarioId = usuarioCierreId ?? UsuarioIdentityId;
        }

        public void MarcarVencidaPendienteArqueo(DateTime fechaCorteLocal)
        {
            if (!EstaAbierta) throw new InvalidOperationException("Solo se puede vencer un turno abierto.");
            SetEstado(EstadoCajaConstants.VencidaPendienteArqueoId);
            FechaCierre = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(fechaCorteLocal, DateTimeKind.Unspecified), TimeZoneInfo.Local);
        }

        public void RegistrarArqueo(decimal tasaReferencia, decimal totalEsperadoBaseUsd, decimal totalDeclaradoBaseUsd,
            decimal efectivoFisicoUsd, decimal efectivoFisicoBs, string? observaciones)
        {
            if (tasaReferencia < 0m || totalEsperadoBaseUsd < 0m || totalDeclaradoBaseUsd < 0m || efectivoFisicoUsd < 0m || efectivoFisicoBs < 0m)
                throw new ArgumentOutOfRangeException(nameof(totalDeclaradoBaseUsd), "Los importes del arqueo no pueden ser negativos.");
            TasaReferenciaCierre = tasaReferencia;
            TotalEsperadoBaseUsd = totalEsperadoBaseUsd;
            TotalDeclaradoBaseUsd = totalDeclaradoBaseUsd;
            DiferenciaBaseUsd = Math.Round(totalDeclaradoBaseUsd - totalEsperadoBaseUsd, 2, MidpointRounding.AwayFromZero);
            EfectivoFisicoDeclaradoUsd = efectivoFisicoUsd;
            EfectivoFisicoDeclaradoBs = efectivoFisicoBs;
            ObservacionesCierre = string.IsNullOrWhiteSpace(observaciones) ? null : observaciones.Trim();
        }

        public void ConsolidarCaja() => ConsolidarCaja(null, VenezuelaTimeHelper.Now());

        public void ConsolidarCaja(Guid? usuarioId, DateTime fechaConsolidacionLocal)
        {
            if (EstadoId != EstadoCajaConstants.CerradaPorAsistenteId)
                throw new InvalidOperationException("Solo se pueden consolidar cajas cerradas por el cajero.");
            SetEstado(EstadoCajaConstants.CerradaId);
            ConsolidadoPorUsuarioId = usuarioId;
            FechaConsolidacion = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(fechaConsolidacionLocal, DateTimeKind.Unspecified), TimeZoneInfo.Local);
        }
    }
}