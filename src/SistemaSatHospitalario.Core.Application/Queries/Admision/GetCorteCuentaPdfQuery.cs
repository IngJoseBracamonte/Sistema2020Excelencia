using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetCorteCuentaPdfQuery : IRequest<CorteCuentaPdfDto?>
    {
        public Guid CuentaId { get; set; }
        public string? Diagnostico { get; set; }
    }

    public class GetCorteCuentaPdfQueryHandler : IRequestHandler<GetCorteCuentaPdfQuery, CorteCuentaPdfDto?>
    {
        private readonly IApplicationDbContext _context;

        public GetCorteCuentaPdfQueryHandler(IApplicationDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<CorteCuentaPdfDto?> Handle(GetCorteCuentaPdfQuery request, CancellationToken cancellationToken)
        {
            var cuenta = await _context.CuentasServicios
                .Include(c => c.Detalles)
                    .ThenInclude(d => d.TipoServicioNav)
                .Include(c => c.Detalles)
                    .ThenInclude(d => d.AreaClinica)
                .Include(c => c.Paciente)
                .Include(c => c.Convenio)
                .Include(c => c.AreaClinica)
                .Include(c => c.Medico)
                .Include(c => c.EstadoNav)
                .Include(c => c.TipoIngresoNav)
                .AsSplitQuery()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == request.CuentaId, cancellationToken);

            if (cuenta == null)
            {
                return null;
            }

            // Tasa Oficial BCV activa
            var tasaBcv = await _context.TasaCambio
                .OrderByDescending(t => t.Fecha)
                .Select(t => t.Monto)
                .FirstOrDefaultAsync(cancellationToken);

            if (tasaBcv <= 0)
            {
                tasaBcv = 36.5m;
            }

            // Historial de Pagos / Abonos
            var recibos = await _context.RecibosFactura
                .Include(r => r.DetallesPago)
                    .ThenInclude(dp => dp.MetodoPagoNav)
                .AsSplitQuery()
                .AsNoTracking()
                .Where(r => r.CuentaServicioId == cuenta.Id && (r.EstadoFiscalNav == null || r.EstadoFiscalNav.Nombre != EstadoConstants.Anulada))
                .OrderBy(r => r.FechaEmision)
                .ToListAsync(cancellationToken);

            var pagosList = new List<CorteCuentaPagoDto>();
            foreach (var r in recibos)
            {
                foreach (var dp in r.DetallesPago)
                {
                    var fechaPagoReal = dp.FechaPago != default ? dp.FechaPago : r.FechaEmision;
                    pagosList.Add(new CorteCuentaPagoDto
                    {
                        Fecha = VenezuelaTimeHelper.ToVenezuelaTime(fechaPagoReal),
                        MetodoPago = dp.MetodoPagoNav?.Nombre ?? "Pago / Abono",
                        Referencia = dp.ReferenciaBancaria ?? string.Empty,
                        MontoUSD = dp.EquivalenteAbonadoBase,
                        MontoBS = dp.EquivalenteAbonadoBase * tasaBcv
                    });
                }
            }
            pagosList = pagosList.OrderBy(p => p.Fecha).ToList();

            decimal totalPagadoCxc = 0m;
            if (_context.CuentasPorCobrar != null)
            {
                var ar = await _context.CuentasPorCobrar
                    .AsNoTracking()
                    .FirstOrDefaultAsync(a => a.CuentaServicioId == cuenta.Id && a.Estado != EstadoConstants.Anulada, cancellationToken);
                if (ar != null && ar.MontoPagadoBase > 0)
                {
                    totalPagadoCxc = ar.MontoPagadoBase;
                }
            }

            var totalAbonadoUsd = Math.Max(pagosList.Sum(p => p.MontoUSD), totalPagadoCxc);

            // Responsable o Garante de Ingreso
            var responsable = await _context.ResponsablesIngreso
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.CuentaServicioId == cuenta.Id, cancellationToken);

            // Mapeo y clasificación clínica de detalles (excluyendo ítems omitidos del Corte de Cuenta)
            var itemsList = new List<CorteCuentaItemDto>();
            foreach (var d in cuenta.Detalles)
            {
                if (d.IncluidoEnTarifaBase)
                {
                    continue;
                }

                var rubro = DeterminarRubro(d);
                var precioUnitarioUsd = d.Precio;
                var subtotalUsd = d.Precio * d.Cantidad;
                var precioBs = precioUnitarioUsd * tasaBcv;
                var subtotalBs = subtotalUsd * tasaBcv;

                itemsList.Add(new CorteCuentaItemDto
                {
                    Rubro = rubro,
                    Descripcion = LimpiarSufijoMedicoParentesis(d.Descripcion),
                    Cantidad = d.Cantidad,
                    PrecioUnitarioUSD = precioUnitarioUsd,
                    SubtotalUSD = subtotalUsd,
                    PrecioUnitarioBS = precioBs,
                    SubtotalBS = subtotalBs,
                    EsCortesia = false,
                    FechaCarga = VenezuelaTimeHelper.ToVenezuelaTime(d.FechaCarga),
                    AreaOrigen = d.AreaClinica?.Nombre ?? cuenta.AreaClinica?.Nombre ?? cuenta.SubAreaClinica
                });
            }

            var totalNetoUsd = itemsList.Sum(i => i.SubtotalUSD);
            const decimal cortesiasUsd = 0m;
            var subtotalServiciosUsd = totalNetoUsd;
            var diffSaldo = totalNetoUsd - totalAbonadoUsd;
            var saldoPendienteUsd = diffSaldo <= 0.005m ? 0m : Math.Max(0m, diffSaldo);

            var tipoIngresoTexto = cuenta.TipoIngresoNav?.Nombre ?? TipoIngresoConstants.ToLegacyString(cuenta.TipoIngresoId);
            var ubicacionCama = !string.IsNullOrWhiteSpace(cuenta.AreaClinica?.Nombre)
                ? cuenta.AreaClinica.Nombre
                : (!string.IsNullOrWhiteSpace(cuenta.SubAreaClinica) ? cuenta.SubAreaClinica : tipoIngresoTexto);

            var fechaIngresoLocal = VenezuelaTimeHelper.ToVenezuelaTime(cuenta.FechaCarga);
            var numeroCorte = $"CC-{fechaIngresoLocal:yyyyMMdd}-{cuenta.Id.ToString()[..6].ToUpperInvariant()}";

            var medicoTratanteNombre = cuenta.Medico?.Nombre;
            if (string.IsNullOrWhiteSpace(medicoTratanteNombre))
            {
                medicoTratanteNombre = await _context.OrdenesCirugia
                    .AsNoTracking()
                    .Where(o => o.CuentaServicioId == cuenta.Id && o.Estado != EstadoCirugiaConstants.Cancelada)
                    .OrderByDescending(o => o.FechaCreacion)
                    .Select(o => o.Medico.Nombre)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            if (string.IsNullOrWhiteSpace(medicoTratanteNombre))
            {
                var detallesConMedico = cuenta.Detalles
                    .Where(d => !d.IncluidoEnTarifaBase && d.MedicoResponsableId.HasValue)
                    .OrderByDescending(d =>
                        d.TipoServicioNav != null &&
                        (d.TipoServicioNav.Nombre.ToUpper().Contains("MEDICO") ||
                         d.TipoServicioNav.Nombre.ToUpper().Contains("MÉDICO") ||
                         d.TipoServicioNav.Nombre.ToUpper().Contains("CONSULTA") ||
                         d.TipoServicioNav.Nombre.ToUpper().Contains("HONORARIO")))
                    .ThenByDescending(d => d.FechaCarga)
                    .ToList();

                var medicoIds = detallesConMedico
                    .Select(d => d.MedicoResponsableId!.Value)
                    .Distinct()
                    .ToList();

                if (medicoIds.Count > 0)
                {
                    var medicosPorId = await _context.Medicos
                        .AsNoTracking()
                        .Where(m => medicoIds.Contains(m.Id))
                        .Select(m => new { m.Id, m.Nombre })
                        .ToDictionaryAsync(m => m.Id, m => m.Nombre, cancellationToken);

                    foreach (var detalle in detallesConMedico)
                    {
                        if (detalle.MedicoResponsableId.HasValue &&
                            medicosPorId.TryGetValue(detalle.MedicoResponsableId.Value, out var nombre) &&
                            !string.IsNullOrWhiteSpace(nombre))
                        {
                            medicoTratanteNombre = nombre;
                            break;
                        }
                    }
                }
            }

            return new CorteCuentaPdfDto
            {
                CuentaId = cuenta.Id,
                NumeroCorte = numeroCorte,
                FechaEmision = VenezuelaTimeHelper.Now(),
                FechaIngreso = fechaIngresoLocal,
                PacienteNombre = cuenta.Paciente?.NombreCorto ?? "PACIENTE NO REGISTRADO",
                PacienteCedula = cuenta.Paciente?.CedulaPasaporte ?? "N/A",
                PacienteEdad = cuenta.Paciente?.FechaNacimiento.HasValue == true
                    ? $"{(int)((VenezuelaTimeHelper.Today() - cuenta.Paciente.FechaNacimiento.Value).TotalDays / 365.25)} Años"
                    : null,
                TipoIngreso = tipoIngresoTexto,
                UbicacionCama = ubicacionCama,
                MedicoTratante = string.IsNullOrWhiteSpace(medicoTratanteNombre) ? "MÉDICO TRATANTE GENERAL" : medicoTratanteNombre,
                Diagnostico = string.IsNullOrWhiteSpace(request.Diagnostico)
                    ? "DIAGNÓSTICO GENERAL / CONTROL MÉDICO"
                    : request.Diagnostico.Trim(),
                ConvenioSeguro = cuenta.Convenio?.Nombre ?? "PARTICULAR",
                ResponsableNombre = responsable?.NombresApellidos,
                ResponsableCedula = responsable?.CedulaPasaporte,
                ResponsableTelefono = responsable?.TelefonoPrincipal,
                ResponsableRelacion = responsable?.Parentesco,
                TasaBcv = tasaBcv,
                SubtotalServiciosUSD = subtotalServiciosUsd,
                CortesiasUSD = cortesiasUsd,
                TotalNetoUSD = totalNetoUsd,
                TotalAbonadoUSD = totalAbonadoUsd,
                SaldoPendienteUSD = saldoPendienteUsd,
                SubtotalServiciosBS = subtotalServiciosUsd * tasaBcv,
                CortesiasBS = cortesiasUsd * tasaBcv,
                TotalNetoBS = totalNetoUsd * tasaBcv,
                TotalAbonadoBS = totalAbonadoUsd * tasaBcv,
                SaldoPendienteBS = saldoPendienteUsd * tasaBcv,
                Items = itemsList,
                Pagos = pagosList
            };
        }

        private static string LimpiarSufijoMedicoParentesis(string? descripcion)
        {
            if (string.IsNullOrWhiteSpace(descripcion))
            {
                return string.Empty;
            }

            return Regex.Replace(
                descripcion,
                @"\s*\(M[eé]d:\s*[^)]+\)",
                string.Empty,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                TimeSpan.FromMilliseconds(100)).Trim();
        }

        private static string DeterminarRubro(DetalleServicioCuenta d)
        {
            var nombre = d.TipoServicioNav?.Nombre?.ToUpperInvariant() ?? string.Empty;
            if (nombre.Contains("MEDICO") || nombre.Contains("MÉDICO") || nombre.Contains("CONSULTA") || nombre.Contains("HONORARIO"))
            {
                return "Servicios Médicos / Consultas";
            }
            if (nombre.Contains("HOSPITALIZACION") || nombre.Contains("HOSPITALIZACIÓN") || nombre.Contains("ESTANCIA") || nombre.Contains("HABITACION") || nombre.Contains("HABITACIÓN") || nombre.Contains("CAMA"))
            {
                return "Hospitalización / Estancia";
            }
            if (nombre.Contains("LABORATORIO") || nombre.Contains("LAB") || nombre.Contains("RX") || nombre.Contains("RAYOS") || nombre.Contains("TOMO") || nombre.Contains("IMAGEN"))
            {
                return "Laboratorio e Imágenes";
            }
            if (nombre.Contains("CIRUGIA") || nombre.Contains("CIRUGÍA") || nombre.Contains("QUIROFANO") || nombre.Contains("QUIRÓFANO"))
            {
                return "Procedimientos Quirúrgicos";
            }

            return d.TipoServicioId switch
            {
                TipoServicioConstants.Medico => "Servicios Médicos / Consultas",
                TipoServicioConstants.Laboratorio => "Laboratorio e Imágenes",
                TipoServicioConstants.RX => "Laboratorio e Imágenes",
                TipoServicioConstants.Tomo => "Laboratorio e Imágenes",
                TipoServicioConstants.Informe => "Informes y Estudios",
                _ => "Insumos y Medicamentos"
            };
        }
    }
}
