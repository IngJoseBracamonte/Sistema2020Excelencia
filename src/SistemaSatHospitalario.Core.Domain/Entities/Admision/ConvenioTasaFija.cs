using System;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    /// <summary>
    /// Entidad 3FN que registra la configuración histórica y vigente de tasa fija (Bs./USD)
    /// asignada a un convenio o seguro para cuentas por cobrar inmutables.
    /// </summary>
    public class ConvenioTasaFija
    {
        public Guid Id { get; private set; }
        public int ConvenioId { get; private set; }
        public decimal TasaFijaBs { get; private set; }
        public bool Vigente { get; private set; }
        public DateTime FechaInicioVigencia { get; private set; }
        public DateTime? FechaFinVigencia { get; private set; }
        public Guid? UsuarioConfiguroId { get; private set; }

        public virtual SeguroConvenio Convenio { get; private set; } = null!;

        protected ConvenioTasaFija() { }

        public ConvenioTasaFija(int convenioId, decimal tasaFijaBs, Guid? usuarioConfiguroId = null)
        {
            if (convenioId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(convenioId), "El convenio es inválido.");
            }

            if (tasaFijaBs <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tasaFijaBs), "La tasa fija debe ser mayor a cero.");
            }

            Id = Guid.NewGuid();
            ConvenioId = convenioId;
            TasaFijaBs = Math.Round(tasaFijaBs, 4);
            Vigente = true;
            FechaInicioVigencia = DateTime.UtcNow;
            UsuarioConfiguroId = usuarioConfiguroId;
        }

        public void CerrarVigencia()
        {
            if (!Vigente) return;
            Vigente = false;
            FechaFinVigencia = DateTime.UtcNow;
        }
    }
}
