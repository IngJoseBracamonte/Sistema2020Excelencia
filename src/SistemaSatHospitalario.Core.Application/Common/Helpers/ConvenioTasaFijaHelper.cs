using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Common.Helpers
{
    /// <summary>
    /// Helper para resolver la vigencia activa de tasa fija (Bs./USD) de un convenio/seguro en 3FN.
    /// Para PDVSA, congela automáticamente la tasa BCV del día en que se emite cada nueva cuenta,
    /// rotando la vigencia cuando varía la tasa diaria sin alterar cuentas históricas ya emitidas.
    /// </summary>
    public static class ConvenioTasaFijaHelper
    {
        public static bool EsConvenioPdvsa(string? convenioNombre)
        {
            return !string.IsNullOrWhiteSpace(convenioNombre)
                && convenioNombre.Contains("PDVSA", StringComparison.OrdinalIgnoreCase);
        }

        public static async Task<Guid?> ResolverIdVigenteAsync(
            IApplicationDbContext? context,
            int? convenioId,
            CancellationToken cancellationToken,
            decimal? tasaCambioDiaOverride = null,
            bool autoCongelarPdvsa = true)
        {
            if (context?.ConveniosTasasFijas == null || !convenioId.HasValue || convenioId.Value <= 0)
            {
                return null;
            }

            if (autoCongelarPdvsa && context.SegurosConvenios != null)
            {
                var nombreConvenio = await context.SegurosConvenios
                    .AsNoTracking()
                    .Where(c => c.Id == convenioId.Value)
                    .Select(c => c.Nombre)
                    .FirstOrDefaultAsync(cancellationToken);

                if (EsConvenioPdvsa(nombreConvenio))
                {
                    return await ResolverOCrearVigenciaPdvsaAsync(
                        context,
                        convenioId.Value,
                        tasaCambioDiaOverride,
                        cancellationToken);
                }
            }

            return await context.ConveniosTasasFijas
                .AsNoTracking()
                .Where(t => t.ConvenioId == convenioId.Value && t.Vigente)
                .OrderByDescending(t => t.FechaInicioVigencia)
                .Select(t => (Guid?)t.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        private static async Task<Guid?> ResolverOCrearVigenciaPdvsaAsync(
            IApplicationDbContext context,
            int convenioId,
            decimal? tasaCambioDiaOverride,
            CancellationToken cancellationToken)
        {
            decimal tasaDia = tasaCambioDiaOverride.HasValue && tasaCambioDiaOverride.Value > 0
                ? Math.Round(tasaCambioDiaOverride.Value, 4)
                : await ObtenerTasaBcvActivaAsync(context, cancellationToken);

            // 1. Si ya se agregó una vigencia en memoria en la misma unidad de trabajo (sin SaveChanges aún), reutilizarla
            var localMatch = LookupLocalTrackedVigencia(context, convenioId, tasaDia);
            if (localMatch.HasValue)
            {
                return localMatch.Value;
            }

            var vigentes = await context.ConveniosTasasFijas
                .Where(t => t.ConvenioId == convenioId && t.Vigente)
                .OrderByDescending(t => t.FechaInicioVigencia)
                .ToListAsync(cancellationToken);

            if (tasaDia <= 0)
            {
                return vigentes.FirstOrDefault()?.Id;
            }

            var coincidente = vigentes.FirstOrDefault(t => Math.Abs(t.TasaFijaBs - tasaDia) < 0.0001m);
            if (coincidente != null)
            {
                foreach (var duplicada in vigentes.Where(t => t.Id != coincidente.Id))
                {
                    duplicada.CerrarVigencia();
                }

                return coincidente.Id;
            }

            // La tasa BCV del día cambió (o es la primera cuenta nueva de PDVSA):
            // cerrar vigencias anteriores sin modificar el FK histórico de cuentas ya emitidas.
            foreach (var previa in vigentes)
            {
                previa.CerrarVigencia();
            }

            var nuevaVigencia = new ConvenioTasaFija(convenioId, tasaDia);
            context.ConveniosTasasFijas.Add(nuevaVigencia);
            return nuevaVigencia.Id;
        }

        private static Guid? LookupLocalTrackedVigencia(IApplicationDbContext context, int convenioId, decimal tasaDia)
        {
            try
            {
                var local = context.ConveniosTasasFijas.Local;
                if (local == null || local.Count == 0)
                {
                    return null;
                }

                if (tasaDia > 0)
                {
                    var match = local.FirstOrDefault(t =>
                        t.ConvenioId == convenioId
                        && t.Vigente
                        && Math.Abs(t.TasaFijaBs - tasaDia) < 0.0001m);
                    if (match != null)
                    {
                        return match.Id;
                    }
                }
            }
            catch
            {
                // En mocks unitarios donde DbSet.Local no está inicializado se ignora de forma segura.
            }

            return null;
        }

        private static async Task<decimal> ObtenerTasaBcvActivaAsync(
            IApplicationDbContext context,
            CancellationToken cancellationToken)
        {
            if (context.TasaCambio == null)
            {
                return 0m;
            }

            var tasaActiva = await context.TasaCambio
                .AsNoTracking()
                .Where(t => t.Activo && t.Monto > 0)
                .OrderByDescending(t => t.Fecha)
                .Select(t => (decimal?)t.Monto)
                .FirstOrDefaultAsync(cancellationToken);

            if (tasaActiva.HasValue && tasaActiva.Value > 0)
            {
                return Math.Round(tasaActiva.Value, 4);
            }

            var ultimaTasa = await context.TasaCambio
                .AsNoTracking()
                .Where(t => t.Monto > 0)
                .OrderByDescending(t => t.Fecha)
                .Select(t => (decimal?)t.Monto)
                .FirstOrDefaultAsync(cancellationToken);

            return ultimaTasa.HasValue && ultimaTasa.Value > 0
                ? Math.Round(ultimaTasa.Value, 4)
                : 0m;
        }
    }
}
