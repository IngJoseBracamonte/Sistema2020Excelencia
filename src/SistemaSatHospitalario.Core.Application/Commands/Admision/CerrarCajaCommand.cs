using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class MetodoDeclaradoDto
    {
        public string MetodoPago { get; set; } = string.Empty;
        public decimal MontoIngreso { get; set; }
        public decimal MontoVueltos { get; set; }
    }

    public class CerrarCajaCommand : IRequest<CerrarCajaResult>
    {
        public string UsuarioId { get; set; } = string.Empty;
        public List<MetodoDeclaradoDto> Declaracion { get; set; } = new();
    }

    public class CerrarCajaCommandHandler : IRequestHandler<CerrarCajaCommand, CerrarCajaResult>
    {
        private readonly ICajaAdministrativaRepository _repository;
        private readonly IApplicationDbContext _context;
        private readonly IUserResolverService _userResolver;

        public CerrarCajaCommandHandler(ICajaAdministrativaRepository repository, IApplicationDbContext context, IUserResolverService userResolver)
        {
            _repository = repository;
            _context = context;
            _userResolver = userResolver;
        }

        public async Task<CerrarCajaResult> Handle(CerrarCajaCommand request, CancellationToken cancellationToken)
        {
            var cajaAbierta = await _repository.ObtenerCajaAbiertaPorUsuarioAsync(request.UsuarioId, cancellationToken);
            if (cajaAbierta == null)
            {
                throw new InvalidOperationException("No se encontró ninguna caja abierta para este usuario.");
            }

            // Cargar catálogo de métodos de pago activos
            var catalogoMetodos = await _context.CatalogoMetodosPago
                .Where(m => m.Activo)
                .ToListAsync(cancellationToken);

            // Cargar recibos y pagos vinculados a esta caja
            var recibos = await _context.RecibosFactura
                .Include(r => r.DetallesPago)
                .Where(r => r.CajaDiariaId == cajaAbierta.Id)
                .ToListAsync(cancellationToken);

            var allPayments = recibos.SelectMany(r => r.DetallesPago).ToList();

            var listMetodosDesglose = new List<object>();
            var declaracionesPorMetodo = new List<CajaDeclaracionMetodo>();
            decimal totalIngresadoBaseUSD = 0;
            decimal totalCobradoBaseUSD = 0;
            decimal totalDeclaradoVueltosBaseUSD = 0;
            decimal totalDeclaradoIngresosBS = 0;

            var calculados = SistemaSatHospitalario.Core.Application.Common.Helpers.CajaCalculationHelper.CalcularMetodosEsperados(catalogoMetodos, allPayments);

            foreach (var calc in calculados)
            {
                var metodo = calc.Metodo;
                var declaracionMetodo = request.Declaracion.FirstOrDefault(d => d.MetodoPago == metodo.Valor) 
                                        ?? new MetodoDeclaradoDto { MetodoPago = metodo.Valor };

                decimal esperadoIngresoOriginal = calc.EsperadoIngresoOriginal;
                decimal esperadoVueltosOriginal = calc.EsperadoVueltosOriginal;
                decimal esperadoNetoOriginal = calc.EsperadoNetoOriginal;
                decimal esperadoNetoBase = calc.EsperadoNetoBase;

                // Declarado por el usuario
                decimal declaradoIngresoOriginal = declaracionMetodo.MontoIngreso;
                decimal declaradoVueltosOriginal = declaracionMetodo.MontoVueltos;
                decimal declaradoNetoOriginal = declaradoIngresoOriginal - declaradoVueltosOriginal;

                // Convertir lo declarado a USD base para auditoría consolidada
                // Usar la tasa del día de la caja (si no hay pagos, usar 1 o tasa de la configuración)
                decimal tasaCambioCaja = recibos.FirstOrDefault(r => r.TasaCambioDia > 0)?.TasaCambioDia ?? 1;
                
                decimal ConvertToUsdBase(decimal amount)
                {
                    if (metodo.GrupoMoneda == 1 || metodo.EsUSD)
                    {
                        return amount;
                    }
                    return tasaCambioCaja > 0 ? amount / tasaCambioCaja : 0;
                }

                decimal declaradoIngresoBase = ConvertToUsdBase(declaradoIngresoOriginal);
                decimal declaradoVueltosBase = ConvertToUsdBase(declaradoVueltosOriginal);
                decimal declaradoNetoBase = declaradoIngresoBase - declaradoVueltosBase;

                // Diferencia en moneda original
                decimal diferenciaOriginal = declaradoNetoOriginal - esperadoNetoOriginal;
                decimal diferenciaBase = declaradoNetoBase - esperadoNetoBase;

                totalIngresadoBaseUSD += declaradoNetoBase;
                totalCobradoBaseUSD += esperadoNetoBase;
                totalDeclaradoVueltosBaseUSD += declaradoVueltosBase;

                if (!metodo.EsUSD && metodo.GrupoMoneda != 1)
                {
                    totalDeclaradoIngresosBS += declaradoIngresoOriginal;
                }

                listMetodosDesglose.Add(new
                {
                    MetodoPago = metodo.Valor,
                    Nombre = metodo.Nombre,
                    EsUSD = metodo.EsUSD,
                    MontoIngreso = declaradoIngresoOriginal,
                    MontoVueltos = declaradoVueltosOriginal,
                    TotalDeclarado = declaradoNetoOriginal,
                    MontoEsperadoIngreso = esperadoIngresoOriginal,
                    MontoEsperadoVueltos = esperadoVueltosOriginal,
                    TotalEsperado = esperadoNetoOriginal,
                    DiferenciaOriginal = diferenciaOriginal,
                    DiferenciaBase = diferenciaBase
                });

                declaracionesPorMetodo.Add(new CajaDeclaracionMetodo(
                    cajaAbierta.Id,
                    metodo.Id,
                    new CajaDeclaracionMontos(
                        declaradoIngresoOriginal,
                        declaradoVueltosOriginal,
                        esperadoIngresoOriginal,
                        esperadoVueltosOriginal,
                        diferenciaOriginal,
                        diferenciaBase)));
            }

            decimal totalDiferenciaUSD = totalIngresadoBaseUSD - totalCobradoBaseUSD;

            // Cambiar estado a CerradaPorAsistente
            _context.CajasDeclaracionesMetodos.AddRange(declaracionesPorMetodo);
            cajaAbierta.CerrarPorAsistente(totalIngresadoBaseUSD, totalCobradoBaseUSD, totalDiferenciaUSD);
            await _repository.GuardarCambiosAsync(cancellationToken);

            return new CerrarCajaResult
            {
                CajaId = cajaAbierta.Id,
                TotalIngresosUSD = totalIngresadoBaseUSD,
                TotalVueltoUSD = totalDeclaradoVueltosBaseUSD,
                TotalIngresosBS = totalDeclaradoIngresosBS,
                ConteoVentas = recibos.Count,
                Usuario = await _userResolver.ResolveUserIdAsync(cajaAbierta.UsuarioIdentityId,cancellationToken),
                FechaCierre = DateTime.UtcNow
            };
        }
    }
}
