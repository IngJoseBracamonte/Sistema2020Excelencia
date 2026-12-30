using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using System.Linq;
using System.Collections.Generic;

using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admision
{
    [Authorize(Roles = AuthorizationConstants.AdminRoles + "," + AuthorizationConstants.AsistenteSeguro + "," + AuthorizationConstants.AsistenteDeSeguros)]
    [ApiController]
    [Route("api/[controller]")]
    public class SegurosController : ControllerBase
    {
        private readonly IPdfService _pdfService;
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUserService;

        public SegurosController(IPdfService pdfService, IApplicationDbContext context, ICurrentUserService currentUserService)
        {
            _pdfService = pdfService;
            _context = context;
            _currentUserService = currentUserService;
        }


        private static List<Guid> ObtenerCxcIds(CompromisoPagoDto dto)
        {
            var cxcIds = dto.CuentasPorCobrarIds ?? new List<Guid>();
            if (dto.CuentaPorCobrarId.HasValue && !cxcIds.Contains(dto.CuentaPorCobrarId.Value))
            {
                cxcIds.Add(dto.CuentaPorCobrarId.Value);
            }
            return cxcIds;
        }


        /// <summary>
        /// Hidrata los importes del compromiso desde CxC. Los importes de cuenta son
        /// la fuente autoritativa; los detalles de pago se usan para trazabilidad.
        /// </summary>
        private async Task SincronizarMontosRealesDesdeCuentasAsync(CompromisoPagoDto dto)
        {
            var cxcIds = ObtenerCxcIds(dto).Distinct().ToList();
            if (cxcIds.Count == 0)
            {
                return;
            }

            var cxcs = await _context.CuentasPorCobrar
                .AsNoTracking()
                .Include(c => c.Cuenta)
                    .ThenInclude(c => c.Detalles)
                .Where(c => cxcIds.Contains(c.Id))
                .ToListAsync();

            if (cxcs.Count == 0)
            {
                return;
            }

            dto.MontoTotal = Math.Round(cxcs.Sum(c => c.MontoTotalBase), 2, MidpointRounding.AwayFromZero);
            dto.MontoAbonado = Math.Round(cxcs.Sum(c => c.MontoPagadoBase), 2, MidpointRounding.AwayFromZero);
            dto.SaldoPendiente = Math.Round(cxcs.Sum(c => c.SaldoPendienteBase), 2, MidpointRounding.AwayFromZero);

            var cuentaServicioIds = cxcs.Select(c => c.CuentaServicioId).Distinct().ToList();
            var pagos = await _context.DetallesPago
                .AsNoTracking()
                .Include(dp => dp.MetodoPagoNav)
                .Include(dp => dp.ReciboFactura)
                .Where(dp =>
                    !dp.Anulado &&
                    cuentaServicioIds.Contains(dp.ReciboFactura.CuentaServicioId) &&
                    dp.ReciboFactura.EstadoFiscalId != EstadoFiscalConstants.AnuladaId)
                .OrderBy(dp => dp.FechaPago)
                .ToListAsync();

            var abonos = new List<AbonoReconocidoCompromisoDto>();
            foreach (var reciboGroup in pagos.GroupBy(dp => dp.ReciboFacturaId))
            {
                var recibo = reciboGroup.First().ReciboFactura;
                var vueltoEnDetalles = reciboGroup
                    .Where(dp => dp.MetodoPagoNav?.EsVuelto == true)
                    .Sum(dp => Math.Abs(dp.EquivalenteAbonadoBase));
                var vueltoRegistrado = Math.Max(vueltoEnDetalles, recibo?.MontoVueltoUSD ?? 0m);
                var pendientePorDescontar = vueltoRegistrado;

                foreach (var pago in reciboGroup
                    .Where(dp => dp.MetodoPagoNav?.EsVuelto != true && dp.EquivalenteAbonadoBase > 0m)
                    .OrderBy(dp => dp.FechaPago))
                {
                    var montoBruto = pago.EquivalenteAbonadoBase;
                    var montoDescontado = Math.Min(montoBruto, pendientePorDescontar);
                    var montoNeto = Math.Round(montoBruto - montoDescontado, 2, MidpointRounding.AwayFromZero);
                    pendientePorDescontar = Math.Max(0m, pendientePorDescontar - montoDescontado);

                    if (montoNeto <= 0m) continue;

                    abonos.Add(new AbonoReconocidoCompromisoDto
                    {
                        FechaPago = pago.FechaPago,
                        MetodoPago = pago.MetodoPagoNav?.Nombre ?? "Método no especificado",
                        Referencia = string.IsNullOrWhiteSpace(pago.ReferenciaBancaria) ? null : pago.ReferenciaBancaria,
                        MontoEquivalenteUSD = montoNeto
                    });
                }
            }

            // La suma del detalle histórico nunca debe superar el abono contabilizado en CxC.
            // Esto también protege contra vueltos heredados que no quedaron asociados al recibo correcto.
            var montoDisponibleParaReconocer = Math.Max(0m, dto.MontoAbonado);
            var abonosAjustados = new List<AbonoReconocidoCompromisoDto>();
            foreach (var abono in abonos.OrderBy(a => a.FechaPago))
            {
                if (montoDisponibleParaReconocer <= 0m)
                {
                    break;
                }

                var montoReconocido = Math.Min(abono.MontoEquivalenteUSD, montoDisponibleParaReconocer);
                if (montoReconocido <= 0m)
                {
                    continue;
                }

                abonosAjustados.Add(new AbonoReconocidoCompromisoDto
                {
                    FechaPago = abono.FechaPago,
                    MetodoPago = abono.MetodoPago,
                    Referencia = abono.Referencia,
                    MontoEquivalenteUSD = Math.Round(montoReconocido, 2, MidpointRounding.AwayFromZero)
                });
                montoDisponibleParaReconocer = Math.Max(
                    0m,
                    Math.Round(montoDisponibleParaReconocer - montoReconocido, 2, MidpointRounding.AwayFromZero));
            }

            dto.AbonosReconocidos = abonosAjustados;

            var detallesCuenta = cxcs
                .Where(c => c.Cuenta != null)
                .SelectMany(c => c.Cuenta.Detalles)
                .GroupBy(d => d.Id)
                .Select(g => g.First())
                .ToList();
            var detallesMarcados = detallesCuenta.Where(d => d.MostrarEnCompromiso).ToList();
            var detallesParaCompromiso = detallesMarcados.Count > 0 ? detallesMarcados : detallesCuenta;

            if (detallesParaCompromiso.Count > 0)
            {
                var conceptosEsperados = detallesParaCompromiso
                    .Select(d => d.Descripcion)
                    .Where(d => !string.IsNullOrWhiteSpace(d))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var conceptosActuales = (dto.Conceptos ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var faltaAlgunConcepto = conceptosEsperados.Any(esperado =>
                    !conceptosActuales.Contains(esperado, StringComparer.OrdinalIgnoreCase));

                if (conceptosActuales.Length == 0 ||
                    (conceptosEsperados.Count > 1 && faltaAlgunConcepto))
                {
                    dto.Conceptos = string.Join(", ", conceptosEsperados);
                }
            }
        }

        private async Task ProcesarCuentasDocumentoAsync(
            CompromisoPagoDto dto,
            string tipoDocumento,
            Func<CuentaPorCobrar, Task>? accionPorCuenta = null)
        {
            var cxcIds = ObtenerCxcIds(dto);
            foreach (var id in cxcIds)
            {
                var cxc = await _context.CuentasPorCobrar.FindAsync(id);
                if (cxc != null)
                {
                    if (accionPorCuenta != null)
                    {
                        await accionPorCuenta(cxc);
                    }

                    var log = new DocumentLog(
                        tipoDocumento,
                        cxc.Id.ToString(),
                        "Generación",
                        _currentUserService.UserId,
                        _currentUserService.UserName,
                        $"{tipoDocumento} para {dto.NombrePaciente}");

                    _context.DocumentLogs.Add(log);
                }
            }

            if (cxcIds.Count > 0)
            {
                await _context.SaveChangesAsync(default);
            }
        }

        [HttpPost("compromiso-pago")]
        public async Task<IActionResult> GenerarCompromisoPago([FromBody] CompromisoPagoDto dto)
        {
            if (dto == null)
            {
                return BadRequest(new { Message = "Los datos del compromiso de pago no pueden ser nulos." });
            }

            // Normalización defensiva para garantizar completitud del documento
            dto.NombrePaciente = !string.IsNullOrWhiteSpace(dto.NombrePaciente) ? dto.NombrePaciente : "Paciente";
            dto.CedulaPaciente = !string.IsNullOrWhiteSpace(dto.CedulaPaciente) ? dto.CedulaPaciente : "N/A";
            dto.NombreResponsable = !string.IsNullOrWhiteSpace(dto.NombreResponsable) ? dto.NombreResponsable : dto.NombrePaciente;
            dto.CedulaResponsable = !string.IsNullOrWhiteSpace(dto.CedulaResponsable) ? dto.CedulaResponsable : dto.CedulaPaciente;
            dto.TelefonoPaciente = TelefonoVenezolanoHelper.Formatear(dto.TelefonoPaciente);
            dto.TelefonoResponsable = !string.IsNullOrWhiteSpace(dto.TelefonoResponsable)
                ? TelefonoVenezolanoHelper.Formatear(dto.TelefonoResponsable)
                : dto.TelefonoPaciente;
            if (!string.IsNullOrWhiteSpace(dto.TelefonoFiador))
            {
                dto.TelefonoFiador = TelefonoVenezolanoHelper.Formatear(dto.TelefonoFiador);
            }
            dto.DireccionResponsable = !string.IsNullOrWhiteSpace(dto.DireccionResponsable) ? dto.DireccionResponsable : (dto.DireccionPaciente ?? "No especificada");
            dto.RelacionResponsable = !string.IsNullOrWhiteSpace(dto.RelacionResponsable) ? dto.RelacionResponsable : "Titular";
            dto.Conceptos = !string.IsNullOrWhiteSpace(dto.Conceptos) ? dto.Conceptos : "Servicios Clínicos y Hospitalarios";

            int? requestedDias = dto.DiasLiquidar > 0 ? dto.DiasLiquidar : null;
            int? requestedCuotas = dto.Cuotas > 0 ? dto.Cuotas : null;
            DateTime? requestedFechaCompromiso = dto.FechaCompromiso != default ? dto.FechaCompromiso : null;
            DateTime? requestedFechaVencimiento = dto.FechaVencimiento != default ? dto.FechaVencimiento : null;

            var config = await _context.ConfiguracionGeneral.FirstOrDefaultAsync();
            var logoBase64 = config?.LogoBase64;

            await ProcesarCuentasDocumentoAsync(dto, "Compromiso de Pago", async cxc =>
            {
                cxc.RegistrarCondicionesCompromiso(
                    requestedDias ?? cxc.DiasLiquidar,
                    requestedCuotas ?? cxc.Cuotas,
                    requestedFechaCompromiso ?? cxc.FechaCompromiso,
                    requestedFechaVencimiento ?? cxc.FechaVencimiento,
                    dto.InformacionAdicional ?? cxc.InformacionAdicional,
                    dto.QuienAutorizo,
                    dto.DoctorProcedimiento);

                dto.DiasLiquidar = cxc.DiasLiquidar ?? dto.DiasLiquidar;
                dto.Cuotas = cxc.Cuotas ?? dto.Cuotas;
                dto.FechaCompromiso = cxc.FechaCompromiso ?? dto.FechaCompromiso;
                dto.FechaVencimiento = cxc.FechaVencimiento ?? dto.FechaVencimiento;
                dto.InformacionAdicional = cxc.InformacionAdicional ?? dto.InformacionAdicional;
                dto.QuienAutorizo = !string.IsNullOrWhiteSpace(dto.QuienAutorizo) ? dto.QuienAutorizo : cxc.QuienAutorizo;
                dto.DoctorProcedimiento = !string.IsNullOrWhiteSpace(dto.DoctorProcedimiento) ? dto.DoctorProcedimiento : cxc.DoctorProcedimiento;

                if (dto.AnexarGarantia)
                {
                    cxc.MarcarGarantiaGenerada();
                }
                await PersistirGarantiasItemsAsync(cxc.Id, dto.GarantiasItems);
            });

            await SincronizarMontosRealesDesdeCuentasAsync(dto);

            dto.DiasLiquidar = dto.DiasLiquidar > 0 ? dto.DiasLiquidar : 21;
            dto.Cuotas = dto.Cuotas > 0 ? dto.Cuotas : 1;
            if (dto.FechaCompromiso == default) dto.FechaCompromiso = VenezuelaTimeHelper.Today();
            if (dto.FechaVencimiento == default || requestedDias.HasValue)
            {
                dto.FechaVencimiento = VenezuelaTimeHelper.ToVenezuelaTime(dto.FechaCompromiso).Date.AddDays(dto.DiasLiquidar);
            }

            // [V12.8] Si hay ítems, calcular MontoGarantia agregado para el PDF
            SincronizarMontoGarantiaDesdeItems(dto);

            CompromisoPagoMontosHelper.NormalizarMontos(dto);
            var pdfBytes = _pdfService.GenerarCompromisoPagoPdf(dto, logoBase64);
            return File(pdfBytes, "application/pdf", $"Compromiso_Pago_{dto.CedulaResponsable}.pdf");
        }

        [HttpPost("conformidad-servicios")]
        public async Task<IActionResult> GenerarConformidadServicios([FromBody] CompromisoPagoDto dto)
        {
            dto.TelefonoPaciente = TelefonoVenezolanoHelper.Formatear(dto.TelefonoPaciente);
            dto.TelefonoResponsable = !string.IsNullOrWhiteSpace(dto.TelefonoResponsable)
                ? TelefonoVenezolanoHelper.Formatear(dto.TelefonoResponsable)
                : dto.TelefonoPaciente;
            if (!string.IsNullOrWhiteSpace(dto.TelefonoFiador))
            {
                dto.TelefonoFiador = TelefonoVenezolanoHelper.Formatear(dto.TelefonoFiador);
            }

            var config = await _context.ConfiguracionGeneral.FirstOrDefaultAsync();
            var logoBase64 = config?.LogoBase64;

            await ProcesarCuentasDocumentoAsync(dto, "Conformidad de Servicios", async cxc =>
            {
                cxc.MarcarCompromisoGenerado();
                var recibo = await _context.RecibosFactura
                    .FirstOrDefaultAsync(r => r.CuentaServicioId == cxc.CuentaServicioId);
                if (recibo != null && string.IsNullOrEmpty(dto.NroFactura))
                {
                    dto.NroFactura = recibo.NumeroRecibo;
                }
            });

            var pdfBytes = _pdfService.GenerarConformidadServiciosPdf(dto, logoBase64);
            return File(pdfBytes, "application/pdf", $"Conformidad_{dto.CedulaPaciente}.pdf");
        }

        [HttpPost("garantia-pago")]
        public async Task<IActionResult> GenerarGarantia([FromBody] CompromisoPagoDto dto)
        {
            dto.TelefonoPaciente = TelefonoVenezolanoHelper.Formatear(dto.TelefonoPaciente);
            dto.TelefonoResponsable = !string.IsNullOrWhiteSpace(dto.TelefonoResponsable)
                ? TelefonoVenezolanoHelper.Formatear(dto.TelefonoResponsable)
                : dto.TelefonoPaciente;
            if (!string.IsNullOrWhiteSpace(dto.TelefonoFiador))
            {
                dto.TelefonoFiador = TelefonoVenezolanoHelper.Formatear(dto.TelefonoFiador);
            }

            int? requestedDias = dto.DiasLiquidar > 0 ? dto.DiasLiquidar : null;
            int? requestedCuotas = dto.Cuotas > 0 ? dto.Cuotas : null;
            DateTime? requestedFechaCompromiso = dto.FechaCompromiso != default ? dto.FechaCompromiso : null;
            DateTime? requestedFechaVencimiento = dto.FechaVencimiento != default ? dto.FechaVencimiento : null;

            var config = await _context.ConfiguracionGeneral.FirstOrDefaultAsync();
            var logoBase64 = config?.LogoBase64;

            await ProcesarCuentasDocumentoAsync(dto, "Garantía de Pago", async cxc =>
            {
                cxc.MarcarGarantiaGenerada();

                if (requestedDias.HasValue || dto.InformacionAdicional != null || !string.IsNullOrWhiteSpace(dto.QuienAutorizo) || !string.IsNullOrWhiteSpace(dto.DoctorProcedimiento))
                {
                    cxc.ActualizarMetadataDocumentos(
                        !string.IsNullOrWhiteSpace(dto.QuienAutorizo) ? dto.QuienAutorizo : cxc.QuienAutorizo,
                        !string.IsNullOrWhiteSpace(dto.DoctorProcedimiento) ? dto.DoctorProcedimiento : cxc.DoctorProcedimiento,
                        dto.InformacionAdicional ?? cxc.InformacionAdicional,
                        requestedDias ?? cxc.DiasLiquidar,
                        requestedCuotas ?? cxc.Cuotas,
                        requestedFechaCompromiso ?? cxc.FechaCompromiso,
                        requestedFechaVencimiento ?? cxc.FechaVencimiento);
                }

                dto.DiasLiquidar = cxc.DiasLiquidar ?? dto.DiasLiquidar;
                dto.Cuotas = cxc.Cuotas ?? dto.Cuotas;
                dto.FechaCompromiso = cxc.FechaCompromiso ?? dto.FechaCompromiso;
                dto.FechaVencimiento = cxc.FechaVencimiento ?? dto.FechaVencimiento;
                dto.InformacionAdicional ??= cxc.InformacionAdicional;

                await PersistirGarantiasItemsAsync(cxc.Id, dto.GarantiasItems);
            });

            dto.DiasLiquidar = dto.DiasLiquidar > 0 ? dto.DiasLiquidar : 21;
            dto.Cuotas = dto.Cuotas > 0 ? dto.Cuotas : 1;
            if (dto.FechaCompromiso == default) dto.FechaCompromiso = VenezuelaTimeHelper.Today();
            if (dto.FechaVencimiento == default || requestedDias.HasValue)
            {
                dto.FechaVencimiento = VenezuelaTimeHelper.ToVenezuelaTime(dto.FechaCompromiso).Date.AddDays(dto.DiasLiquidar);
            }

            await SincronizarMontosRealesDesdeCuentasAsync(dto);

            // [V12.8] Sincronizar monto total desde ítems
            SincronizarMontoGarantiaDesdeItems(dto);

            CompromisoPagoMontosHelper.NormalizarMontos(dto);
            var pdfBytes = _pdfService.GenerarGarantiaPdf(dto, logoBase64);
            return File(pdfBytes, "application/pdf", $"Garantia_{dto.CedulaResponsable}.pdf");
        }

        /// <summary>
        /// [V12.8] Obtener ítems de garantía guardados para una CuentaPorCobrar (para reimpresión fiel).
        /// </summary>
        [HttpGet("garantias-items/{cuentaPorCobrarId}")]
        public async Task<IActionResult> GetGarantiasItems(Guid cuentaPorCobrarId)
        {
            var items = await _context.GarantiasItems
                .AsNoTracking()
                .Where(g => g.CuentaPorCobrarId == cuentaPorCobrarId)
                .OrderBy(g => g.FechaRegistro)
                .Select(g => new GarantiaItemDto
                {
                    Descripcion = g.Descripcion,
                    ValorEstimado = g.ValorEstimado
                })
                .ToListAsync();

            return Ok(items);
        }

        [HttpPost("garantias-items/{cuentaPorCobrarId}")]
        public async Task<IActionResult> GuardarGarantiasItems(Guid cuentaPorCobrarId, [FromBody] List<GarantiaItemDto> items)
        {
            var cxc = await _context.CuentasPorCobrar.FindAsync(cuentaPorCobrarId);
            if (cxc != null)
            {
                cxc.MarcarGarantiaGenerada();
                await PersistirGarantiasItemsAsync(cuentaPorCobrarId, items);

                var log = new DocumentLog(
                    "Garantía de Pago (Guardar)", 
                    cuentaPorCobrarId.ToString(), 
                    "Actualización", 
                    _currentUserService.UserId, 
                    _currentUserService.UserName,
                    $"Guardada lista de garantías para CuentaPorCobrar {cuentaPorCobrarId}");
                
                _context.DocumentLogs.Add(log);
                await _context.SaveChangesAsync(default);

                return Ok(new { Message = "Garantías guardadas exitosamente." });
            }
            return NotFound(new { Error = "Cuenta por cobrar no encontrada." });
        }


        [HttpGet("ingresados")]
        public async Task<IActionResult> GetPacientesIngresados(
            [FromQuery] DateTime? desde, 
            [FromQuery] DateTime? hasta, 
            [FromQuery] string? nombre,
            [FromQuery] string? estado)
        {
            var query = _context.CuentasPorCobrar
                .Include(c => c.Cuenta.Paciente)
                .Include(c => c.Cuenta.Detalles)
                .Where(c => c.GarantiaGenerada);

            if (desde.HasValue)
            {
                var desdeDate = desde.Value.Date;
                query = query.Where(c => c.FechaCreacion >= desdeDate);
            }
            
            if (hasta.HasValue)
            {
                var hastaDate = hasta.Value.Date.AddDays(1).AddTicks(-1);
                query = query.Where(c => c.FechaCreacion <= hastaDate);
            }

            if (!string.IsNullOrEmpty(nombre))
            {
                var upperNombre = nombre.ToUpper();
                query = query.Where(c => c.Cuenta.Paciente.NombreCorto.ToUpper().Contains(upperNombre) || 
                                         c.Cuenta.Paciente.CedulaPasaporte.ToUpper().Contains(upperNombre));
            }

            if (!string.IsNullOrEmpty(estado) && !estado.Equals("Todos", StringComparison.OrdinalIgnoreCase))
            {
                if (estado.Equals("CuentasPorCobrar", StringComparison.OrdinalIgnoreCase) || estado.Equals("Cuentas por Cobrar", StringComparison.OrdinalIgnoreCase))
                {
                    query = query.Where(c => c.Estado != EstadoConstants.Cobrada && c.Estado != EstadoConstants.Pagada);
                }
                else if (estado.Equals("Pagada", StringComparison.OrdinalIgnoreCase))
                {
                    query = query.Where(c => c.Estado == EstadoConstants.Cobrada || c.Estado == EstadoConstants.Pagada);
                }
            }

            var cuentasData = await query
                .OrderByDescending(c => c.FechaCreacion)
                .Select(c => new
                {
                    c.Id,
                    c.FechaCreacion,
                    PacienteNombre = c.Cuenta.Paciente.NombreCompleto,
                    PacienteCedula = c.Cuenta.Paciente.CedulaPasaporte,
                    PacienteId = c.Cuenta.Paciente.Id,
                    c.MontoTotalBase,
                    c.MontoPagadoBase,
                    SaldoPendienteBase = c.MontoTotalBase > c.MontoPagadoBase
                        ? c.MontoTotalBase - c.MontoPagadoBase
                        : 0m,
                    SeguroNombre = "Convenio #" + c.Cuenta.ConvenioId,
                    c.CompromisoGenerado,
                    c.GarantiaGenerada,
                    c.Estado,
                    c.DiasLiquidar,
                    c.Cuotas,
                    c.FechaCompromiso,
                    c.FechaVencimiento,
                    c.InformacionAdicional,
                    ConceptosList = c.Cuenta.Detalles.Select(d => d.Descripcion).ToList(),
                    GarantiaItemsList = c.GarantiasItems.Select(gi => gi.Descripcion).ToList()
                })
                .ToListAsync();

            var cuentas = cuentasData.Select(c =>
            {
                var diasVencidos = CuentaPorCobrar.CalcularDiasVencidos(
                    c.FechaVencimiento,
                    c.MontoTotalBase - c.MontoPagadoBase,
                    c.Estado);

                bool esMoroso = (diasVencidos ?? 0) > 0 ||
                                (!c.FechaVencimiento.HasValue && c.FechaCreacion < DateTime.UtcNow.AddDays(-30) && c.Estado != EstadoConstants.Cobrada);

                return new
                {
                    c.Id,
                    c.FechaCreacion,
                    c.PacienteNombre,
                    c.PacienteCedula,
                    c.PacienteId,
                    c.MontoTotalBase,
                    c.MontoPagadoBase,
                    c.SaldoPendienteBase,
                    c.SeguroNombre,
                    c.CompromisoGenerado,
                    c.GarantiaGenerada,
                    c.Estado,
                    c.DiasLiquidar,
                    c.Cuotas,
                    c.FechaCompromiso,
                    c.FechaVencimiento,
                    DiasVencidos = diasVencidos,
                    c.InformacionAdicional,
                    EsMoroso = esMoroso,
                    Conceptos = string.Join(", ", c.ConceptosList),
                    GarantiaDescripcion = string.Join(", ", c.GarantiaItemsList)
                };
            }).ToList();

            return Ok(cuentas);
        }

        [HttpGet("consolidado-gerencia")]
        public async Task<ActionResult<List<ConsolidadoGerenciaDto>>> GetConsolidadoGerencia()
        {
            var hoy = DateTime.UtcNow;
            var haceUnMes = hoy.AddDays(-30);

            var consolidado = await _context.CuentasPorCobrar
                .AsNoTracking()
                .GroupBy(c => new { c.Cuenta.ConvenioId, c.Cuenta.Convenio.Nombre })
                .Select(g => new ConsolidadoGerenciaDto
                {
                    Nombre = g.Key.Nombre ?? "Convenio #" + g.Key.ConvenioId,
                    Pacientes = g.Count(),
                    Monto = g.Sum(c => c.MontoTotalBase - c.MontoPagadoBase),
                    Criticos = g.Count(c => c.FechaCreacion < haceUnMes && c.Estado != EstadoConstants.Cobrada)
                })
                .ToListAsync();

            return Ok(consolidado);
        }

        #region [V12.8] Helpers de Garantía Prendaria

        /// <summary>
        /// Persiste los ítems de garantía en la base de datos, reemplazando los existentes (idempotente para reimpresión).
        /// </summary>
        private async Task PersistirGarantiasItemsAsync(Guid cuentaPorCobrarId, List<GarantiaItemDto> items)
        {
            if (items == null || items.Count == 0) return;

            // Eliminar ítems previos para esta CxC (soporte de reimpresión/actualización)
            var existentes = await _context.GarantiasItems
                .Where(g => g.CuentaPorCobrarId == cuentaPorCobrarId)
                .ToListAsync();

            if (existentes.Any())
            {
                _context.GarantiasItems.RemoveRange(existentes);
            }

            // Crear nuevos ítems
            foreach (var item in items)
            {
                var entity = new GarantiaItem(cuentaPorCobrarId, item.Descripcion, item.ValorEstimado);
                _context.GarantiasItems.Add(entity);
            }
        }

        /// <summary>
        /// Si hay ítems individuales, calcula MontoGarantia y DescripcionGarantia agregados para retrocompatibilidad del PDF.
        /// </summary>
        private static void SincronizarMontoGarantiaDesdeItems(CompromisoPagoDto dto)
        {
            if (dto.GarantiasItems != null && dto.GarantiasItems.Count > 0)
            {
                dto.MontoGarantia = dto.GarantiasItems.Sum(i => i.ValorEstimado);
                dto.DescripcionGarantia = string.Join(", ", dto.GarantiasItems.Select(i => i.Descripcion));
            }
        }

        #endregion
    }
}
