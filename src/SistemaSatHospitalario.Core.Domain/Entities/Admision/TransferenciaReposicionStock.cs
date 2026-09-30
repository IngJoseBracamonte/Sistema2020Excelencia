    using System;

    namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
    {
    public readonly record struct TransferenciaStockParams(
        Guid SedeOrigenId,
        Guid SedeDestinoId,
        decimal Cantidad,
        string Motivo,
        string UsuarioId,
        string? Observaciones = null,
        Guid? GrupoOperacionId = null);

    /// <summary>
    /// Registra transferencias directas, reposiciones y cambios físicos de insumos/tallas entre sedes y sub-áreas
    /// gestionados por el Supervisor de Inventario, garantizando consistencia atómica y trazabilidad de stock.
    /// </summary>
    public class TransferenciaReposicionStock
    {
        public Guid Id { get; private set; }
        public Guid InsumoId { get; private set; }
        public Guid SedeOrigenId { get; private set; }
        public Guid SedeDestinoId { get; private set; }
        public decimal Cantidad { get; private set; }
        public string Motivo { get; private set; }
        public string? Observaciones { get; private set; }
        public DateTime FechaTransferencia { get; private set; }

        /// <summary>FK lógica a Usuarios (Identity, PK Guid) del usuario que ejecutó la transferencia.</summary>
        public Guid? UsuarioIdentityId { get; private set; }

        /// <summary>Identificador de correlación que agrupa N insumos transferidos en la misma operación atómica.</summary>
        public Guid? GrupoOperacionId { get; private set; }

        // Navegación
        public virtual Insumo Insumo { get; private set; }
        public virtual Sede SedeOrigen { get; private set; }
        public virtual Sede SedeDestino { get; private set; }

        protected TransferenciaReposicionStock() { }

        public TransferenciaReposicionStock(
            Guid insumoId,
            TransferenciaStockParams transferParams)
        {
            if (insumoId == Guid.Empty)
                throw new ArgumentException("El insumo es obligatorio.", nameof(insumoId));
            if (transferParams.SedeOrigenId == Guid.Empty)
                throw new ArgumentException("La sede/sub-área de origen es obligatoria.", nameof(transferParams));
            if (transferParams.SedeDestinoId == Guid.Empty)
                throw new ArgumentException("La sede/sub-área de destino es obligatoria.", nameof(transferParams));
            if (transferParams.SedeOrigenId == transferParams.SedeDestinoId)
                throw new ArgumentException("La sede de origen y destino no pueden ser iguales.", nameof(transferParams));
            if (transferParams.Cantidad <= 0)
                throw new ArgumentException("La cantidad debe ser mayor a cero.", nameof(transferParams));
            if (string.IsNullOrWhiteSpace(transferParams.UsuarioId))
                throw new ArgumentException("El usuario operador es obligatorio.", nameof(transferParams));

            Id = Guid.NewGuid();
            InsumoId = insumoId;
            SedeOrigenId = transferParams.SedeOrigenId;
            SedeDestinoId = transferParams.SedeDestinoId;
            Cantidad = transferParams.Cantidad;
            Motivo = string.IsNullOrWhiteSpace(transferParams.Motivo) ? "Reposicion" : transferParams.Motivo.Trim();
            if (!string.IsNullOrWhiteSpace(transferParams.UsuarioId) && Guid.TryParse(transferParams.UsuarioId.Trim(), out var parsedUserGuid))
            {
                UsuarioIdentityId = parsedUserGuid;
            }
            Observaciones = transferParams.Observaciones?.Trim();
            GrupoOperacionId = transferParams.GrupoOperacionId;
            FechaTransferencia = DateTime.UtcNow;
        }
    }
    }
