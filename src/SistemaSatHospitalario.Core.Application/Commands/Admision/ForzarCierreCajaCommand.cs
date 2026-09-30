using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class ForzarCierreCajaCommand : IRequest<Guid>
    {
        public Guid CajaId { get; set; }
    }

    public class ForzarCierreCajaCommandHandler : IRequestHandler<ForzarCierreCajaCommand, Guid>
    {
        private readonly IApplicationDbContext _context;

        public ForzarCierreCajaCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<Guid> Handle(ForzarCierreCajaCommand request, CancellationToken cancellationToken)
        {
            // Buscar la caja por Id
            var caja = await _context.CajasDiarias
                .FirstOrDefaultAsync(c => c.Id == request.CajaId, cancellationToken);

            if (caja == null)
            {
                throw new InvalidOperationException("No se encontró la caja especificada.");
            }

            if (caja.EstadoId != EstadoCajaConstants.AbiertaId)
            {
                throw new InvalidOperationException("La caja ya no se encuentra abierta.");
            }

            // Cargar catálogo de métodos de pago activos
            var catalogoMetodos = await _context.CatalogoMetodosPago
                .Where(m => m.Activo)
                .ToListAsync(cancellationToken);

            // Cargar recibos y pagos vinculados a esta caja
            var recibos = await _context.RecibosFactura
                .Include(r => r.DetallesPago)
                .Where(r => r.CajaDiariaId == caja.Id)
                .ToListAsync(cancellationToken);

            var allPayments = recibos.SelectMany(r => r.DetallesPago).ToList();

            var calculados = SistemaSatHospitalario.Core.Application.Common.Helpers.CajaCalculationHelper.CalcularMetodosEsperados(catalogoMetodos, allPayments);
            var declaracionesPorMetodo = new List<CajaDeclaracionMetodo>();
            decimal totalCobradoBaseUSD = 0;

            foreach (var calc in calculados)
            {
                totalCobradoBaseUSD += calc.EsperadoNetoBase;

                // Forzar cierre: el monto ingresado físico declarado coincide exactamente con lo esperado del sistema
                declaracionesPorMetodo.Add(new CajaDeclaracionMetodo(
                    caja.Id,
                    calc.Metodo.Id,
                    new CajaDeclaracionMontos(
                        calc.EsperadoIngresoOriginal,
                        calc.EsperadoVueltosOriginal,
                        calc.EsperadoIngresoOriginal,
                        calc.EsperadoVueltosOriginal,
                        0m,
                        0m)));
            }

            // Transición a CerradaPorAsistente de forma automatizada por el Administrador (Diferencia = 0)
            foreach (var declaracion in declaracionesPorMetodo)
            {
                _context.CajasDeclaracionesMetodos.Add(declaracion);
            }
            caja.CerrarPorAsistente(totalCobradoBaseUSD, totalCobradoBaseUSD, 0m);

            await _context.SaveChangesAsync(cancellationToken);

            return caja.Id;
        }
    }
}
