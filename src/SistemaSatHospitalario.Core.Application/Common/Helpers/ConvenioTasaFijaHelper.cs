using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Common.Helpers
{
    /// <summary>
    /// Helper para resolver la vigencia activa de tasa fija (Bs./USD) de un convenio/seguro en 3FN.
    /// </summary>
    public static class ConvenioTasaFijaHelper
    {
        public static async Task<Guid?> ResolverIdVigenteAsync(
            IApplicationDbContext? context,
            int? convenioId,
            CancellationToken cancellationToken)
        {
            if (context?.ConveniosTasasFijas == null || !convenioId.HasValue || convenioId.Value <= 0)
            {
                return null;
            }

            return await context.ConveniosTasasFijas
                .AsNoTracking()
                .Where(t => t.ConvenioId == convenioId.Value && t.Vigente)
                .OrderByDescending(t => t.FechaInicioVigencia)
                .Select(t => (Guid?)t.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }
    }
}
