using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class LogAnulacionDto
    {
        public Guid Id { get; set; }
        public DateTime FechaEvento { get; set; }
        public string TipoAccion { get; set; } = string.Empty;
        public string Categoria { get; set; } = string.Empty;
        public bool EsRestauracion { get; set; }
        public bool EsPostCierreCaja { get; set; }
        public Guid? UsuarioId { get; set; }
        public string UsuarioNombre { get; set; } = string.Empty;
        public string EstadoPrevio { get; set; } = string.Empty;
        public string Detalle { get; set; } = string.Empty;
    }

    public class GetLogsAnulacionesQuery : IRequest<List<LogAnulacionDto>>
    {
        public string? Busqueda { get; set; }
        public DateTime? FechaDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        public int Limite { get; set; } = 300;
    }

    public class GetLogsAnulacionesQueryHandler : IRequestHandler<GetLogsAnulacionesQuery, List<LogAnulacionDto>>
    {
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);
        private readonly IApplicationDbContext _context;
        private readonly IUserResolverService? _userResolver;

        public GetLogsAnulacionesQueryHandler(
            IApplicationDbContext context,
            IUserResolverService? userResolver = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _userResolver = userResolver;
        }

        public async Task<List<LogAnulacionDto>> Handle(GetLogsAnulacionesQuery request, CancellationToken cancellationToken)
        {
            if (_context.AuditLogs == null)
            {
                return new List<LogAnulacionDto>();
            }

            var acciones = AnulacionAuditLogHelper.AccionesAnulacion;

            var query = _context.AuditLogs
                .AsNoTracking()
                .Where(a => acciones.Contains(a.ActionType));

            if (request.FechaDesde.HasValue)
            {
                var desde = request.FechaDesde.Value.Date;
                query = query.Where(a => a.Timestamp >= desde);
            }

            if (request.FechaHasta.HasValue)
            {
                var hasta = request.FechaHasta.Value.Date.AddDays(1).AddTicks(-1);
                query = query.Where(a => a.Timestamp <= hasta);
            }

            var limiteEfectivo = request.Limite <= 0 ? 300 : Math.Min(request.Limite, 1000);

            var rawLogs = await query
                .OrderByDescending(a => a.Timestamp)
                .Take(!string.IsNullOrWhiteSpace(request.Busqueda) ? 1000 : limiteEfectivo)
                .Select(a => new
                {
                    a.Id,
                    a.Timestamp,
                    a.ActionType,
                    a.UsuarioIdentityId,
                    a.OldValue,
                    a.NewValue
                })
                .ToListAsync(cancellationToken);

            var userIds = rawLogs
                .Where(l => l.UsuarioIdentityId.HasValue && l.UsuarioIdentityId.Value != Guid.Empty)
                .Select(l => l.UsuarioIdentityId!.Value)
                .Distinct()
                .ToList();

            var userMap = new Dictionary<Guid, string>();
            if (userIds.Count > 0 && _userResolver != null)
            {
                try
                {
                    userMap = await _userResolver.GetDisplayNameMapAsync(userIds, cancellationToken);
                }
                catch
                {
                    // Resiliente si el servicio de identidad no puede resolver nombres en memoria
                }
            }

            var mapped = rawLogs.Select(l =>
            {
                var detalle = l.NewValue ?? string.Empty;
                var oldVal = l.OldValue ?? string.Empty;
                var usuarioResuelto = ResolverNombreOperador(l.UsuarioIdentityId, oldVal, userMap);
                var estadoPrevio = ExtraerEstadoPrevio(oldVal);

                return new LogAnulacionDto
                {
                    Id = l.Id,
                    FechaEvento = l.Timestamp,
                    TipoAccion = l.ActionType,
                    Categoria = ResolverCategoriaLegible(l.ActionType),
                    EsRestauracion = l.ActionType.StartsWith("RESTAURACION_", StringComparison.OrdinalIgnoreCase),
                    EsPostCierreCaja = detalle.Contains("CAJA CERRADA", StringComparison.OrdinalIgnoreCase)
                        || detalle.Contains("POST-CIERRE", StringComparison.OrdinalIgnoreCase),
                    UsuarioId = l.UsuarioIdentityId,
                    UsuarioNombre = usuarioResuelto,
                    EstadoPrevio = estadoPrevio,
                    Detalle = detalle
                };
            });

            if (!string.IsNullOrWhiteSpace(request.Busqueda))
            {
                var term = request.Busqueda.Trim().ToLowerInvariant();
                mapped = mapped.Where(m =>
                    m.Detalle.ToLowerInvariant().Contains(term) ||
                    m.UsuarioNombre.ToLowerInvariant().Contains(term) ||
                    m.Categoria.ToLowerInvariant().Contains(term) ||
                    m.TipoAccion.ToLowerInvariant().Contains(term) ||
                    m.EstadoPrevio.ToLowerInvariant().Contains(term));
            }

            return mapped
                .Take(limiteEfectivo)
                .ToList();
        }

        private static string ResolverNombreOperador(Guid? usuarioId, string oldVal, Dictionary<Guid, string> userMap)
        {
            if (usuarioId.HasValue && userMap.TryGetValue(usuarioId.Value, out var displayName) && !string.IsNullOrWhiteSpace(displayName))
            {
                return displayName;
            }

            if (!string.IsNullOrWhiteSpace(oldVal))
            {
                var match = Regex.Match(oldVal, @"Operador:\s*([^|]+)", RegexOptions.IgnoreCase, RegexTimeout);
                if (match.Success)
                {
                    var extracted = match.Groups[1].Value.Trim();
                    if (!string.IsNullOrWhiteSpace(extracted))
                    {
                        return extracted;
                    }
                }
            }

            return usuarioId?.ToString() ?? "Administrador";
        }

        private static string ExtraerEstadoPrevio(string oldVal)
        {
            if (string.IsNullOrWhiteSpace(oldVal))
            {
                return string.Empty;
            }

            var match = Regex.Match(oldVal, @"Previo:\s*(.+)$", RegexOptions.IgnoreCase, RegexTimeout);
            return match.Success ? match.Groups[1].Value.Trim() : oldVal;
        }

        private static string ResolverCategoriaLegible(string actionType)
        {
            return actionType switch
            {
                AnulacionAuditLogHelper.AnulacionPagoPaciente => "Cobro Paciente Anulado",
                AnulacionAuditLogHelper.RestauracionPagoPaciente => "Cobro Paciente Restaurado",
                AnulacionAuditLogHelper.AnulacionPagoProveedor => "Abono Proveedor Anulado",
                AnulacionAuditLogHelper.RestauracionPagoProveedor => "Abono Proveedor Restaurado",
                AnulacionAuditLogHelper.AnulacionOrdenCompra => "Factura Compra Anulada",
                AnulacionAuditLogHelper.RestauracionOrdenCompra => "Factura Compra Restaurada",
                _ => actionType
            };
        }
    }
}
