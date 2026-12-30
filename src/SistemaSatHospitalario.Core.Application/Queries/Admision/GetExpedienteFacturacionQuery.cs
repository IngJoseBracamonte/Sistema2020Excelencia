using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetExpedienteFacturacionQuery : IRequest<List<ExpedienteFacturacionDto>>
    {
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public string SearchTerm { get; set; }
        public string? FilterType { get; set; }
        public bool? SoloCompromiso { get; set; }
    }

    public class GetExpedienteFacturacionQueryHandler : IRequestHandler<GetExpedienteFacturacionQuery, List<ExpedienteFacturacionDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly IIdentityService _identityService;

        public GetExpedienteFacturacionQueryHandler(IApplicationDbContext context, IIdentityService identityService)
        {
            _context = context;
            _identityService = identityService;
        }

        public async Task<List<ExpedienteFacturacionDto>> Handle(GetExpedienteFacturacionQuery request, CancellationToken cancellationToken)
        {
            var config = await _context.ConfiguracionGeneral.FirstOrDefaultAsync(cancellationToken);
            bool facturarLaboratorio = config?.FacturarLaboratorio ?? false;

            var query = from d in _context.DetallesServicioCuenta.Include(d => d.TipoServicioNav)
                        join c in _context.CuentasServicios.Include(c => c.TipoIngresoNav) on d.CuentaServicioId equals c.Id
                        join p in _context.PacientesAdmision on c.PacienteId equals p.Id
                        join rf in _context.RecibosFactura on c.Id equals rf.CuentaServicioId into rfGroup
                        from rf in rfGroup.DefaultIfEmpty()
                        join sm in _context.SegurosConvenios on c.ConvenioId equals sm.Id into smGroup
                        from sm in smGroup.DefaultIfEmpty()
                        join ar in _context.CuentasPorCobrar on c.Id equals ar.CuentaServicioId into arGroup
                        from ar in arGroup.DefaultIfEmpty()
                        join cita in _context.CitasMedicas on c.Id equals cita.CuentaServicioId into citaGroup
                        from cita in citaGroup.DefaultIfEmpty()
                        where c.EstadoId != EstadoCuentaConstants.AnuladaId
                        select new { d, c, p, rf, sm, ar, CitaEstado = cita != null ? EstadoCitaConstants.ToLegacyString(cita.EstadoId) : null };

            if (request.StartDate.HasValue)
            {
                var start = request.StartDate.Value.Date;
                query = query.Where(x => x.d.FechaCarga >= start);
            }
            
            if (request.EndDate.HasValue)
            {
                var end = request.EndDate.Value.Date.AddDays(1).AddTicks(-1);
                query = query.Where(x => x.d.FechaCarga <= end);
            }

            // Filtro Laboratorio por ID canónico (TipoServicioConstants.Laboratorio = 2)
            if (!facturarLaboratorio)
            {
                query = query.Where(x => x.d.TipoServicioId != TipoServicioConstants.Laboratorio);
            }

            // Filtro por tipo de paciente (convenios, particulares, todo)
            var filter = string.IsNullOrEmpty(request.FilterType) ? "convenio" : request.FilterType.ToLower();
            if (filter == "convenio")
            {
                query = query.Where(x => x.c.ConvenioId != null);
            }
            else if (filter == "particular")
            {
                query = query.Where(x => x.c.ConvenioId == null);
            }

            // Filtro de búsqueda
            if (!string.IsNullOrEmpty(request.SearchTerm))
            {
                query = query.Where(x => x.p.NombreCorto.Contains(request.SearchTerm) || x.p.CedulaPasaporte.Contains(request.SearchTerm));
            }

            // Filtro de Compromiso de Pago
            if (request.SoloCompromiso.HasValue && request.SoloCompromiso.Value)
            {
                query = query.Where(x => x.ar != null && x.ar.CompromisoGenerado);
            }

            var results = await query.OrderByDescending(x => x.d.FechaCarga).ToListAsync(cancellationToken);

            var cuentaIds = results.Select(x => x.c.Id).Distinct().ToList();
            var responsablesPorCuenta = cuentaIds.Count > 0 && _context.ResponsablesIngreso != null
                ? (await _context.ResponsablesIngreso
                    .AsNoTracking()
                    .Where(r => cuentaIds.Contains(r.CuentaServicioId))
                    .ToListAsync(cancellationToken))
                    .GroupBy(r => r.CuentaServicioId)
                    .ToDictionary(g => g.Key, g => g.First())
                : new Dictionary<Guid, ResponsableIngreso>();

            // Fetch users for Biller/Role logic (Joseph Bracamonte, Asistente Particular)
            var users = await _identityService.GetUsersAsync();
            var userMap = users.ToDictionary(u => u.Id.ToString(), u => u);

            return results.Select(x => {
                // El facturador es el que cargó el servicio si está pendiente, 
                // o el que facturó (de la caja) si está facturado.
                string facturadorId = null;
                if (x.rf != null && x.rf.CajaDiariaId.HasValue)
                {
                    facturadorId = _context.CajasDiarias.FirstOrDefault(cd => cd.Id == x.rf.CajaDiariaId.Value)?.UsuarioIdentityId?.ToString();
                }
                
                string facturadorInfo = "SISTEMA";
                if (!string.IsNullOrEmpty(facturadorId) && userMap.TryGetValue(facturadorId, out var user))
                {
                    var role = user.Roles.FirstOrDefault()?.Replace("Asistente", "Asist.");
                    facturadorInfo = $"{user.FullName}, {role ?? "Personal"}";
                }

                // Obtener método de pago si existe factura
                string metodo = "N/A";
                if (x.rf != null)
                {
                    var payment = _context.DetallesPago.Include(dp => dp.MetodoPagoNav).FirstOrDefault(dp => dp.ReciboFacturaId == x.rf.Id);
                    metodo = payment?.MetodoPagoNav?.Nombre ?? "N/A";
                }

                string estadoFacturacion;
                if (x.CitaEstado == EstadoConstants.Cancelado || x.CitaEstado == EstadoConstants.Cancelada)
                {
                    estadoFacturacion = "No Efectuado";
                }
                else if (x.c.EstadoId == EstadoCuentaConstants.FacturadaId
                    && (x.ar == null || x.ar.SaldoPendienteBase <= 0.005m || (x.c.ConvenioId != null && x.ar.IsAudited)))
                {
                    estadoFacturacion = "Facturado";
                }
                else
                {
                    estadoFacturacion = "Pendiente";
                }

                responsablesPorCuenta.TryGetValue(x.c.Id, out var resp);

                return new ExpedienteFacturacionDto
                {
                    Id = x.d.Id,
                    Fecha = x.d.FechaCarga,
                    PacienteNombre = x.p.NombreCorto,
                    PacienteCedula = x.p.CedulaPasaporte,
                    PacienteTelefono = x.p.TelefonoContact,
                    Estudio = x.d.Descripcion,
                    TipoIngreso = x.c.TipoIngresoNav?.Nombre ?? "General",
                    SeguroNombre = x.sm?.Nombre ?? "PARTICULAR",
                    MetodoPago = metodo,
                    MontoUSD = x.d.Precio * x.d.Cantidad,
                    CuentaMontoTotalUSD = x.ar?.MontoTotalBase,
                    CuentaMontoAbonadoUSD = x.ar?.MontoPagadoBase,
                    CuentaSaldoPendienteUSD = x.ar == null
                        ? (decimal?)null
                        : ((x.ar.MontoTotalBase - x.ar.MontoPagadoBase) > 0.005m
                            ? x.ar.MontoTotalBase - x.ar.MontoPagadoBase
                            : 0m),
                    FacturadoPor = facturadorInfo,
                    Estado = estadoFacturacion,
                    TipoServicio = x.d.TipoServicioNav?.Nombre ?? "Servicio",
                    CuentaPorCobrarId = x.ar?.Id,
                    QuienAutorizo = x.ar?.QuienAutorizo,
                    DoctorProcedimiento = x.ar?.DoctorProcedimiento,
                    InformacionAdicional = x.ar?.InformacionAdicional,
                    CompromisoGenerado = x.ar?.CompromisoGenerado ?? false,
                    GarantiaGenerada = x.ar?.GarantiaGenerada ?? false,
                    DiasLiquidar = x.ar?.DiasLiquidar,
                    Cuotas = x.ar?.Cuotas,
                    FechaCompromiso = x.ar?.FechaCompromiso,
                    FechaVencimiento = x.ar?.FechaVencimiento,
                    FechaNacimiento = x.p.FechaNacimiento,
                    ResponsableNombre = resp?.NombresApellidos,
                    ResponsableCedula = resp?.CedulaPasaporte,
                    ResponsableParentesco = resp?.Parentesco,
                    ResponsableTelefono = resp?.TelefonoPrincipal,
                    ResponsableDireccion = resp?.DireccionHabitacion
                };
            }).ToList();
        }
    }
}
