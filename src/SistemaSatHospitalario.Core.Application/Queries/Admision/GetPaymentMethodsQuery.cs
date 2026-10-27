using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class PaymentMethodDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public bool IsUSD { get; set; }
        public bool IsVuelto { get; set; }
        public int GrupoMoneda { get; set; }
        public string? MonedaCodigo { get; set; }
        public string? MonedaSimbolo { get; set; }
        public string? MonedaNombre { get; set; }
        public bool EsBaseUsd { get; set; }
        public bool Activo { get; set; }
        public int Orden { get; set; }

        public string Nombre { get => Name; set => Name = value; }
        public string Valor { get => Value; set => Value = value; }
        public bool EsUSD { get => IsUSD; set => IsUSD = value; }
        public bool EsVuelto { get => IsVuelto; set => IsVuelto = value; }
    }

    public class GetPaymentMethodsQuery : IRequest<List<PaymentMethodDto>>
    {
        public bool SoloActivos { get; set; } = true;
    }

    public class GetPaymentMethodsQueryHandler : IRequestHandler<GetPaymentMethodsQuery, List<PaymentMethodDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetPaymentMethodsQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<PaymentMethodDto>> Handle(GetPaymentMethodsQuery request, CancellationToken cancellationToken)
        {
            var query = _context.CatalogoMetodosPago.AsQueryable();

            if (request.SoloActivos)
            {
                query = query.Where(x => x.Activo);
            }

            return await query
                .OrderBy(x => x.Orden)
                .Select(x => new PaymentMethodDto
                {
                    Id = x.Id,
                    Name = x.Nombre,
                    Value = x.Valor,
                    IsUSD = x.EsUSD,
                    IsVuelto = x.EsVuelto,
                    GrupoMoneda = x.GrupoMoneda,
                    MonedaCodigo = x.Moneda != null ? x.Moneda.Codigo : (x.GrupoMoneda == 1 ? "USD" : "VES"),
                    MonedaSimbolo = x.Moneda != null ? x.Moneda.Simbolo : (x.GrupoMoneda == 1 ? "$" : "Bs."),
                    MonedaNombre = x.Moneda != null ? x.Moneda.Nombre : (x.GrupoMoneda == 1 ? "Dólar" : "Bolívar"),
                    EsBaseUsd = x.Moneda != null ? x.Moneda.EsBaseUsd : (x.GrupoMoneda == 1),
                    Activo = x.Activo,
                    Orden = x.Orden
                })
                .ToListAsync(cancellationToken);
        }
    }
}
