using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admin;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public enum ReportType
    {
        Appointments,
        Diagnostics,
        Billing,
        Honorariums,
        Patients,
        Guarantees
    }

    public class ExportGenericListQuery : IRequest<byte[]>
    {
        public ReportType Type { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public TimeSpan? StartTime { get; set; }
        public TimeSpan? EndTime { get; set; }
        public Guid? MedicoId { get; set; }
        public string? FilterType { get; set; }
        public bool IsAuditMode { get; set; }
    }

    public class ExportGenericListQueryHandler : IRequestHandler<ExportGenericListQuery, byte[]>
    {
        private const string ColumnaPaciente = "PACIENTE";
        private readonly IApplicationDbContext _context;
        private readonly IExcelService _excelService;
        private readonly IIdentityService? _identityService;

        public ExportGenericListQueryHandler(
            IApplicationDbContext context,
            IExcelService excelService,
            IIdentityService? identityService = null)
        {
            _context = context;
            _excelService = excelService;
            _identityService = identityService;
        }

        public async Task<byte[]> Handle(ExportGenericListQuery request, CancellationToken cancellationToken)
        {
            DataTable dt = new DataTable();
            string sheetName = "Reporte";

            switch (request.Type)
            {
                case ReportType.Appointments:
                    dt = await GetAppointmentsReport(request, cancellationToken);
                    sheetName = "Control de Citas";
                    break;
                case ReportType.Diagnostics:
                    dt = await GetDiagnosticsReport(request, cancellationToken);
                    sheetName = "Ordenes de Estudios";
                    break;
                case ReportType.Billing:
                    dt = await GetBillingReport(request, cancellationToken);
                    sheetName = "Reporte de Ventas";
                    break;
                case ReportType.Honorariums:
                    dt = await GetHonorariumsReport(request, cancellationToken);
                    sheetName = "Calculo Honorarios";
                    break;
                case ReportType.Patients:
                    dt = await GetPatientsReport(cancellationToken);
                    sheetName = "Expedientes Pacientes";
                    break;
                case ReportType.Guarantees:
                    dt = await GetGuaranteesReport(request, cancellationToken);
                    sheetName = "Reporte Garantias";
                    break;
            }

            return _excelService.GenerateExcel(dt, sheetName);
        }

        private async Task<DataTable> GetAppointmentsReport(ExportGenericListQuery req, CancellationToken ct)
        {
            var date = req.StartDate?.Date ?? DateTime.Today;
            var handler = new GetControlCitasQueryHandler(_context);
            var list = await handler.Handle(new GetControlCitasQuery { Date = date }, ct);

            DataTable dt = new DataTable();
            dt.Columns.Add("TURNO", typeof(int));
            dt.Columns.Add("HORA", typeof(string));
            dt.Columns.Add(ColumnaPaciente, typeof(string));
            dt.Columns.Add("CEDULA", typeof(string));
            dt.Columns.Add("TELEFONO", typeof(string));
            dt.Columns.Add("MEDICO", typeof(string));
            dt.Columns.Add("ESPECIALIDAD", typeof(string));
            dt.Columns.Add("CONVENIO / PAGO", typeof(string));
            dt.Columns.Add("MONTO CONSULTA USD", typeof(decimal));
            dt.Columns.Add("HONORARIO USD", typeof(decimal));
            dt.Columns.Add("ESTADO", typeof(string));

            if (req.IsAuditMode)
            {
                dt.Columns.Add("OBSERVACIONES", typeof(string));
            }

            foreach (var c in list)
            {
                if (req.IsAuditMode)
                {
                    dt.Rows.Add(
                        c.Turno,
                        c.Hora.ToString("HH:mm"),
                        c.PacienteNombre,
                        c.PacienteCedula,
                        c.PacienteTelefono,
                        c.Medico,
                        c.Especialidad,
                        c.FormaPago,
                        c.MontoUSD,
                        c.MontoHonorario,
                        c.Estado,
                        c.Observaciones);
                }
                else
                {
                    dt.Rows.Add(
                        c.Turno,
                        c.Hora.ToString("HH:mm"),
                        c.PacienteNombre,
                        c.PacienteCedula,
                        c.PacienteTelefono,
                        c.Medico,
                        c.Especialidad,
                        c.FormaPago,
                        c.MontoUSD,
                        c.MontoHonorario,
                        c.Estado);
                }
            }
            return dt;
        }

        private async Task<DataTable> GetDiagnosticsReport(ExportGenericListQuery req, CancellationToken ct)
        {
            var query = from d in _context.DetallesServicioCuenta.AsNoTracking()
                        join c in _context.CuentasServicios.AsNoTracking() on d.CuentaServicioId equals c.Id
                        join p in _context.PacientesAdmision.AsNoTracking() on c.PacienteId equals p.Id
                        where c.EstadoId != EstadoCuentaConstants.AnuladaId
                        select new
                        {
                            d.FechaCarga,
                            d.TipoServicioId,
                            PacienteNombre = p.NombreCorto,
                            PacienteCedula = p.CedulaPasaporte,
                            d.Descripcion,
                            d.Cantidad,
                            d.Precio,
                            d.Honorario,
                            d.IncluidoEnTarifaBase,
                            d.Realizado,
                            d.FechaRealizacion,
                            d.MedicoResponsableId,
                            d.UsuarioTecnicoId,
                            d.UsuarioCargaId
                        };

            if (req.StartDate.HasValue)
            {
                var start = req.StartDate.Value.Date;
                query = query.Where(x => x.FechaCarga >= start);
            }

            if (req.EndDate.HasValue)
            {
                var endExclusive = req.EndDate.Value.Date.AddDays(1);
                query = query.Where(x => x.FechaCarga < endExclusive);
            }

            if (string.Equals(req.FilterType, "RX", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.TipoServicioId == TipoServicioConstants.RX);
            }
            else if (string.Equals(req.FilterType, "TOMO", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.TipoServicioId == TipoServicioConstants.Tomo);
            }
            else
            {
                query = query.Where(x => x.TipoServicioId == TipoServicioConstants.RX || x.TipoServicioId == TipoServicioConstants.Tomo);
            }

            var list = await query.OrderByDescending(x => x.FechaCarga).ToListAsync(ct);

            var medicoIds = list
                .Where(x => x.MedicoResponsableId.HasValue)
                .Select(x => x.MedicoResponsableId!.Value)
                .Distinct()
                .ToList();

            var medicosMap = medicoIds.Count > 0 && _context.Medicos != null
                ? await _context.Medicos
                    .AsNoTracking()
                    .Where(m => medicoIds.Contains(m.Id))
                    .ToDictionaryAsync(m => m.Id, m => m.Nombre, ct)
                : new Dictionary<Guid, string>();

            var userMap = req.IsAuditMode && _identityService != null
                ? (await _identityService.GetUsersAsync())
                    .ToDictionary(u => u.Id, u => !string.IsNullOrWhiteSpace(u.FullName) ? u.FullName : u.Username)
                : new Dictionary<Guid, string>();

            DataTable dt = new DataTable();
            dt.Columns.Add("FECHA", typeof(DateTime));
            dt.Columns.Add("TIPO", typeof(string));
            dt.Columns.Add(ColumnaPaciente, typeof(string));
            dt.Columns.Add("CEDULA", typeof(string));
            dt.Columns.Add("ESTUDIO", typeof(string));
            dt.Columns.Add("MEDICO / INTERPRETE", typeof(string));
            dt.Columns.Add("CANTIDAD", typeof(decimal));
            dt.Columns.Add("PRECIO USD", typeof(decimal));
            dt.Columns.Add("HONORARIO USD", typeof(decimal));
            dt.Columns.Add("ESTADO", typeof(string));

            if (req.IsAuditMode)
            {
                dt.Columns.Add("TECNICO", typeof(string));
                dt.Columns.Add("FECHA VALIDACION", typeof(DateTime));
                dt.Columns.Add("USUARIO CARGA", typeof(string));
            }

            decimal totalPrecio = 0m;
            decimal totalHonorarios = 0m;

            foreach (var item in list)
            {
                var fechaLocal = VenezuelaTimeHelper.ToVenezuelaTime(item.FechaCarga);
                var tipoTexto = item.TipoServicioId == TipoServicioConstants.Tomo ? "Tomografía" : "Rayos X";
                var medicoNombre = item.MedicoResponsableId.HasValue && medicosMap.TryGetValue(item.MedicoResponsableId.Value, out var nomMed)
                    ? nomMed
                    : "Sin Asignar";
                var precioNeto = item.IncluidoEnTarifaBase ? 0m : item.Precio * item.Cantidad;
                var honorarioNeto = item.Honorario * item.Cantidad;
                var estadoTexto = item.Realizado ? "PROCESADO" : "PENDIENTE";

                totalPrecio += precioNeto;
                totalHonorarios += honorarioNeto;

                if (req.IsAuditMode)
                {
                    var tecnicoNombre = item.UsuarioTecnicoId.HasValue && userMap.TryGetValue(item.UsuarioTecnicoId.Value, out var nomTec)
                        ? nomTec
                        : "N/A";
                    object fechaValidacion = item.FechaRealizacion.HasValue
                        ? VenezuelaTimeHelper.ToVenezuelaTime(item.FechaRealizacion.Value)
                        : DBNull.Value;
                    var usuarioCargaNombre = item.UsuarioCargaId.HasValue && userMap.TryGetValue(item.UsuarioCargaId.Value, out var nomCarga)
                        ? nomCarga
                        : "SISTEMA";

                    dt.Rows.Add(
                        fechaLocal,
                        tipoTexto,
                        item.PacienteNombre,
                        item.PacienteCedula,
                        item.Descripcion,
                        medicoNombre,
                        item.Cantidad,
                        precioNeto,
                        honorarioNeto,
                        estadoTexto,
                        tecnicoNombre,
                        fechaValidacion,
                        usuarioCargaNombre);
                }
                else
                {
                    dt.Rows.Add(
                        fechaLocal,
                        tipoTexto,
                        item.PacienteNombre,
                        item.PacienteCedula,
                        item.Descripcion,
                        medicoNombre,
                        item.Cantidad,
                        precioNeto,
                        honorarioNeto,
                        estadoTexto);
                }
            }

            if (list.Count > 0)
            {
                if (req.IsAuditMode)
                {
                    dt.Rows.Add(
                        DBNull.Value,
                        string.Empty,
                        "TOTAL ESTUDIOS",
                        string.Empty,
                        $"{list.Count} estudios",
                        string.Empty,
                        DBNull.Value,
                        totalPrecio,
                        totalHonorarios,
                        string.Empty,
                        string.Empty,
                        DBNull.Value,
                        string.Empty);
                }
                else
                {
                    dt.Rows.Add(
                        DBNull.Value,
                        string.Empty,
                        "TOTAL ESTUDIOS",
                        string.Empty,
                        $"{list.Count} estudios",
                        string.Empty,
                        DBNull.Value,
                        totalPrecio,
                        totalHonorarios,
                        string.Empty);
                }
            }

            return dt;
        }

        private async Task<DataTable> GetBillingReport(ExportGenericListQuery req, CancellationToken ct)
        {
            var start = req.StartDate?.Date ?? DateTime.Today;

            var query = from d in _context.DetallesServicioCuenta.AsNoTracking()
                        join c in _context.CuentasServicios.AsNoTracking() on d.CuentaServicioId equals c.Id
                        join p in _context.PacientesAdmision.AsNoTracking() on c.PacienteId equals p.Id
                        join conv in _context.SegurosConvenios.AsNoTracking() on c.ConvenioId equals (int?)conv.Id into convJoin
                        from conv in convJoin.DefaultIfEmpty()
                        where d.FechaCarga >= start
                           && c.EstadoId != EstadoCuentaConstants.AnuladaId
                        select new
                        {
                            d.FechaCarga,
                            PacienteNombre = p.NombreCorto,
                            PacienteCedula = p.CedulaPasaporte,
                            c.ConvenioId,
                            c.TipoIngresoId,
                            ConvenioNombre = conv != null ? conv.Nombre : EstadoConstants.Particular,
                            d.Descripcion,
                            d.Cantidad,
                            d.Precio,
                            d.IncluidoEnTarifaBase,
                            c.EstadoId,
                            d.UsuarioCargaId
                        };

            if (req.EndDate.HasValue)
            {
                var endExclusive = req.EndDate.Value.Date.AddDays(1);
                query = query.Where(x => x.FechaCarga < endExclusive);
            }

            if (string.Equals(req.FilterType, "convenio", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.ConvenioId != null);
            }
            else if (string.Equals(req.FilterType, "particular", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.ConvenioId == null);
            }

            var list = await query.OrderByDescending(x => x.FechaCarga).ToListAsync(ct);

            var userMap = req.IsAuditMode && _identityService != null
                ? (await _identityService.GetUsersAsync())
                    .ToDictionary(u => u.Id, u => !string.IsNullOrWhiteSpace(u.FullName) ? u.FullName : u.Username)
                : new Dictionary<Guid, string>();

            DataTable dt = new DataTable();
            dt.Columns.Add("FECHA", typeof(DateTime));
            dt.Columns.Add(ColumnaPaciente, typeof(string));
            dt.Columns.Add("CEDULA", typeof(string));
            dt.Columns.Add("TIPO CARTERA", typeof(string));
            dt.Columns.Add("CONVENIO", typeof(string));
            dt.Columns.Add("TIPO INGRESO", typeof(string));
            dt.Columns.Add("SERVICIO", typeof(string));
            dt.Columns.Add("CANTIDAD", typeof(decimal));
            dt.Columns.Add("PRECIO UNIT USD", typeof(decimal));
            dt.Columns.Add("TOTAL USD", typeof(decimal));
            dt.Columns.Add("ESTADO", typeof(string));

            if (req.IsAuditMode)
            {
                dt.Columns.Add("USUARIO CARGA", typeof(string));
            }

            decimal totalVentas = 0m;
            foreach (var item in list)
            {
                var subtotal = item.IncluidoEnTarifaBase ? 0m : item.Precio * item.Cantidad;
                totalVentas += subtotal;
                var fechaLocal = VenezuelaTimeHelper.ToVenezuelaTime(item.FechaCarga);
                var tipoCartera = item.ConvenioId.HasValue ? "Seguro" : "Particular";
                var tipoIngresoTexto = TipoIngresoConstants.ToLegacyString(item.TipoIngresoId);
                var estadoTexto = EstadoCuentaConstants.ToLegacyString(item.EstadoId);

                if (req.IsAuditMode)
                {
                    var usuarioTexto = item.UsuarioCargaId.HasValue && userMap.TryGetValue(item.UsuarioCargaId.Value, out var nombreUsuario)
                        ? nombreUsuario
                        : "SISTEMA";
                    dt.Rows.Add(fechaLocal, item.PacienteNombre, item.PacienteCedula, tipoCartera, item.ConvenioNombre,
                        tipoIngresoTexto, item.Descripcion, item.Cantidad, item.Precio, subtotal, estadoTexto, usuarioTexto);
                }
                else
                {
                    dt.Rows.Add(fechaLocal, item.PacienteNombre, item.PacienteCedula, tipoCartera, item.ConvenioNombre,
                        tipoIngresoTexto, item.Descripcion, item.Cantidad, item.Precio, subtotal, estadoTexto);
                }
            }

            if (list.Count > 0)
            {
                if (req.IsAuditMode)
                {
                    dt.Rows.Add(DBNull.Value, "TOTAL VENTAS", string.Empty, string.Empty, string.Empty,
                        string.Empty, $"{list.Count} renglones", DBNull.Value, DBNull.Value, totalVentas, string.Empty, string.Empty);
                }
                else
                {
                    dt.Rows.Add(DBNull.Value, "TOTAL VENTAS", string.Empty, string.Empty, string.Empty,
                        string.Empty, $"{list.Count} renglones", DBNull.Value, DBNull.Value, totalVentas, string.Empty);
                }
            }
            return dt;
        }

        private async Task<DataTable> GetGuaranteesReport(ExportGenericListQuery req, CancellationToken ct)
        {
            var baseQuery = from ar in _context.CuentasPorCobrar.AsNoTracking()
                            join p in _context.PacientesAdmision.AsNoTracking() on ar.PacienteId equals p.Id
                            join cta in _context.CuentasServicios.AsNoTracking() on ar.CuentaServicioId equals cta.Id
                            join conv in _context.SegurosConvenios.AsNoTracking() on cta.ConvenioId equals (int?)conv.Id into convJoin
                            from conv in convJoin.DefaultIfEmpty()
                            where cta.EstadoId != EstadoCuentaConstants.AnuladaId
                            select new
                            {
                                ar.Id,
                                ar.CuentaServicioId,
                                ar.FechaCreacion,
                                PacienteNombre = p.NombreCorto,
                                PacienteCedula = p.CedulaPasaporte,
                                PacienteTelefono = p.TelefonoContact,
                                Cartera = conv != null ? conv.Nombre : EstadoConstants.Particular,
                                ar.MontoTotalBase,
                                ar.MontoPagadoBase,
                                ar.GarantiaGenerada,
                                ar.Estado,
                                ar.FechaVencimiento,
                                ar.InformacionAdicional
                            };

            if (req.StartDate.HasValue)
            {
                var start = req.StartDate.Value.Date;
                baseQuery = baseQuery.Where(x => x.FechaCreacion >= start);
            }

            if (req.EndDate.HasValue)
            {
                var endExclusive = req.EndDate.Value.Date.AddDays(1);
                baseQuery = baseQuery.Where(x => x.FechaCreacion < endExclusive);
            }

            var cuentasAr = await baseQuery
                .OrderByDescending(x => x.FechaCreacion)
                .ToListAsync(ct);

            var arIds = cuentasAr.Select(x => x.Id).ToList();
            var cuentaIds = cuentasAr.Select(x => x.CuentaServicioId).Distinct().ToList();

            var itemsGarantia = arIds.Count > 0 && _context.GarantiasItems != null
                ? await _context.GarantiasItems
                    .AsNoTracking()
                    .Where(g => arIds.Contains(g.CuentaPorCobrarId))
                    .ToListAsync(ct)
                : new List<GarantiaItem>();

            var itemsPorAr = itemsGarantia
                .GroupBy(g => g.CuentaPorCobrarId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var responsablesPorCuenta = cuentaIds.Count > 0 && _context.ResponsablesIngreso != null
                ? (await _context.ResponsablesIngreso
                    .AsNoTracking()
                    .Where(r => cuentaIds.Contains(r.CuentaServicioId))
                    .ToListAsync(ct))
                    .GroupBy(r => r.CuentaServicioId)
                    .ToDictionary(g => g.Key, g => g.First())
                : new Dictionary<Guid, ResponsableIngreso>();

            DataTable dt = new DataTable();
            dt.Columns.Add("FECHA", typeof(DateTime));
            dt.Columns.Add(ColumnaPaciente, typeof(string));
            dt.Columns.Add("CEDULA", typeof(string));
            dt.Columns.Add("RESPONSABLE / GARANTE", typeof(string));
            dt.Columns.Add("TELEFONO GARANTE", typeof(string));
            dt.Columns.Add("CARTERA", typeof(string));
            dt.Columns.Add("MONTO CUENTA USD", typeof(decimal));
            dt.Columns.Add("SALDO PENDIENTE USD", typeof(decimal));
            dt.Columns.Add("BIENES EN GARANTIA", typeof(string));
            dt.Columns.Add("VALOR GARANTIA USD", typeof(decimal));
            dt.Columns.Add("ESTADO CUENTA", typeof(string));
            dt.Columns.Add("FECHA VENCIMIENTO", typeof(string));
            dt.Columns.Add("DIAS VENCIDOS", typeof(string));
            dt.Columns.Add("COMENTARIOS / CONDICIONES", typeof(string));

            decimal sumMontoCuenta = 0m;
            decimal sumSaldoPendiente = 0m;
            decimal sumValorGarantia = 0m;
            int totalFilas = 0;

            foreach (var row in cuentasAr)
            {
                itemsPorAr.TryGetValue(row.Id, out var items);
                if (!row.GarantiaGenerada && (items == null || items.Count == 0))
                {
                    continue;
                }

                responsablesPorCuenta.TryGetValue(row.CuentaServicioId, out var resp);
                var garanteNombre = !string.IsNullOrWhiteSpace(resp?.NombresApellidos) ? resp!.NombresApellidos : row.PacienteNombre;
                var garanteTel = !string.IsNullOrWhiteSpace(resp?.TelefonoPrincipal) ? resp!.TelefonoPrincipal : (row.PacienteTelefono ?? string.Empty);
                var bienesDesc = items != null && items.Count > 0
                    ? string.Join(", ", items.Select(i => $"{i.Descripcion} ($ {i.ValorEstimado:N2})"))
                    : "Garantía registrada sin detalle";
                var valorGarantia = items?.Sum(i => i.ValorEstimado) ?? 0m;
                var diffSaldo = row.MontoTotalBase - row.MontoPagadoBase;
                var saldoPendiente = diffSaldo <= 0.005m ? 0m : Math.Max(0m, diffSaldo);
                var fechaLocal = VenezuelaTimeHelper.ToVenezuelaTime(row.FechaCreacion);
                var diasVencidos = CuentaPorCobrar.CalcularDiasVencidos(row.FechaVencimiento, saldoPendiente, row.Estado);
                var fechaVencTexto = row.FechaVencimiento.HasValue && row.FechaVencimiento.Value != default
                    ? $"{VenezuelaTimeHelper.ToVenezuelaTime(row.FechaVencimiento.Value):dd/MM/yyyy}"
                    : "-";
                var diasVencTexto = diasVencidos.HasValue ? diasVencidos.Value.ToString() : "-";
                var comentariosTexto = !string.IsNullOrWhiteSpace(row.InformacionAdicional) ? row.InformacionAdicional : "-";

                sumMontoCuenta += row.MontoTotalBase;
                sumSaldoPendiente += saldoPendiente;
                sumValorGarantia += valorGarantia;
                totalFilas++;

                dt.Rows.Add(
                    fechaLocal,
                    row.PacienteNombre,
                    row.PacienteCedula,
                    garanteNombre,
                    garanteTel,
                    row.Cartera,
                    row.MontoTotalBase,
                    saldoPendiente,
                    bienesDesc,
                    valorGarantia,
                    row.Estado,
                    fechaVencTexto,
                    diasVencTexto,
                    comentariosTexto);
            }

            if (totalFilas > 0)
            {
                dt.Rows.Add(
                    DBNull.Value,
                    "TOTAL GARANTIAS",
                    string.Empty,
                    $"{totalFilas} registros",
                    string.Empty,
                    string.Empty,
                    sumMontoCuenta,
                    sumSaldoPendiente,
                    string.Empty,
                    sumValorGarantia,
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    string.Empty);
            }

            return dt;
        }

        private async Task<DataTable> GetHonorariumsReport(ExportGenericListQuery req, CancellationToken ct)
        {
            var start = req.StartDate?.Date ?? DateTime.Today;
            var end = req.EndDate?.Date ?? start;

            var summaryHandler = new GetDoctorHonorariumSummaryQueryHandler(_context);
            var summary = await summaryHandler.Handle(new GetDoctorHonorariumSummaryQuery
            {
                StartDate = start,
                EndDate = end,
                StartTime = req.StartTime,
                EndTime = req.EndTime,
                MedicoId = req.MedicoId
            }, ct);

            DataTable dt = new DataTable();

            if (req.MedicoId.HasValue)
            {
                dt.Columns.Add("MEDICO", typeof(string));
                dt.Columns.Add("FECHA", typeof(DateTime));
                dt.Columns.Add(ColumnaPaciente, typeof(string));
                dt.Columns.Add("CEDULA", typeof(string));
                dt.Columns.Add("SERVICIO", typeof(string));
                dt.Columns.Add("CATEGORIA", typeof(string));
                dt.Columns.Add("HONORARIO USD", typeof(decimal));

                var doc = summary.FirstOrDefault();
                if (doc != null)
                {
                    foreach (var d in doc.Detalles)
                    {
                        dt.Rows.Add(doc.MedicoNombre, d.Fecha, d.PacienteNombre, d.PacienteCedula, d.Descripcion, d.Categoria, d.MontoHonorario);
                    }
                    dt.Rows.Add("TOTAL INDIVIDUAL", DBNull.Value, string.Empty, string.Empty, $"{doc.CantidadServicios} servicios", string.Empty, doc.TotalHonorarios);
                }
                return dt;
            }

            dt.Columns.Add("MEDICO", typeof(string));
            dt.Columns.Add("ESPECIALIDAD", typeof(string));
            dt.Columns.Add("CANTIDAD SERVICIOS", typeof(int));
            dt.Columns.Add("DESGLOSE", typeof(string));
            dt.Columns.Add("TOTAL HONORARIOS USD", typeof(decimal));

            foreach (var s in summary)
            {
                var desgloseTexto = string.Join(" | ", s.Desglose.Select(d => $"{d.Categoria}: {d.Cantidad} ($ {d.Total:N2})"));
                dt.Rows.Add(s.MedicoNombre, s.Especialidad, s.CantidadServicios, desgloseTexto, s.TotalHonorarios);
            }

            if (summary.Count > 0)
            {
                dt.Rows.Add("TOTAL CONSOLIDADO", string.Empty, summary.Sum(x => x.CantidadServicios), string.Empty, summary.Sum(x => x.TotalHonorarios));
            }
            return dt;
        }

        private async Task<DataTable> GetPatientsReport(CancellationToken ct)
        {
            var list = await _context.PacientesAdmision.AsNoTracking().OrderBy(p => p.NombreCorto).ToListAsync(ct);
            
            DataTable dt = new DataTable();
            dt.Columns.Add(ColumnaPaciente, typeof(string));
            dt.Columns.Add("CEDULA/PASAPORTE", typeof(string));
            dt.Columns.Add("TELEFONO", typeof(string));
            
            foreach (var p in list)
            {
                dt.Rows.Add(p.NombreCorto, p.CedulaPasaporte, p.TelefonoContact);
            }
            return dt;
        }
    }
}
