using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Common.Helpers
{
    public static class PedidoInterSedeHelper
    {
        public static string CalcularSiguienteCorrelativo(string? latestCorrelativo, string year)
        {
            int nextSeq = 1;
            if (!string.IsNullOrEmpty(latestCorrelativo) && latestCorrelativo.Length >= 13)
            {
                var numPart = latestCorrelativo.Substring(latestCorrelativo.LastIndexOf('-') + 1);
                if (int.TryParse(numPart, out int lastSeq))
                {
                    nextSeq = lastSeq + 1;
                }
            }

            return $"PED-{year}-{nextSeq.ToString().PadLeft(4, '0')}";
        }

        public static async Task<string> GenerarSiguienteCorrelativoAsync(
            IApplicationDbContext context,
            CancellationToken cancellationToken)
        {
            var year = DateTime.UtcNow.Year.ToString();
            var latestCorrelativo = await context.PedidosInterSede
                .Where(p => p.Correlativo.StartsWith($"PED-{year}-"))
                .OrderByDescending(p => p.Correlativo.Length)
                .ThenByDescending(p => p.Correlativo)
                .Select(p => p.Correlativo)
                .FirstOrDefaultAsync(cancellationToken);

            return CalcularSiguienteCorrelativo(latestCorrelativo, year);
        }

        public static PedidoInterSedeDto MapToDto(PedidoInterSede p)
        {
            return new PedidoInterSedeDto
            {
                Id = p.Id,
                Correlativo = p.Correlativo,
                SedeSolicitanteId = p.SedeSolicitanteId,
                SedeSolicitanteNombre = p.SedeSolicitante != null ? p.SedeSolicitante.Nombre : "Sede Desconocida",
                SedeProveedoraId = p.SedeProveedoraId,
                SedeProveedoraNombre = p.SedeProveedora != null ? p.SedeProveedora.Nombre : "Almacén Principal",
                Estado = p.Estado.ToString(),
                FechaCreacion = p.FechaCreacion,
                FechaDespacho = p.FechaDespacho,
                FechaRecepcion = p.FechaRecepcion,
                UsuarioCreador = p.UsuarioCreadorId.ToString(),
                Observaciones = p.Observaciones,
                Detalles = p.Detalles.Select(d => new PedidoInterSedeDetalleDto
                {
                    Id = d.Id,
                    InsumoId = d.InsumoId,
                    InsumoNombre = d.Insumo != null ? d.Insumo.Nombre : "Insumo Desactivado",
                    InsumoCodigo = d.Insumo != null ? d.Insumo.Codigo : "N/A",
                    CantidadSolicitada = d.CantidadSolicitada,
                    CantidadDespachada = d.CantidadDespachada,
                    CantidadRecibida = d.CantidadRecibida
                }).ToList()
            };
        }
    }
}
