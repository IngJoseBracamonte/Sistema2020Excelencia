using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using QuestPDF.Previewer;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;
using SistemaSatHospitalario.Core.Domain.Common;
using System;
using System.Linq;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SistemaSatHospitalario.Infrastructure.Services
{
    public class PdfGenerationService : IPdfService
    {
        private const string ClinicaNombre = "CENTRO DIAGNÓSTICO CLÍNICO LA EXCELENCIA, C.A.";
        private const string ClinicaRif = "RIF: J-41168255-1";
        private const string ClinicaDireccion = "Urb. José Antonio Páez, Casas 74 y 76, al lado de la Comandancia de la Policía, Barinas";

        public PdfGenerationService()
        {
            // QuestPDF License Requirement
            QuestPDF.Settings.License = LicenseType.Community;
        }

        private static byte[]? TryGetLogoBytes(string? logoBase64)
        {
            if (!string.IsNullOrWhiteSpace(logoBase64))
            {
                try
                {
                    var parts = logoBase64.Split(',');
                    var decoded = Convert.FromBase64String(parts[^1].Trim());
                    if (IsSupportedRasterImage(decoded))
                    {
                        return decoded;
                    }
                }
                catch (Exception)
                {
                    // Ignored: Invalid custom logo format falls back to embedded clinic logo
                }
            }

            var defaultLogo = DefaultClinicaLogo.Bytes;
            return defaultLogo.Length > 0 ? defaultLogo : null;
        }

        private static bool IsSupportedRasterImage(byte[]? bytes)
        {
            if (bytes == null || bytes.Length < 4) return false;

            // JPEG (FF D8 FF)
            if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return true;
            // PNG (89 50 4E 47)
            if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) return true;
            // GIF (GIF8)
            if (bytes.Length >= 6 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38) return true;
            // BMP (BM)
            if (bytes[0] == 0x42 && bytes[1] == 0x4D) return true;
            // WebP (RIFF....WEBP)
            if (bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
                && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50) return true;

            return false;
        }

        private static string ObtenerRolGarante(string? nombreFiador, bool esMismoPaciente, string? relacionResponsable)
        {
            if (!string.IsNullOrWhiteSpace(nombreFiador))
            {
                return " (Fiador)";
            }
            if (esMismoPaciente)
            {
                return " (Titular)";
            }
            return $" ({relacionResponsable})";
        }

        public IDocument ConstruirDocumentoRecibo(ReciboPdfDto data)
        {
            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(2, Unit.Centimetre);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(9).FontFamily(Fonts.Verdana));

                    page.Header().Row(row => ComponerEncabezadoRecibo(row, data));

                    page.Content().PaddingVertical(10).Column(column =>
                    {
                        ComponerSeccionPaciente(column, data);
                        ComponerTablaDetalles(column, data);
                    });

                    page.Footer().AlignCenter().Text(x =>
                    {
                        x.Span("Página ");
                        x.CurrentPageNumber();
                        x.Span(" de ");
                        x.TotalPages();
                    });
                });
            });
        }

        public byte[] GenerarReciboPdf(ReciboPdfDto data)
        {
            return ConstruirDocumentoRecibo(data).GeneratePdf();
        }

        public IEnumerable<byte[]> GenerarReciboImagenes(ReciboPdfDto data)
        {
            return ConstruirDocumentoRecibo(data).GenerateImages();
        }

        private static void ComponerEncabezadoRecibo(RowDescriptor row, ReciboPdfDto data)
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Text("COMPROBANTE DE FACTURACIÓN").FontSize(18).SemiBold().FontColor(Colors.Blue.Medium);
                col.Item().Text($"{data.NumeroComprobante ?? data.NumeroRecibo}").FontSize(13);
            });

            row.RelativeItem().AlignRight().Column(col =>
            {
                var fechaLocal = VenezuelaTimeHelper.ToVenezuelaTime(data.FechaEmision);
                col.Item().Text("SISTEMA SAT HOSPITALARIO").FontSize(11).SemiBold();
                col.Item().Text($"Fecha: {fechaLocal:dd/MM/yyyy HH:mm}").FontSize(8);
            });
        }

        private static void ComponerSeccionPaciente(ColumnDescriptor column, ReciboPdfDto data)
        {
            column.Item().PaddingBottom(5).BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text("DATOS DEL PACIENTE").FontSize(8).FontColor(Colors.Grey.Medium);
                    c.Item().Text(data.PacienteNombre).SemiBold().FontSize(9);
                    c.Item().Text($"C.I./Pasaporte: {data.PacienteCedula}").FontSize(8);
                });
                row.RelativeItem().AlignRight().Column(c =>
                {
                    c.Item().Text("TIPO DE INGRESO").FontSize(8).FontColor(Colors.Grey.Medium);
                    c.Item().Text(data.TipoIngreso).SemiBold().FontSize(9);
                });
            });
        }

        private static void ComponerTablaDetalles(ColumnDescriptor column, ReciboPdfDto data)
        {
            var tasa = data.TasaBcv > 0 ? data.TasaBcv : 1.0m;

            column.Item().PaddingTop(10).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(35);
                    columns.ConstantColumn(345);
                    columns.ConstantColumn(101);
                });

                table.Header(header =>
                {
                    header.Cell().Element(CellStyle).Text("CANT");
                    header.Cell().Element(CellStyle).Text("DESCRIPCIÓN");
                    header.Cell().Element(CellStyle).Text(t => { t.AlignRight(); t.Span("MONTO"); });

                    static IContainer CellStyle(IContainer container) => container
                        .DefaultTextStyle(x => x.SemiBold().FontSize(8.5f))
                        .PaddingVertical(4)
                        .BorderBottom(1)
                        .BorderColor(Colors.Black);
                });

                foreach (var item in data.Detalles)
                {
                    var cantidadStr = item.Cantidad % 1 == 0
                        ? item.Cantidad.ToString("0")
                        : item.Cantidad.ToString("0.##", CultureInfo.InvariantCulture);

                    var subtotalBs = item.Subtotal * tasa;
                    var precioUnitarioBs = item.PrecioUnitario * tasa;

                    var desc = item.Cantidad > 1
                        ? $"{item.Descripcion} ({cantidadStr} x {precioUnitarioBs:N2} Bs.)"
                        : item.Descripcion;

                    table.Cell().Element(ItemStyle).Text(cantidadStr);
                    table.Cell().Element(ItemStyle).Text(desc);
                    table.Cell().Element(ItemStyle).Text(t => { t.AlignRight(); t.Span($"{subtotalBs:N2}"); });

                    static IContainer ItemStyle(IContainer container) => container
                        .DefaultTextStyle(x => x.FontSize(7.0f))
                        .PaddingVertical(3)
                        .BorderBottom(0.5f)
                        .BorderColor(Colors.Grey.Lighten3);
                }

                // Fila de TOTAL BS. con línea negra continua alineada de derecha a izquierda
                table.Cell().Element(TotalStyle).Text("");
                table.Cell().Element(TotalStyle).Text(t =>
                {
                    t.AlignRight();
                    t.Span("TOTAL BS.");
                });
                table.Cell().Element(TotalStyle).Text(t =>
                {
                    t.AlignRight();
                    t.Span($"{data.TotalBS:N2}");
                });

                static IContainer TotalStyle(IContainer container) => container
                    .DefaultTextStyle(x => x.SemiBold().FontSize(8.5f))
                    .PaddingTop(5)
                    .PaddingBottom(5)
                    .BorderTop(1)
                    .BorderBottom(1)
                    .BorderColor(Colors.Black);
            });
        }

        public byte[] GenerarCompromisoPagoPdf(CompromisoPagoDto data, string? logoBase64)
        {
            var (montoTotal, montoAbonado, saldoPendiente, esPagoCompletado) =
                CompromisoPagoMontosHelper.NormalizarMontos(data);

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    ConfigurarPaginaBase(page);
                    page.Header().Row(row => ComponerHeaderClinica(row, logoBase64));

                    page.Content().PaddingVertical(15).Column(column =>
                    {
                        var titulo = esPagoCompletado ? "COMPROBANTE DE PAGO" : "COMPROMISO DE PAGO";
                        ComponerTituloDocumento(column, titulo);

                        bool esMismoPaciente = (data.NombreResponsable ?? "").Trim().Equals((data.NombrePaciente ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

                        ComponerTablaDatosSujetos(column, data, esGarante: false, esMismoPaciente: esMismoPaciente);
                        ComponerResumenEconomicoCompromiso(column, data, montoTotal, montoAbonado, saldoPendiente, esPagoCompletado);

                        column.Item().PaddingBottom(10).DefaultTextStyle(x => x.FontSize(9.5f)).Text(text =>
                        {
                            text.Span("Entre el ");
                            text.Span("CENTRO DIAGNÓSTICO CLÍNICO LA EXCELENCIA, C.A.").Bold();
                            text.Span(" (ya identificado), denominado ");
                            text.Span("LA CLÍNICA").Bold();
                            text.Span("; y por la otra parte, el ciudadano abajo firmante, denominado ");
                            text.Span("EL DEUDOR").Bold();
                            text.Span(", se suscribe el presente compromiso bajo las cláusulas siguientes:");
                        });

                        var diasPlazo = data.DiasLiquidar > 0 ? data.DiasLiquidar : 21;
                        var fechaBase = data.FechaCompromiso != default
                            ? VenezuelaTimeHelper.ToVenezuelaTime(data.FechaCompromiso).Date
                            : VenezuelaTimeHelper.Today();
                        var vencimiento = data.FechaVencimiento != default
                            ? VenezuelaTimeHelper.ToVenezuelaTime(data.FechaVencimiento).Date
                            : fechaBase.AddDays(diasPlazo);
                        var etiquetaDias = diasPlazo == 1 ? "1 día continuo" : $"{diasPlazo} días continuos";

                        column.Item().PaddingBottom(8).DefaultTextStyle(x => x.FontSize(9.5f)).Text(text =>
                        {
                            text.Justify();
                            if (esPagoCompletado)
                            {
                                text.Span("PRIMERO (Reconocimiento de Pago Total): ").Bold().FontColor(Colors.Blue.Darken4);
                                text.Span("LA CLÍNICA reconoce que el monto total de servicios de ");
                                text.Span("$" + montoTotal.ToString("N2")).Bold();
                                text.Span(" ha sido totalmente cancelado a la fecha ");
                                text.Span($"{fechaBase:dd/MM/yyyy}").Bold();
                                text.Span(", quedando la cuenta solvente por los servicios: ");
                                text.Span($"{data.Conceptos ?? "Servicios Médicos"}").Bold();
                            }
                            else if (montoAbonado > 0m)
                            {
                                text.Span("PRIMERO (Reconocimiento de Cuenta, Abonos y Saldo Pendiente): ").Bold().FontColor(Colors.Blue.Darken4);
                                text.Span("Por concepto del servicio médico/estudio realizado: ");
                                text.Span($"{data.Conceptos ?? "Servicios Médicos"}").Bold();
                                if (!esMismoPaciente)
                                {
                                    text.Span(" realizado al paciente ");
                                    text.Span($"{data.NombrePaciente ?? "El Paciente"}").Bold();
                                    text.Span(", portador de la cédula de identidad ");
                                    text.Span($"{data.CedulaPaciente ?? "N/A"}").Bold();
                                }
                                text.Span(", se causó un monto total de ");
                                text.Span("$" + montoTotal.ToString("N2")).Bold();
                                text.Span(", del cual LA CLÍNICA reconoce haber recibido abonos previos por la cantidad de ");
                                text.Span("$" + montoAbonado.ToString("N2")).Bold();
                                text.Span(", reconociendo expresamente EL DEUDOR al ");
                                text.Span($"{fechaBase:dd/MM/yyyy}").Bold();
                                text.Span(" una deuda líquida, neta y exigible por el saldo pendiente de ");
                                text.Span("$" + saldoPendiente.ToString("N2")).Bold();
                            }
                            else
                            {
                                text.Span("PRIMERO (Reconocimiento de Deuda y Servicio): ").Bold().FontColor(Colors.Blue.Darken4);
                                text.Span("EL DEUDOR reconoce expresamente al ");
                                text.Span($"{fechaBase:dd/MM/yyyy}").Bold();
                                text.Span(" una deuda líquida y exigible por ");
                                text.Span("$" + saldoPendiente.ToString("N2")).Bold();
                                text.Span(" (correspondiente al total facturado, sin abonos previos registrados a la fecha) por el servicio médico/estudio realizado: ");
                                text.Span($"{data.Conceptos ?? "Servicios Médicos"}").Bold();
                                if (!esMismoPaciente)
                                {
                                    text.Span(" al paciente ");
                                    text.Span($"{data.NombrePaciente ?? "El Paciente"}").Bold();
                                    text.Span(", titular de la cédula de identidad ");
                                    text.Span($"{data.CedulaPaciente ?? "N/A"}").Bold();
                                }
                            }
                            text.Span(".");
                        });

                        if (esPagoCompletado)
                        {
                            column.Item().PaddingBottom(8).DefaultTextStyle(x => x.FontSize(9.5f)).Text(text =>
                            {
                                text.Justify();
                                text.Span("SEGUNDO (Solvencia de Pago): ").Bold().FontColor(Colors.Blue.Darken4);
                                text.Span("Se certifica que a la fecha ");
                                text.Span($"{fechaBase:dd/MM/yyyy}").Bold();
                                text.Span(", la cantidad de ");
                                text.Span($"${data.MontoTotal:N2}").Bold();
                                text.Span(" ha sido recibida conforme por los servicios prestados, quedando la cuenta solvente ante esta institución.");
                            });
                        }
                        else
                        {
                            column.Item().PaddingBottom(8).DefaultTextStyle(x => x.FontSize(9.5f)).Text(text =>
                            {
                                text.Justify();
                                text.Span("SEGUNDO (Plazo de Pago): ").Bold().FontColor(Colors.Blue.Darken4);
                                text.Span("El Deudor se compromete a cancelar la totalidad del saldo pendiente de ");
                                text.Span("$" + saldoPendiente.ToString("N2")).Bold();
                                text.Span(", fijando como fecha tope ");
                                text.Span(etiquetaDias).Bold();
                                if (data.Cuotas > 1)
                                {
                                    text.Span($" (pagaderos en {data.Cuotas} cuotas)");
                                }
                                text.Span(" a partir de la fecha en que fue adquirido este compromiso.");
                            });

                            column.Item().PaddingBottom(8).DefaultTextStyle(x => x.FontSize(9.5f)).Text(text =>
                            {
                                text.Justify();
                                text.Span("Queda establecido así en este documento que el día ");
                                text.Span($"{vencimiento.Day}").Bold();
                                text.Span(" del mes de ");
                                text.Span($"{vencimiento.ToString("MMMM", new CultureInfo("es-ES"))}").Bold();
                                text.Span($" del presente año ({vencimiento.Year}) quedará saldada la deuda hacia con ustedes.");
                            });
                        }

                        column.Item().PaddingBottom(8).DefaultTextStyle(x => x.FontSize(9.5f)).Text(text =>
                        {
                            text.Span("TERCERO (Garantía): ").Bold().FontColor(Colors.Blue.Darken4);
                            text.Span("Para asegurar el cumplimiento de la obligación se establece la siguiente modalidad:");
                        });

                        column.Item().PaddingLeft(15).PaddingBottom(8).Column(g =>
                        {
                            var validItems = data.GarantiasItems?.Where(i => !string.IsNullOrWhiteSpace(i.Descripcion)).ToList() ?? new List<GarantiaItemDto>();
                            bool hasPrendaria = validItems.Count > 0 || (data.MontoGarantia > 0 && !string.IsNullOrEmpty(data.DescripcionGarantia));
                            bool hasFiador = !string.IsNullOrWhiteSpace(data.NombreFiador) || !esMismoPaciente;
                            bool noGarantia = !hasPrendaria && !hasFiador;

                            g.Item().PaddingVertical(2).Row(r =>
                            {
                                r.ConstantItem(25).Text(noGarantia ? "[ X ]" : "[   ]").Bold().FontColor(noGarantia ? Colors.Blue.Darken4 : Colors.Grey.Darken1);
                                r.RelativeItem().DefaultTextStyle(x => x.FontSize(9)).Text(t =>
                                {
                                    t.Span("NO DEJA GARANTÍA.");
                                });
                            });

                            if (hasPrendaria)
                            {
                                g.Item().PaddingVertical(2).Row(r =>
                                {
                                    r.ConstantItem(25).Text("[ X ]").Bold().FontColor(Colors.Blue.Darken4);
                                    r.RelativeItem().Column(pc =>
                                    {
                                        pc.Item().DefaultTextStyle(x => x.FontSize(9)).Text(t =>
                                        {
                                            t.Span("GARANTÍA PRENDARIA: ").Bold();
                                            t.Span("Entrega en resguardo el/los bienes detallados a continuación. ");
                                            t.Span("(Regulado por el Art. 1.837 del Código Civil. El objeto se devolverá inmediatamente al saldar la deuda).");
                                        });

                                        if (validItems.Count > 0)
                                        {
                                            ComponerTablaPrendas(pc, validItems);
                                        }
                                        else if (data.MontoGarantia > 0 && !string.IsNullOrEmpty(data.DescripcionGarantia))
                                        {
                                            pc.Item().PaddingTop(2).DefaultTextStyle(x => x.FontSize(9)).Text(t =>
                                            {
                                                t.Span("Bien: ").Bold();
                                                t.Span(data.DescripcionGarantia).Bold();
                                                t.Span(" con un valor estimado de ");
                                                t.Span($"${data.MontoGarantia:N2}").Bold();
                                                t.Span(".");
                                            });
                                        }
                                    });
                                });
                            }

                            if (hasFiador)
                            {
                                g.Item().PaddingVertical(2).Row(r =>
                                {
                                    r.ConstantItem(25).Text("[ X ]").Bold().FontColor(Colors.Blue.Darken4);
                                    r.RelativeItem().DefaultTextStyle(x => x.FontSize(9)).Text(t =>
                                    {
                                        t.Span("FIADOR / GARANTE PERSONAL: ").Bold();
                                        t.Span("Nombre: ");
                                        t.Span(!string.IsNullOrWhiteSpace(data.NombreFiador) ? data.NombreFiador : data.NombreResponsable).Bold();
                                        t.Span(", C.I.: ");
                                        t.Span(!string.IsNullOrWhiteSpace(data.CedulaFiador) ? data.CedulaFiador : data.CedulaResponsable).Bold();
                                        t.Span(", Telf: ");
                                        t.Span(!string.IsNullOrWhiteSpace(data.TelefonoFiador) ? data.TelefonoFiador : data.TelefonoResponsable).Bold();
                                        t.Span(".");
                                    });
                                });
                            }
                        });

                        column.Item().PaddingBottom(12).DefaultTextStyle(x => x.FontSize(9.5f)).Text(text =>
                        {
                            text.Justify();
                            text.Span("CUARTO (Marco Legal e Incumplimiento): ").Bold().FontColor(Colors.Blue.Darken4);
                            text.Span("Este documento constituye un título ejecutivo y ley entre las partes según el ");
                            text.Span("Art. 1.133 del Código Civil de Venezuela").Bold();
                            text.Span(", siendo de obligatorio cumplimiento bajo el ");
                            text.Span("Art. 1.264 ejusdem").Bold();
                            text.Span(". De verificarse mora a partir del ");
                            text.Span($"{vencimiento:dd/MM/yyyy}").Bold();
                            text.Span(", LA CLÍNICA queda plenamente facultada para ejercer acciones legales y de cobro judicial/extrajudicial conforme a los ");
                            text.Span("Arts. 1.271 y 1.277 del Código Civil").Bold();
                            text.Span(", y el ");
                            text.Span("Art. 537 del Código de Comercio").Bold();
                            text.Span(" para la ejecución de la prenda si aplica, corriendo por cuenta del Deudor los daños, intereses moratorios y costas generadas.");
                        });

                        column.Item().PaddingBottom(15).DefaultTextStyle(x => x.FontSize(9.5f)).Text(text =>
                        {
                            text.Span("En señal de conformidad, se firma en la ciudad de Barinas, a los ");
                            text.Span($"{fechaBase:dd}").Bold();
                            text.Span(" días del mes de ");
                            text.Span($"{fechaBase.ToString("MMMM", new CultureInfo("es-ES"))}").Bold();
                            text.Span($" del año {fechaBase:yyyy}.");
                        });

                        if (!string.IsNullOrWhiteSpace(data.QuienAutorizo) || !string.IsNullOrWhiteSpace(data.DoctorProcedimiento))
                        {
                            column.Item().PaddingBottom(8).Background(Colors.Grey.Lighten5).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(8).Row(r =>
                            {
                                if (!string.IsNullOrWhiteSpace(data.QuienAutorizo))
                                {
                                    r.RelativeItem().DefaultTextStyle(x => x.FontSize(8.5f)).Text(t =>
                                    {
                                        t.Span("Autorizado por: ").Bold();
                                        t.Span(data.QuienAutorizo);
                                    });
                                }
                                if (!string.IsNullOrWhiteSpace(data.DoctorProcedimiento))
                                {
                                    r.RelativeItem().AlignRight().DefaultTextStyle(x => x.FontSize(8.5f)).Text(t =>
                                    {
                                        t.Span("Médico / Procedimiento: ").Bold();
                                        t.Span(data.DoctorProcedimiento);
                                    });
                                }
                            });
                        }

                        if (!string.IsNullOrWhiteSpace(data.InformacionAdicional))
                        {
                            column.Item().PaddingBottom(16).Background(Colors.Blue.Lighten5).Border(0.8f).BorderColor(Colors.Blue.Lighten2).Padding(9).Column(c =>
                            {
                                c.Item().DefaultTextStyle(x => x.FontSize(8.5f).Bold().FontColor(Colors.Blue.Darken4))
                                    .Text("CONDICIONES / OBSERVACIONES DEL COMPROMISO:");
                                c.Item().PaddingTop(3).DefaultTextStyle(x => x.FontSize(9f).FontColor(Colors.Grey.Darken4))
                                    .Text(data.InformacionAdicional);
                            });
                        }

                        var rolIzquierdo = esPagoCompletado ? "CLIENTE / PAGADOR" : "EL DEUDOR / RESPONSABLE";
                        ComponerFirmasYHuellas(column, rolIzquierdo, data.NombreResponsable ?? "", data.CedulaResponsable ?? "", incluirCopiaCedula: true);
                    });
                });

                if (data.AnexarGarantia)
                {
                    container.Page(page => ConfigurarPaginaGarantia(page, data, logoBase64));
                }
            }).GeneratePdf();

            return document;
        }

        public byte[] GenerarGarantiaPdf(CompromisoPagoDto data, string? logoBase64)
        {
            var document = Document.Create(container =>
            {
                container.Page(page => ConfigurarPaginaGarantia(page, data, logoBase64));
            }).GeneratePdf();

            return document;
        }

        private static void ConfigurarPaginaBase(PageDescriptor page)
        {
            page.Size(PageSizes.A4);
            page.Margin(1.5f, Unit.Centimetre);
            page.PageColor(Colors.White);
            page.DefaultTextStyle(x => x.FontSize(10).FontFamily(Fonts.Arial).FontColor(Colors.Grey.Darken4));
        }

        private static void ComponerHeaderClinica(RowDescriptor row, string? logoBase64, float logoHeight = 55)
        {
            row.RelativeItem().AlignMiddle().Column(col =>
            {
                var imageBytes = TryGetLogoBytes(logoBase64);
                if (imageBytes != null)
                {
                    col.Item().AlignLeft().Height(logoHeight).Image(imageBytes).FitHeight();
                }
            });

            row.RelativeItem().AlignMiddle().AlignRight().Column(col =>
            {
                col.Item().Text(ClinicaNombre).FontSize(10).Bold().FontColor(Colors.Blue.Darken4);
                col.Item().Text(ClinicaRif).FontSize(8).Bold();
                col.Item().Text(ClinicaDireccion).FontSize(7).FontColor(Colors.Grey.Medium);
            });
        }

        private static void ComponerTituloDocumento(ColumnDescriptor column, string titulo)
        {
            column.Item().PaddingBottom(15).Column(c =>
            {
                c.Item().LineHorizontal(1).LineColor(Colors.Blue.Darken4);
                c.Item().PaddingVertical(5).Text(text =>
                {
                    text.AlignCenter();
                    text.Span(titulo).FontSize(14).Bold().FontColor(Colors.Blue.Darken4);
                });
                c.Item().LineHorizontal(1).LineColor(Colors.Blue.Darken4);
            });
        }

        private static void ComponerTablaDatosSujetos(ColumnDescriptor column, CompromisoPagoDto data, bool esGarante, bool esMismoPaciente)
        {
            column.Item().PaddingBottom(15).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(120);
                    columns.RelativeColumn();
                    columns.ConstantColumn(120);
                    columns.RelativeColumn();
                });

                var labelNombre = esGarante ? "Nombre Garante / Fiador:" : "Nombre Responsable:";
                var valNombre = esGarante 
                    ? (!string.IsNullOrWhiteSpace(data.NombreFiador) ? data.NombreFiador : data.NombreResponsable)
                    : (data.NombreResponsable ?? "No especificado");

                var valCedula = esGarante 
                    ? (!string.IsNullOrWhiteSpace(data.CedulaFiador) ? data.CedulaFiador : data.CedulaResponsable)
                    : (data.CedulaResponsable ?? "N/A");

                var rawTelefono = esGarante 
                    ? (!string.IsNullOrWhiteSpace(data.TelefonoFiador) ? data.TelefonoFiador : data.TelefonoResponsable)
                    : (data.TelefonoResponsable ?? "No especificado");
                var valTelefono = TelefonoVenezolanoHelper.Formatear(rawTelefono);

                var valDireccion = esGarante 
                    ? (!string.IsNullOrWhiteSpace(data.DireccionFiador) ? data.DireccionFiador : data.DireccionResponsable)
                    : (data.DireccionResponsable ?? "No especificada");

                table.Cell().Element(LabelStyle).Text(labelNombre);
                table.Cell().Element(ValueStyle).Text(valNombre ?? "No especificado");
                table.Cell().Element(LabelStyle).Text("C.I. / RIF:");
                table.Cell().Element(ValueStyle).Text(valCedula ?? "N/A");

                table.Cell().Element(LabelStyle).Text("Teléfono:");
                table.Cell().Element(ValueStyle).Text(valTelefono ?? "No especificado");
                table.Cell().Element(LabelStyle).Text("Dirección Domicilio:");
                table.Cell().Element(ValueStyle).Text(valDireccion ?? "No especificada");

                table.Cell().Element(LabelStyle).Text("Nombre Paciente:");
                table.Cell().Element(ValueStyle).Text(data.NombrePaciente ?? "No especificado");
                table.Cell().Element(LabelStyle).Text("C.I. Paciente:");
                table.Cell().Element(ValueStyle).Text(data.CedulaPaciente ?? "N/A");

                var labelRelacion = esGarante ? "Relación con Paciente:" : "Carácter:";
                var valRelacion = esGarante
                    ? (esMismoPaciente ? "Titular (El Paciente)" : (data.RelacionResponsable ?? "Familiar"))
                    : (esMismoPaciente ? "Titular (El Paciente)" : $"Familiar Responsable ({data.RelacionResponsable ?? "Garante"})");

                var telPacienteFormateado = TelefonoVenezolanoHelper.Formatear(data.TelefonoPaciente);

                table.Cell().Element(LabelStyle).Text(labelRelacion);
                table.Cell().Element(ValueStyle).Text(valRelacion);
                table.Cell().Element(LabelStyle).Text("Edad / Teléfono Paciente:");
                table.Cell().Element(ValueStyle).Text($"{data.EdadPaciente} años / {telPacienteFormateado}");

                static IContainer LabelStyle(IContainer container) => container.Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(Colors.Grey.Lighten4).Padding(5).DefaultTextStyle(x => x.Bold().FontSize(8));
                static IContainer ValueStyle(IContainer container) => container.Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).DefaultTextStyle(x => x.FontSize(8));
            });
        }

        private static void ComponerTablaPrendas(ColumnDescriptor column, List<GarantiaItemDto> items)
        {
            column.Item().PaddingTop(5).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(25);
                    columns.RelativeColumn();
                    columns.ConstantColumn(130);
                });

                table.Header(header =>
                {
                    header.Cell().Element(HeaderStyle).AlignCenter().Text("Nº");
                    header.Cell().Element(HeaderStyle).Text("Descripción del Bien");
                    header.Cell().Element(HeaderStyle).AlignRight().Text("Valor Estimado");

                    static IContainer HeaderStyle(IContainer container) => container.Border(0.5f).BorderColor(Colors.Grey.Medium).Background(Colors.Grey.Lighten3).Padding(3).DefaultTextStyle(x => x.Bold().FontSize(8));
                });

                int idx = 1;
                foreach (var item in items)
                {
                    table.Cell().Element(CellStyle).AlignCenter().Text(idx++.ToString());
                    table.Cell().Element(CellStyle).Text(item.Descripcion);
                    table.Cell().Element(CellStyle).AlignRight().Text($"$ {item.ValorEstimado:N2}");

                    static IContainer CellStyle(IContainer container) => container.Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).DefaultTextStyle(x => x.FontSize(8));
                }

                table.Cell().Element(CellStyleTotal).Text("");
                table.Cell().Element(CellStyleTotal).AlignRight().Text("TOTAL:").Bold();
                table.Cell().Element(CellStyleTotal).AlignRight().Text($"$ {items.Sum(i => i.ValorEstimado):N2}").Bold();

                static IContainer CellStyleTotal(IContainer container) => container.Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).DefaultTextStyle(x => x.FontSize(8));
            });
        }

        private static void ComponerFirmasYHuellas(ColumnDescriptor column, string rolIzquierdo, string nombreIzquierdo, string cedulaIzquierdo, bool incluirCopiaCedula = false)
        {
            column.Item().PaddingTop(30).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().LineHorizontal(1).LineColor(Colors.Grey.Darken1);
                    c.Item().PaddingTop(5).AlignCenter().Text(rolIzquierdo).FontSize(9).Bold();
                    c.Item().AlignCenter().Text(nombreIzquierdo).FontSize(8);
                    c.Item().AlignCenter().Text($"C.I: {cedulaIzquierdo}").FontSize(8);
                    
                    c.Item().PaddingTop(15).Row(r =>
                    {
                        r.RelativeItem().Column(b =>
                        {
                            b.Item().Width(45).Height(45).Border(0.5f).BorderColor(Colors.Grey.Darken1).Background(Colors.Grey.Lighten5);
                            b.Item().Width(45).AlignCenter().Text("Firma / Inicial").FontSize(6).FontColor(Colors.Grey.Medium);
                        });
                        r.RelativeItem().Column(b =>
                        {
                            b.Item().Width(45).Height(45).Border(0.5f).BorderColor(Colors.Grey.Darken1).Background(Colors.Grey.Lighten5);
                            b.Item().Width(45).AlignCenter().Text("Pulgar Derecho").FontSize(6).FontColor(Colors.Grey.Medium);
                        });
                    });
                });

                row.ConstantItem(40);

                row.RelativeItem().Column(c =>
                {
                    c.Item().LineHorizontal(1).LineColor(Colors.Grey.Darken1);
                    c.Item().PaddingTop(5).AlignCenter().Text("POR LA CLÍNICA").FontSize(9).Bold();
                    c.Item().AlignCenter().Text("Firma Autorizada y Sello").FontSize(8);
                    c.Item().AlignCenter().Text(ClinicaNombre).FontSize(8).FontColor(Colors.Grey.Medium);
                });
            });

            if (incluirCopiaCedula)
            {
                column.Item().PaddingTop(15).Text("[   ] Se adjunta copia de la Cédula de Identidad del Deudor.").FontSize(8).FontColor(Colors.Grey.Medium);
            }
        }


        private static void ComponerResumenEconomicoCompromiso(
            ColumnDescriptor column,
            CompromisoPagoDto data,
            decimal montoTotal,
            decimal montoAbonado,
            decimal saldoPendiente,
            bool esPagoCompletado)
        {
            column.Item().PaddingBottom(7).Border(0.6f).BorderColor(Colors.Grey.Lighten2).Row(row =>
            {
                row.RelativeItem().BorderRight(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(5).PaddingHorizontal(6).Column(cell =>
                {
                    cell.Item().AlignCenter().DefaultTextStyle(x => x.FontSize(8).Bold().FontColor(Colors.Blue.Darken4))
                        .Text("MONTO TOTAL SERVICIOS");
                    cell.Item().PaddingTop(2).AlignCenter().DefaultTextStyle(x => x.FontSize(10.5f).Bold())
                        .Text("$" + montoTotal.ToString("N2"));
                });
                row.RelativeItem().BorderRight(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(5).PaddingHorizontal(6).Column(cell =>
                {
                    cell.Item().AlignCenter().DefaultTextStyle(x => x.FontSize(8).Bold().FontColor(Colors.Blue.Darken4))
                        .Text("ABONOS RECONOCIDOS");
                    cell.Item().PaddingTop(2).AlignCenter().DefaultTextStyle(x => x.FontSize(10.5f).Bold()
                        .FontColor(montoAbonado > 0m ? Colors.Green.Darken3 : Colors.Grey.Darken2))
                        .Text("$" + montoAbonado.ToString("N2"));
                });
                row.RelativeItem().PaddingVertical(5).PaddingHorizontal(6).Column(cell =>
                {
                    cell.Item().AlignCenter().DefaultTextStyle(x => x.FontSize(8).Bold().FontColor(Colors.Blue.Darken4))
                        .Text("SALDO PENDIENTE A PAGAR");
                    cell.Item().PaddingTop(2).AlignCenter().DefaultTextStyle(x => x.FontSize(10.5f).Bold()
                        .FontColor(esPagoCompletado || saldoPendiente <= 0m ? Colors.Green.Darken3 : Colors.Blue.Darken4))
                        .Text("$" + saldoPendiente.ToString("N2"));
                });
            });

            if (montoAbonado > 0m && data.AbonosReconocidos != null && data.AbonosReconocidos.Count > 0)
            {
                var primerosAbonos = data.AbonosReconocidos
                    .OrderBy(a => a.FechaPago)
                    .Take(3)
                    .Select(a =>
                    {
                        var fecha = VenezuelaTimeHelper.ToVenezuelaTime(a.FechaPago);
                        return $"{fecha:dd/MM/yyyy} - {a.MetodoPago} ($" + a.MontoEquivalenteUSD.ToString("N2") + ")";
                    })
                    .ToList();
                var sufijo = data.AbonosReconocidos.Count > 3 ? ", entre otros" : string.Empty;
                var resumen = "Abonos reconocidos a la fecha: " + string.Join("; ", primerosAbonos) + sufijo;
                column.Item().PaddingBottom(7).DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.Grey.Darken2))
                    .Text(resumen);
            }
        }

        private static void ConfigurarPaginaGarantia(PageDescriptor page, CompromisoPagoDto data, string? logoBase64)
        {
            var (montoTotal, montoAbonado, saldoPendiente, esPagoCompletado) =
                CompromisoPagoMontosHelper.NormalizarMontos(data);

            ConfigurarPaginaBase(page);
            page.Header().Row(row => ComponerHeaderClinica(row, logoBase64));

            page.Content().PaddingVertical(15).Column(column =>
            {
                ComponerTituloDocumento(column, "GARANTÍA DE PAGO");

                bool esMismoPaciente = (data.NombreResponsable ?? "").Trim().Equals((data.NombrePaciente ?? "").Trim(), StringComparison.OrdinalIgnoreCase);

                ComponerTablaDatosSujetos(column, data, esGarante: true, esMismoPaciente: esMismoPaciente);

                var diasPlazo = data.DiasLiquidar > 0 ? data.DiasLiquidar : 21;
                var fechaBase = data.FechaCompromiso != default
                    ? VenezuelaTimeHelper.ToVenezuelaTime(data.FechaCompromiso).Date
                    : VenezuelaTimeHelper.Today();
                var vencimiento = data.FechaVencimiento != default
                    ? VenezuelaTimeHelper.ToVenezuelaTime(data.FechaVencimiento).Date
                    : fechaBase.AddDays(diasPlazo);
                var etiquetaDias = diasPlazo == 1 ? "1 día continuo" : $"{diasPlazo} días continuos";
                var nombreGarante = !string.IsNullOrWhiteSpace(data.NombreFiador) ? data.NombreFiador : data.NombreResponsable;
                var cedulaGarante = !string.IsNullOrWhiteSpace(data.CedulaFiador) ? data.CedulaFiador : data.CedulaResponsable;

                column.Item().PaddingBottom(12).DefaultTextStyle(x => x.FontSize(9.5f)).Text(text =>
                {
                    text.Justify();
                    text.Span("En la ciudad de Barinas, Yo ");
                    text.Span($"{nombreGarante}").Bold();
                    text.Span(ObtenerRolGarante(data.NombreFiador, esMismoPaciente, data.RelacionResponsable));
                    text.Span(", titular de la cédula de identidad ");
                    text.Span($"{cedulaGarante}").Bold();
                    text.Span(", en mi condición de Garante, declaro mediante el presente documento que garantizo la totalidad de los gastos médicos y servicios hospitalarios realizados a ");
                    text.Span($"{data.NombrePaciente}").Bold();
                    text.Span(", titular de la cédula de identidad ");
                    text.Span($"{data.CedulaPaciente}").Bold();
                    text.Span(".");
                });

                column.Item().PaddingBottom(12).DefaultTextStyle(x => x.FontSize(9.5f)).Text(text =>
                {
                    text.Justify();
                    if (esPagoCompletado)
                    {
                        text.Span("La cuenta del paciente se encuentra solvente; esta garantía no respalda saldo pendiente alguno.");
                    }
                    else if (montoAbonado > 0m)
                    {
                        text.Span("Esta garantía respalda el saldo pendiente de ");
                        text.Span("$" + saldoPendiente.ToString("N2")).Bold();
                        text.Span(" (derivado de un monto total de servicios de $" + montoTotal.ToString("N2") +
                            " menos abonos reconocidos por $" + montoAbonado.ToString("N2") + ")");
                    }
                    else
                    {
                        text.Span("Esta garantía respalda el saldo pendiente de ");
                        text.Span("$" + saldoPendiente.ToString("N2")).Bold();
                    }

                    if (!esPagoCompletado)
                    {
                        text.Span(", comprometiéndome a cubrir cualquier excedente o diferencia no amparada por la empresa aseguradora o convenio en un lapso no mayor a ");
                        text.Span(etiquetaDias).Bold();
                        text.Span(", fijando como fecha tope el día ");
                        text.Span($"{vencimiento:dd/MM/yyyy}").Bold();
                    }
                    text.Span(".");
                });

                var validItems = data.GarantiasItems?.Where(i => !string.IsNullOrWhiteSpace(i.Descripcion)).ToList() ?? new List<GarantiaItemDto>();
                if (validItems.Count > 0 || data.MontoGarantia > 0)
                {
                    column.Item().PaddingBottom(12).Column(pc =>
                    {
                        pc.Item().PaddingBottom(5).DefaultTextStyle(x => x.FontSize(9.5f).Bold().FontColor(Colors.Blue.Darken4)).Text("RESPALDO FÍSICO DE LA GARANTÍA:");
                        pc.Item().PaddingBottom(5).DefaultTextStyle(x => x.FontSize(9)).Text("Como respaldo físico de esta garantía, se hace entrega/registro de los bienes detallados a continuación (Regulado por el Art. 1.837 del Código Civil. El/los objetos se devolverán inmediatamente al saldar la deuda):");

                        if (validItems.Count > 0)
                        {
                            ComponerTablaPrendas(pc, validItems);
                        }
                        else
                        {
                            pc.Item().Background(Colors.Grey.Lighten5).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(8).Text(text =>
                            {
                                text.Justify();
                                text.Span("Bien: ").Bold();
                                text.Span($"{data.DescripcionGarantia ?? "Bien mueble/inmueble"}").Bold();
                                text.Span(" con un valor estimado de ");
                                text.Span($"${data.MontoGarantia:N2}").Bold();
                                text.Span(".");
                            });
                        }
                    });
                }

                column.Item().PaddingBottom(15).DefaultTextStyle(x => x.FontSize(9.5f)).Text(text =>
                {
                    text.Justify();
                    text.Span("Acepto que este documento sirve como título ejecutivo y respaldo legal de la deuda contraída con el ");
                    text.Span(ClinicaNombre).Bold();
                    text.Span(".");
                });

                if (!string.IsNullOrWhiteSpace(data.InformacionAdicional))
                {
                    column.Item().PaddingBottom(12).Background(Colors.Blue.Lighten5).Border(0.8f).BorderColor(Colors.Blue.Lighten2).Padding(9).Column(c =>
                    {
                        c.Item().DefaultTextStyle(x => x.FontSize(8.5f).Bold().FontColor(Colors.Blue.Darken4))
                            .Text("CONDICIONES / OBSERVACIONES:");
                        c.Item().PaddingTop(3).DefaultTextStyle(x => x.FontSize(9f).FontColor(Colors.Grey.Darken4))
                            .Text(data.InformacionAdicional);
                    });
                }

                column.Item().PaddingBottom(20).Text("Sin otro particular, firmo conforme:").FontSize(9.5f);

                ComponerFirmasYHuellas(column, "EL GARANTE", nombreGarante ?? "", cedulaGarante ?? "");
            });
        }

        public byte[] GenerarConformidadServiciosPdf(CompromisoPagoDto data, string? logoBase64)
        {
            return ConstruirDocumentoConformidadServicios(data, logoBase64).GeneratePdf();
        }

        public IDocument ConstruirDocumentoConformidadServicios(CompromisoPagoDto data, string? logoBase64 = null)
        {
            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(2, Unit.Centimetre);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(11).FontFamily(Fonts.Arial).FontColor(Colors.Grey.Darken4).LineHeight(1.5f));

                    page.Header().Row(row => ComponerHeaderClinica(row, logoBase64, 72));

                    page.Content().PaddingVertical(25).Column(column =>
                    {
                        ComponerTituloDocumento(column, "CONFORMIDAD DE SERVICIOS");
                        column.Item().PaddingBottom(20).Text(text =>
                        {
                            text.Justify();
                            text.Span("Por medio de la presente, yo ");
                            text.Span(!string.IsNullOrWhiteSpace(data.NombrePaciente) ? data.NombrePaciente : "______________________________________________________").Bold();
                            text.Span(", titular de la Cédula de Identidad ");
                            text.Span(!string.IsNullOrWhiteSpace(data.CedulaPaciente) ? data.CedulaPaciente : "_____________________").Bold();

                            bool esMismoPaciente = false;
                            if (!string.IsNullOrWhiteSpace(data.NombreResponsable))
                            {
                                esMismoPaciente = string.Equals(data.NombrePaciente?.Trim(), data.NombreResponsable?.Trim(), StringComparison.OrdinalIgnoreCase) 
                                               || string.Equals(data.CedulaPaciente?.Trim(), data.CedulaResponsable?.Trim(), StringComparison.OrdinalIgnoreCase)
                                               || string.Equals(data.NombreResponsable?.Trim(), "Particular", StringComparison.OrdinalIgnoreCase);
                            }
                            else
                            {
                                esMismoPaciente = string.Equals(data.RelacionResponsable?.Trim(), "Titular", StringComparison.OrdinalIgnoreCase);
                            }

                            if (!esMismoPaciente)
                            {
                                text.Span(", beneficiario del trabajador ");
                                text.Span(!string.IsNullOrWhiteSpace(data.NombreResponsable) ? data.NombreResponsable : "_____________________________________").Bold();
                                text.Span(" de Cedula de Identidad ");
                                text.Span(!string.IsNullOrWhiteSpace(data.CedulaResponsable) ? data.CedulaResponsable : "_____________________").Bold();
                            }

                            text.Span(", declaro haber recibido de conformidad la factura original N° ");
                            text.Span("_____________________").Bold();
                            text.Span(", en el cual se realizaron todos los servicios descritos, por un monto de ");
                            
                            if (data.MontoTotal > 0)
                            {
                                text.Span($"$ {data.MontoTotal:N2}").Bold();
                            }
                            else
                            {
                                text.Span("____________________").Bold();
                            }
                            
                            text.Span(", emitida por ");
                            text.Span("Centro Diagnóstico Clínico La Excelencia, C.A.").Bold();
                            text.Span(" Se realiza abono por ");
                            text.Span("_____________________").Bold();
                            text.Span(".");
                        });

                        column.Item().PaddingBottom(20).Text(text =>
                        {
                            text.Justify();
                            text.Span("La presente firma avala únicamente la recepción física del documento fiscal para los fines administrativos que correspondan.");
                        });

                        column.Item().PaddingBottom(35).Text(text =>
                        {
                            text.Justify();
                            text.Span("Declaro expresamente que he recibido a entera satisfacción los servicios médicos, estudios y/o procedimientos descritos en el documento fiscal antes mencionado. Los nombres y números de documento de identidad aquí registrados corresponden fielmente a nuestras identidades legales, asumiendo total responsabilidad por la veracidad de esta información.");
                        });

                        column.Item().PaddingTop(50).Row(row =>
                        {
                            row.RelativeItem().Text(t =>
                            {
                                t.Span("Firma: ").Bold();
                                t.Span("____________________");
                            });
                            row.RelativeItem().AlignRight().Text(t =>
                            {
                                t.AlignRight();
                                t.Span("Fecha: ").Bold();
                                t.Span("____________________");
                            });
                        });
                    });
                });
            });
        }

        public byte[] GenerarCorteCuentaPdf(CorteCuentaPdfDto data)
        {
            return ConstruirDocumentoCorteCuenta(data).GeneratePdf();
        }

        public IEnumerable<byte[]> GenerarCorteCuentaImagenes(CorteCuentaPdfDto data)
        {
            return ConstruirDocumentoCorteCuenta(data).GenerateImages();
        }

        public IDocument ConstruirDocumentoCorteCuenta(CorteCuentaPdfDto data)
        {
            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(1.5f, Unit.Centimetre);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily(Fonts.Verdana).FontColor(Colors.Grey.Darken4));

                    page.Header().Row(row => ComponerHeaderCorteCuenta(row, data));

                    page.Content().PaddingVertical(8).Column(column =>
                    {
                        ComponerFichaPacienteCorte(column, data);
                        ComponerTablaConsumosCorte(column, data);
                        ComponerSeccionFinancieraCorte(column, data);

                        if (data.Pagos != null && data.Pagos.Count > 0)
                        {
                            ComponerTablaAbonosCorte(column, data);
                        }

                        ComponerFirmasCorte(column, data);
                    });

                    page.Footer().Row(row =>
                    {
                        row.RelativeItem().Text(t =>
                        {
                            t.Span("CENTRO DIAGNÓSTICO CLÍNICO LA EXCELENCIA, C.A. • Sistema Sat Hospitalario").FontSize(7.5f).FontColor(Colors.Grey.Medium);
                        });
                        row.RelativeItem().Text(t =>
                        {
                            t.AlignRight();
                            t.Span("Página ").FontSize(7.5f);
                            t.CurrentPageNumber().FontSize(7.5f);
                            t.Span(" de ").FontSize(7.5f);
                            t.TotalPages().FontSize(7.5f);
                        });
                    });
                });
            });
        }

        private static void ComponerHeaderCorteCuenta(RowDescriptor row, CorteCuentaPdfDto data)
        {
            row.RelativeItem().Column(col =>
            {
                var imageBytes = TryGetLogoBytes(null);
                if (imageBytes != null)
                {
                    col.Item().PaddingBottom(3).AlignLeft().Height(40).Image(imageBytes).FitHeight();
                }

                col.Item().Text("CORTE DE CUENTA HOSPITALARIO").FontSize(15).Bold().FontColor(Colors.Blue.Darken4);
                col.Item().Text("ESTADO DE CUENTA PARCIAL / AUDITORÍA INTERNA").FontSize(8).SemiBold().FontColor(Colors.Grey.Darken1);
                col.Item().Text($"N° Control: {data.NumeroCorte}").FontSize(9).SemiBold().FontColor(Colors.Blue.Darken2);
            });

            row.RelativeItem().Column(col =>
            {
                var fechaEmisionLocal = VenezuelaTimeHelper.ToVenezuelaTime(data.FechaEmision);
                col.Item().Text(t => { t.AlignRight(); t.Span(ClinicaNombre).FontSize(9.5f).Bold().FontColor(Colors.Blue.Darken4); });
                col.Item().Text(t => { t.AlignRight(); t.Span(ClinicaRif).FontSize(8).Bold(); });
                col.Item().Text(t => { t.AlignRight(); t.Span(ClinicaDireccion).FontSize(7).FontColor(Colors.Grey.Medium); });
                col.Item().PaddingTop(2).Text(t => { t.AlignRight(); t.Span($"Fecha de Emisión: {fechaEmisionLocal:dd/MM/yyyy HH:mm}").FontSize(8).SemiBold(); });
            });
        }

        private static void ComponerFichaPacienteCorte(ColumnDescriptor column, CorteCuentaPdfDto data)
        {
            column.Item().PaddingBottom(8).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(Colors.Grey.Lighten5).Padding(6).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(105);
                    columns.RelativeColumn();
                    columns.ConstantColumn(105);
                    columns.RelativeColumn();
                });

                // Fila 1: Paciente y Ubicación / Cama
                table.Cell().Element(LabelStyle).Text("PACIENTE:");
                table.Cell().Element(ValueStyle).Text(data.PacienteNombre).Bold();
                table.Cell().Element(LabelStyle).Text("UBICACIÓN / CAMA:");
                table.Cell().Element(ValueStyle).Text(!string.IsNullOrWhiteSpace(data.UbicacionCama) ? data.UbicacionCama : "No Asignada").Bold();

                // Fila 2: Cédula y Fecha Ingreso
                var fechaIngresoLocal = VenezuelaTimeHelper.ToVenezuelaTime(data.FechaIngreso);
                table.Cell().Element(LabelStyle).Text("C.I. / PASAPORTE:");
                table.Cell().Element(ValueStyle).Text(data.PacienteCedula);
                table.Cell().Element(LabelStyle).Text("FECHA INGRESO:");
                table.Cell().Element(ValueStyle).Text(fechaIngresoLocal != DateTime.MinValue ? $"{fechaIngresoLocal:dd/MM/yyyy HH:mm}" : "N/D");

                // Fila 3: Tipo de Ingreso y Convenio
                table.Cell().Element(LabelStyle).Text("TIPO DE INGRESO:");
                table.Cell().Element(ValueStyle).Text(data.TipoIngreso);
                table.Cell().Element(LabelStyle).Text("CONVENIO / SEGURO:");
                table.Cell().Element(ValueStyle).Text(data.ConvenioSeguro);

                // Fila 4: Médico Tratante y Diagnóstico
                table.Cell().Element(LabelStyle).Text("MÉDICO TRATANTE:");
                table.Cell().Element(ValueStyle).Text(!string.IsNullOrWhiteSpace(data.MedicoTratante) ? data.MedicoTratante : "MÉDICO NO ASIGNADO");
                table.Cell().Element(LabelStyle).Text("DIAGNÓSTICO:");
                table.Cell().Element(ValueStyle).Text(!string.IsNullOrWhiteSpace(data.Diagnostico) ? data.Diagnostico : "CONTROL CLÍNICO GENERAL");

                // Fila 5 (Opcional): Responsable / Garante si existe
                if (!string.IsNullOrWhiteSpace(data.ResponsableNombre))
                {
                    table.Cell().Element(LabelStyle).Text("RESPONSABLE:");
                    table.Cell().ColumnSpan(3).Element(ValueStyle).Text(t =>
                    {
                        t.Span($"{data.ResponsableNombre}").Bold();
                        if (!string.IsNullOrWhiteSpace(data.ResponsableCedula))
                        {
                            t.Span($" (C.I.: {data.ResponsableCedula})");
                        }
                        if (!string.IsNullOrWhiteSpace(data.ResponsableTelefono))
                        {
                            t.Span($" • Telf: {data.ResponsableTelefono}");
                        }
                        if (!string.IsNullOrWhiteSpace(data.ResponsableRelacion))
                        {
                            t.Span($" • Relación: {data.ResponsableRelacion}");
                        }
                    });
                }

                static IContainer LabelStyle(IContainer container) => container
                    .PaddingVertical(1.5f)
                    .DefaultTextStyle(x => x.SemiBold().FontSize(7.5f).FontColor(Colors.Grey.Darken2));

                static IContainer ValueStyle(IContainer container) => container
                    .PaddingVertical(1.5f)
                    .DefaultTextStyle(x => x.FontSize(8f));
            });
        }

        private static void ComponerTablaConsumosCorte(ColumnDescriptor column, CorteCuentaPdfDto data)
        {
            column.Item().PaddingBottom(6).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(35);
                    columns.RelativeColumn();
                    columns.ConstantColumn(95);
                    columns.ConstantColumn(95);
                });

                table.Header(header =>
                {
                    header.Cell().Element(HeaderStyle).Text("CANT");
                    header.Cell().Element(HeaderStyle).Text("DESCRIPCIÓN DE CONSUMOS / SERVICIOS");
                    header.Cell().Element(HeaderStyle).Text(t => { t.AlignRight(); t.Span("PRECIO UNIT. ($)"); });
                    header.Cell().Element(HeaderStyle).Text(t => { t.AlignRight(); t.Span("SUBTOTAL ($)"); });

                    static IContainer HeaderStyle(IContainer container) => container
                        .DefaultTextStyle(x => x.SemiBold().FontSize(8f))
                        .PaddingVertical(3)
                        .BorderBottom(1)
                        .BorderColor(Colors.Black);
                });

                var itemsVisibles = (data.Items ?? Enumerable.Empty<CorteCuentaItemDto>())
                    .Where(i => !i.EsCortesia)
                    .ToList();

                var grupos = itemsVisibles
                    .GroupBy(i => string.IsNullOrWhiteSpace(i.Rubro) ? "Servicios Clínicos" : i.Rubro)
                    .OrderBy(g => g.Key)
                    .ToList();

                if (grupos.Count == 0)
                {
                    table.Cell().ColumnSpan(4).PaddingVertical(8).Text("Sin consumos por mostrar en el corte de cuenta.")
                        .FontSize(7.5f).Italic().FontColor(Colors.Grey.Darken1).AlignCenter();
                    return;
                }

                foreach (var grupo in grupos)
                {
                    table.Cell().ColumnSpan(4).Element(GrupoStyle).Text(grupo.Key.ToUpperInvariant());

                    static IContainer GrupoStyle(IContainer container) => container
                        .Background(Colors.Grey.Lighten4)
                        .PaddingVertical(2.5f)
                        .PaddingHorizontal(4)
                        .DefaultTextStyle(x => x.Bold().FontSize(7.5f).FontColor(Colors.Blue.Darken3));

                    foreach (var item in grupo)
                    {
                        var cantStr = item.Cantidad % 1 == 0
                            ? item.Cantidad.ToString("0")
                            : item.Cantidad.ToString("0.##", CultureInfo.InvariantCulture);

                        var desc = Regex.Replace(
                            item.Descripcion ?? string.Empty,
                            @"\s*\(M[eé]d:\s*[^)]+\)",
                            string.Empty,
                            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                            TimeSpan.FromMilliseconds(100)).Trim();

                        var precioUnitUsd = item.PrecioUnitarioUSD;
                        var subtotalUsd = item.SubtotalUSD;

                        table.Cell().Element(ItemStyle).Text(cantStr);
                        table.Cell().Element(ItemStyle).Text(desc);
                        table.Cell().Element(ItemStyle).Text(t => { t.AlignRight(); t.Span($"$ {precioUnitUsd:N2}"); });
                        table.Cell().Element(ItemStyle).Text(t => { t.AlignRight(); t.Span($"$ {subtotalUsd:N2}"); });

                        static IContainer ItemStyle(IContainer container) => container
                            .DefaultTextStyle(x => x.FontSize(7.2f))
                            .PaddingVertical(2)
                            .BorderBottom(0.5f)
                            .BorderColor(Colors.Grey.Lighten3);
                    }
                }
            });
        }

        private static void ComponerSeccionFinancieraCorte(ColumnDescriptor column, CorteCuentaPdfDto data)
        {
            column.Item().PaddingTop(4).Row(row =>
            {
                // Columna Izquierda: Nota Legal y Auditoría
                row.RelativeItem(5).PaddingRight(15).Column(leftCol =>
                {
                    leftCol.Item().Background(Colors.Grey.Lighten5).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(6).Column(c =>
                    {
                        c.Item().Text("AVISO IMPORTANTE DE AUDITORÍA").Bold().FontSize(7.5f).FontColor(Colors.Blue.Darken3);
                        c.Item().PaddingTop(2).Text("El presente corte refleja fielmente el historial de consumos clínicos, hospitalarios, insumos y medicamentos cargados a la cuenta intrahospitalaria hasta el momento de su emisión. Este documento tiene carácter provisional y de auditoría interna; no reemplaza la factura legal de egreso definitivo emitida por el departamento de caja.").FontSize(6.8f).Justify();
                    });
                });

                // Columna Derecha: Totales en Divisas ($ USD) para el Corte de Cuenta Hospitalario
                row.RelativeItem(5).Column(totalesCol =>
                {
                    totalesCol.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn();
                            cols.ConstantColumn(105);
                        });

                        var subtotalVisibleUsd = data.CortesiasUSD > 0
                            ? Math.Max(0m, data.SubtotalServiciosUSD - data.CortesiasUSD)
                            : data.SubtotalServiciosUSD;

                        table.Cell().Element(RowStyle).Text("Subtotal Servicios:");
                        table.Cell().Element(RowStyle).Text(t => { t.AlignRight(); t.Span($"$ {subtotalVisibleUsd:N2}"); });

                        table.Cell().Element(RowStyle).Text("Total Cargos Netos:").Bold();
                        table.Cell().Element(RowStyle).Text(t => { t.AlignRight(); t.Span($"$ {data.TotalNetoUSD:N2}").Bold(); });

                        if (data.TotalAbonadoUSD > 0)
                        {
                            table.Cell().Element(RowStyle).Text("Total Pagos / Abonos Recibidos:").FontColor(Colors.Green.Darken3);
                            table.Cell().Element(RowStyle).Text(t => { t.AlignRight(); t.Span($"-$ {data.TotalAbonadoUSD:N2}").FontColor(Colors.Green.Darken3); });
                        }

                        // Total Saldo Pendiente
                        table.Cell().Element(TotalDestacadoStyle).Text("SALDO PENDIENTE POR PAGAR:").Bold().FontSize(8.5f).FontColor(Colors.Blue.Darken4);
                        table.Cell().Element(TotalDestacadoStyle).Text(t => { t.AlignRight(); t.Span($"$ {data.SaldoPendienteUSD:N2}").Bold().FontSize(10f).FontColor(Colors.Blue.Darken4); });

                        static IContainer RowStyle(IContainer container) => container
                            .PaddingVertical(1.5f)
                            .DefaultTextStyle(x => x.FontSize(7.8f));

                        static IContainer TotalDestacadoStyle(IContainer container) => container
                            .BorderTop(1)
                            .BorderBottom(1)
                            .BorderColor(Colors.Blue.Darken3)
                            .Background(Colors.Blue.Lighten5)
                            .PaddingVertical(4)
                            .PaddingHorizontal(4);
                    });
                });
            });
        }

        private static void ComponerTablaAbonosCorte(ColumnDescriptor column, CorteCuentaPdfDto data)
        {
            column.Item().PaddingTop(8).Column(c =>
            {
                c.Item().PaddingBottom(2).Text("HISTORIAL DE ABONOS Y PAGOS REGISTRADOS").Bold().FontSize(8f).FontColor(Colors.Blue.Darken3);
                c.Item().Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.ConstantColumn(95);
                        cols.RelativeColumn();
                        cols.ConstantColumn(120);
                        cols.ConstantColumn(95);
                    });

                    table.Header(header =>
                    {
                        header.Cell().Element(HeaderStyle).Text("FECHA");
                        header.Cell().Element(HeaderStyle).Text("MÉTODO DE PAGO");
                        header.Cell().Element(HeaderStyle).Text("REFERENCIA");
                        header.Cell().Element(HeaderStyle).Text(t => { t.AlignRight(); t.Span("MONTO ($)"); });

                        static IContainer HeaderStyle(IContainer container) => container
                            .DefaultTextStyle(x => x.SemiBold().FontSize(7.5f))
                            .PaddingVertical(2)
                            .BorderBottom(0.5f)
                            .BorderColor(Colors.Grey.Medium);
                    });

                    foreach (var p in data.Pagos)
                    {
                        var fechaPagoLocal = VenezuelaTimeHelper.ToVenezuelaTime(p.Fecha);
                        table.Cell().Element(RowStyle).Text($"{fechaPagoLocal:dd/MM/yyyy HH:mm}");
                        table.Cell().Element(RowStyle).Text(p.MetodoPago);
                        table.Cell().Element(RowStyle).Text(!string.IsNullOrWhiteSpace(p.Referencia) ? p.Referencia : "N/A");
                        table.Cell().Element(RowStyle).Text(t => { t.AlignRight(); t.Span($"$ {p.MontoUSD:N2}"); });

                        static IContainer RowStyle(IContainer container) => container
                            .DefaultTextStyle(x => x.FontSize(7.2f))
                            .PaddingVertical(1.5f)
                            .BorderBottom(0.5f)
                            .BorderColor(Colors.Grey.Lighten3);
                    }
                });
            });
        }

        private static void ComponerFirmasCorte(ColumnDescriptor column, CorteCuentaPdfDto data)
        {
            column.Item().PaddingTop(25).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
                    c.Item().PaddingTop(4).Text(t => { t.AlignCenter(); t.Span("ELABORADO POR / FACTURACIÓN").FontSize(7.8f).Bold(); });
                    c.Item().Text(t => { t.AlignCenter(); t.Span("Firma Autorizada y Sello").FontSize(7.2f).FontColor(Colors.Grey.Darken1); });
                    c.Item().Text(t => { t.AlignCenter(); t.Span(ClinicaNombre).FontSize(6.8f).FontColor(Colors.Grey.Medium); });
                });

                row.ConstantItem(40);

                row.RelativeItem().Column(c =>
                {
                    var nombreFirma = !string.IsNullOrWhiteSpace(data.ResponsableNombre) ? data.ResponsableNombre : data.PacienteNombre;
                    var cedulaFirma = !string.IsNullOrWhiteSpace(data.ResponsableCedula) ? data.ResponsableCedula : data.PacienteCedula;

                    c.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
                    c.Item().PaddingTop(4).Text(t => { t.AlignCenter(); t.Span("PACIENTE / RESPONSABLE").FontSize(7.8f).Bold(); });
                    c.Item().Text(t => { t.AlignCenter(); t.Span(nombreFirma).FontSize(7.5f); });
                    c.Item().Text(t => { t.AlignCenter(); t.Span($"C.I. / RIF: {cedulaFirma}").FontSize(7f).FontColor(Colors.Grey.Darken1); });
                });
            });
        }

        public byte[] GenerarReporteHonorariosMedicosPdf(ReporteHonorariosMedicosPdfDto data, string? logoBase64 = null)
        {
            return ConstruirDocumentoHonorariosMedicos(data, logoBase64).GeneratePdf();
        }

        public IDocument ConstruirDocumentoHonorariosMedicos(ReporteHonorariosMedicosPdfDto data, string? logoBase64 = null)
        {
            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(1.5f, Unit.Centimetre);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily(Fonts.Verdana).FontColor(Colors.Grey.Darken4));

                    page.Header().Row(row => ComponerHeaderReporteHonorarios(row, data, logoBase64));

                    page.Content().PaddingVertical(8).Column(column =>
                    {
                        ComponerFiltrosYMetricasHonorarios(column, data);
                        ComponerTablaHonorariosMedicos(column, data);
                        if (data.EsIndividual && data.Medicos.Count == 1 && data.Medicos[0].Detalles != null && data.Medicos[0].Detalles.Count > 0)
                        {
                            ComponerDetalleServiciosIndividual(column, data.Medicos[0]);
                        }
                        ComponerFirmasAuditoriaHonorarios(column, data);
                    });

                    page.Footer().Row(row =>
                    {
                        row.RelativeItem().Text(t =>
                        {
                            t.Span("CENTRO DIAGNÓSTICO CLÍNICO LA EXCELENCIA, C.A. • Sistema Sat Hospitalario • Control Administrativo de Pagos Médicos")
                             .FontSize(7f).FontColor(Colors.Grey.Medium);
                        });
                        row.RelativeItem().Text(t =>
                        {
                            t.AlignRight();
                            t.Span("Página ").FontSize(7.5f);
                            t.CurrentPageNumber().FontSize(7.5f);
                            t.Span(" de ").FontSize(7.5f);
                            t.TotalPages().FontSize(7.5f);
                        });
                    });
                });
            });
        }

        private static void ComponerHeaderReporteHonorarios(RowDescriptor row, ReporteHonorariosMedicosPdfDto data, string? logoBase64)
        {
            row.RelativeItem().Column(col =>
            {
                var imageBytes = TryGetLogoBytes(logoBase64);
                if (imageBytes != null)
                {
                    col.Item().PaddingBottom(3).AlignLeft().Height(42).Image(imageBytes).FitHeight();
                }
                var titulo = data.EsIndividual ? "LIQUIDACIÓN INDIVIDUAL DE HONORARIOS" : "CÁLCULO DE HONORARIOS";
                var subtitulo = data.EsIndividual && !string.IsNullOrWhiteSpace(data.MedicoNombreFiltro)
                    ? $"PROFESIONAL: {data.MedicoNombreFiltro.ToUpperInvariant()}"
                    : "REPORTE ADMINISTRATIVO CONSOLIDADO TOTAL";

                col.Item().Text(titulo).FontSize(15).Bold().FontColor(Colors.Blue.Darken4);
                col.Item().Text(subtitulo).FontSize(8f).SemiBold().FontColor(Colors.Grey.Darken2);
                col.Item().PaddingTop(2).Text(t =>
                {
                    t.Span("Período: ").SemiBold().FontSize(8f);
                    t.Span($"{data.PeriodoDesde:dd/MM/yyyy HH:mm}").Bold().FontSize(8f);
                    t.Span("  al  ").SemiBold().FontSize(8f);
                    t.Span($"{data.PeriodoHasta:dd/MM/yyyy HH:mm}").Bold().FontSize(8f);
                });
            });

            row.RelativeItem().Column(col =>
            {
                var fechaEmisionLocal = VenezuelaTimeHelper.ToVenezuelaTime(data.FechaEmision);
                col.Item().Text(t => { t.AlignRight(); t.Span(ClinicaNombre).FontSize(9.5f).Bold().FontColor(Colors.Blue.Darken4); });
                col.Item().Text(t => { t.AlignRight(); t.Span(ClinicaRif).FontSize(8f).Bold(); });
                col.Item().Text(t => { t.AlignRight(); t.Span(ClinicaDireccion).FontSize(7f).FontColor(Colors.Grey.Medium); });
                col.Item().PaddingTop(3).Text(t => { t.AlignRight(); t.Span($"Fecha de Emisión: {fechaEmisionLocal:dd/MM/yyyy HH:mm}").FontSize(7.8f).SemiBold(); });
                if (!string.IsNullOrWhiteSpace(data.GeneradoPor))
                {
                    col.Item().Text(t => { t.AlignRight(); t.Span($"Generado por: {data.GeneradoPor}").FontSize(7.5f).FontColor(Colors.Grey.Darken1); });
                }
            });
        }

        private static void ComponerFiltrosYMetricasHonorarios(ColumnDescriptor column, ReporteHonorariosMedicosPdfDto data)
        {
            column.Item().PaddingBottom(10).Row(row =>
            {
                // Tarjeta 1: Total Médicos
                row.RelativeItem().Border(0.8f).BorderColor(Colors.Blue.Lighten3).Background(Colors.Blue.Lighten5).Padding(6).Column(c =>
                {
                    c.Item().Text("MÉDICOS CON ACTIVIDAD").FontSize(7f).Bold().FontColor(Colors.Blue.Darken3);
                    c.Item().PaddingTop(2).Text($"{data.TotalMedicos}").FontSize(14).Bold().FontColor(Colors.Blue.Darken4);
                    c.Item().Text($"Total Servicios: {data.TotalServicios}").FontSize(7.2f).FontColor(Colors.Grey.Darken2);
                });

                row.ConstantItem(8);

                // Tarjeta 2: Total Acumulado
                row.RelativeItem().Border(0.8f).BorderColor(Colors.Green.Lighten3).Background(Colors.Green.Lighten5).Padding(6).Column(c =>
                {
                    c.Item().Text("TOTAL HONORARIOS ACUMULADOS").FontSize(7f).Bold().FontColor(Colors.Green.Darken3);
                    c.Item().PaddingTop(2).Text($"$ {data.TotalHonorariosAcumulados:N2}").FontSize(14).Bold().FontColor(Colors.Green.Darken4);
                    c.Item().Text("Base Persistida USD ($)").FontSize(7.2f).FontColor(Colors.Grey.Darken2);
                });

                row.ConstantItem(8);

                // Tarjeta 3: Promedio por Servicio
                row.RelativeItem().Border(0.8f).BorderColor(Colors.Purple.Lighten3).Background(Colors.Purple.Lighten5).Padding(6).Column(c =>
                {
                    c.Item().Text("PROMEDIO POR SERVICIO").FontSize(7f).Bold().FontColor(Colors.Purple.Darken3);
                    c.Item().PaddingTop(2).Text($"$ {data.PromedioPorServicio:N2}").FontSize(14).Bold().FontColor(Colors.Purple.Darken4);
                    c.Item().Text("Rendimiento por Actividad").FontSize(7.2f).FontColor(Colors.Grey.Darken2);
                });
            });
        }

        private static void ComponerTablaHonorariosMedicos(ColumnDescriptor column, ReporteHonorariosMedicosPdfDto data)
        {
            if (data.Medicos == null || data.Medicos.Count == 0)
            {
                column.Item().PaddingVertical(20).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Background(Colors.Grey.Lighten5).Padding(15).Column(c =>
                {
                    c.Item().Text(t => { t.AlignCenter(); t.Span("NO SE REGISTRÓ ACTIVIDAD MÉDICA EN EL PERÍODO SELECCIONADO").FontSize(9).Bold().FontColor(Colors.Grey.Darken1); });
                    c.Item().Text(t => { t.AlignCenter(); t.Span("No existen citas atendidas ni servicios técnicos facturados con honorarios asignados entre las fechas consultadas.").FontSize(7.5f).FontColor(Colors.Grey.Medium); });
                });
                return;
            }

            column.Item().PaddingBottom(12).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(24);  // N°
                    columns.RelativeColumn(3);   // Médico
                    columns.RelativeColumn(2);   // Especialidad
                    columns.RelativeColumn(3);   // Desglose Categorías
                    columns.ConstantColumn(60);  // Cant. Servicios
                    columns.ConstantColumn(80);  // Monto USD
                });

                table.Header(header =>
                {
                    header.Cell().Element(HeaderStyle).Text(t => { t.AlignCenter(); t.Span("N°"); });
                    header.Cell().Element(HeaderStyle).Text("MÉDICO PROFESIONAL");
                    header.Cell().Element(HeaderStyle).Text("ESPECIALIDAD");
                    header.Cell().Element(HeaderStyle).Text("DESGLOSE POR CATEGORÍA");
                    header.Cell().Element(HeaderStyle).Text(t => { t.AlignCenter(); t.Span("SERVICIOS"); });
                    header.Cell().Element(HeaderStyle).Text(t => { t.AlignRight(); t.Span("MONTO A PAGAR"); });

                    static IContainer HeaderStyle(IContainer container) => container
                        .Background(Colors.Blue.Darken4)
                        .PaddingVertical(4)
                        .PaddingHorizontal(4)
                        .DefaultTextStyle(x => x.SemiBold().FontSize(7.5f).FontColor(Colors.White));
                });

                int index = 1;
                foreach (var med in data.Medicos)
                {
                    var isEven = index % 2 == 0;
                    var bg = isEven ? Colors.Grey.Lighten4 : Colors.White;

                    table.Cell().Element(c => CellStyle(c, bg)).Text(t => { t.AlignCenter(); t.Span($"{index}"); });

                    table.Cell().Element(c => CellStyle(c, bg)).Column(c =>
                    {
                        c.Item().Text(med.MedicoNombre).Bold().FontSize(8f).FontColor(Colors.Blue.Darken4);
                        var idCorto = med.MedicoId != Guid.Empty ? med.MedicoId.ToString()[..8].ToUpperInvariant() : "N/D";
                        c.Item().Text($"ID: {idCorto}").FontSize(6.5f).FontColor(Colors.Grey.Darken1);
                    });

                    table.Cell().Element(c => CellStyle(c, bg)).Text(!string.IsNullOrWhiteSpace(med.Especialidad) ? med.Especialidad : "Medicina General").FontSize(7.5f);

                    table.Cell().Element(c => CellStyle(c, bg)).Column(c =>
                    {
                        if (med.Desglose != null && med.Desglose.Count > 0)
                        {
                            foreach (var d in med.Desglose)
                            {
                                c.Item().Text($"{d.Categoria}: {d.Cantidad}  •  $ {d.Total:N2}").FontSize(7f).FontColor(Colors.Grey.Darken3);
                            }
                        }
                        else
                        {
                            c.Item().Text("Honorarios Generales").FontSize(7f).FontColor(Colors.Grey.Medium);
                        }
                    });

                    table.Cell().Element(c => CellStyle(c, bg)).Text(t => { t.AlignCenter(); t.Span($"{med.CantidadServicios}").Bold().FontSize(8f); });
                    table.Cell().Element(c => CellStyle(c, bg)).Text(t => { t.AlignRight(); t.Span($"$ {med.TotalHonorarios:N2}").Bold().FontSize(8.5f).FontColor(Colors.Green.Darken3); });

                    index++;

                    static IContainer CellStyle(IContainer container, string background) => container
                        .Background(background)
                        .BorderBottom(0.5f)
                        .BorderColor(Colors.Grey.Lighten2)
                        .PaddingVertical(3.5f)
                        .PaddingHorizontal(4);
                }

                // Fila Totalizadora
                table.Cell().ColumnSpan(4).Background(Colors.Blue.Lighten5).BorderTop(1.5f).BorderColor(Colors.Blue.Darken4).PaddingVertical(4).PaddingHorizontal(4).Text(t => { t.AlignRight(); t.Span("TOTAL GENERAL CONSOLIDADO:").Bold().FontSize(8f).FontColor(Colors.Blue.Darken4); });
                table.Cell().Background(Colors.Blue.Lighten5).BorderTop(1.5f).BorderColor(Colors.Blue.Darken4).PaddingVertical(4).PaddingHorizontal(4).Text(t => { t.AlignCenter(); t.Span($"{data.TotalServicios}").Bold().FontSize(8.5f).FontColor(Colors.Blue.Darken4); });
                table.Cell().Background(Colors.Blue.Lighten5).BorderTop(1.5f).BorderColor(Colors.Blue.Darken4).PaddingVertical(4).PaddingHorizontal(4).Text(t => { t.AlignRight(); t.Span($"$ {data.TotalHonorariosAcumulados:N2}").Bold().FontSize(9f).FontColor(Colors.Green.Darken4); });
            });
        }

        private static void ComponerDetalleServiciosIndividual(ColumnDescriptor column, DoctorHonorariumSummaryDto medico)
        {
            column.Item().PaddingBottom(12).Column(c =>
            {
                c.Item().PaddingBottom(4).Text("DETALLE DE SERVICIOS Y PACIENTES ATENDIDOS").Bold().FontSize(8.5f).FontColor(Colors.Blue.Darken4);
                c.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.ConstantColumn(82);  // Fecha
                        columns.RelativeColumn(2.5f); // Paciente
                        columns.ConstantColumn(65);  // C.I.
                        columns.RelativeColumn(3f);  // Servicio
                        columns.ConstantColumn(65);  // Categoría
                        columns.ConstantColumn(70);  // Honorario ($)
                    });

                    table.Header(header =>
                    {
                        header.Cell().Element(HeaderStyle).Text("FECHA");
                        header.Cell().Element(HeaderStyle).Text("PACIENTE");
                        header.Cell().Element(HeaderStyle).Text("C.I.");
                        header.Cell().Element(HeaderStyle).Text("DESCRIPCIÓN DEL SERVICIO");
                        header.Cell().Element(HeaderStyle).Text(t => { t.AlignCenter(); t.Span("CATEGORÍA"); });
                        header.Cell().Element(HeaderStyle).Text(t => { t.AlignRight(); t.Span("HONORARIO ($)"); });

                        static IContainer HeaderStyle(IContainer container) => container
                            .Background(Colors.Grey.Darken3)
                            .PaddingVertical(3.5f)
                            .PaddingHorizontal(4)
                            .DefaultTextStyle(x => x.SemiBold().FontSize(7f).FontColor(Colors.White));
                    });

                    int idx = 0;
                    foreach (var det in medico.Detalles)
                    {
                        var bg = idx % 2 == 1 ? Colors.Grey.Lighten5 : Colors.White;
                        var fechaLocal = VenezuelaTimeHelper.ToVenezuelaTime(det.Fecha);

                        table.Cell().Element(cell => CellStyle(cell, bg)).Text($"{fechaLocal:dd/MM/yyyy HH:mm}").FontSize(6.8f);
                        table.Cell().Element(cell => CellStyle(cell, bg)).Text(det.PacienteNombre).FontSize(7f).SemiBold();
                        table.Cell().Element(cell => CellStyle(cell, bg)).Text(det.PacienteCedula).FontSize(7f);
                        table.Cell().Element(cell => CellStyle(cell, bg)).Text(det.Descripcion).FontSize(7f);
                        table.Cell().Element(cell => CellStyle(cell, bg)).Text(t => { t.AlignCenter(); t.Span(det.Categoria).FontSize(6.8f); });
                        table.Cell().Element(cell => CellStyle(cell, bg)).Text(t => { t.AlignRight(); t.Span($"$ {det.MontoHonorario:N2}").Bold().FontSize(7.2f).FontColor(Colors.Green.Darken3); });
                        idx++;

                        static IContainer CellStyle(IContainer container, string background) => container
                            .Background(background)
                            .BorderBottom(0.5f)
                            .BorderColor(Colors.Grey.Lighten3)
                            .PaddingVertical(2.5f)
                            .PaddingHorizontal(4);
                    }
                });
            });
        }

        private static void ComponerFirmasAuditoriaHonorarios(ColumnDescriptor column, ReporteHonorariosMedicosPdfDto data)
        {
            column.Item().PaddingTop(25).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
                    c.Item().PaddingTop(4).Text(t => { t.AlignCenter(); t.Span("ELABORADO POR / CONTABILIDAD").FontSize(7.5f).Bold(); });
                    c.Item().Text(t => { t.AlignCenter(); t.Span("Firma y Sello Administrativo").FontSize(6.8f).FontColor(Colors.Grey.Darken1); });
                });

                row.ConstantItem(25);

                row.RelativeItem().Column(c =>
                {
                    c.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
                    c.Item().PaddingTop(4).Text(t => { t.AlignCenter(); t.Span("REVISADO POR / ADMINISTRACIÓN").FontSize(7.5f).Bold(); });
                    c.Item().Text(t => { t.AlignCenter(); t.Span("Auditoría Interna de Pagos").FontSize(6.8f).FontColor(Colors.Grey.Darken1); });
                });

                row.ConstantItem(25);

                if (data.EsIndividual && data.Medicos.Count == 1)
                {
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
                        c.Item().PaddingTop(4).Text(t => { t.AlignCenter(); t.Span("RECIBIDO CONFORME / MÉDICO").FontSize(7.5f).Bold(); });
                        c.Item().Text(t => { t.AlignCenter(); t.Span(data.Medicos[0].MedicoNombre).FontSize(6.8f).FontColor(Colors.Grey.Darken1); });
                    });
                }
                else
                {
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
                        c.Item().PaddingTop(4).Text(t => { t.AlignCenter(); t.Span("APROBADO POR / GERENCIA GENERAL").FontSize(7.5f).Bold(); });
                        c.Item().Text(t => { t.AlignCenter(); t.Span("Dirección Médica y Finanzas").FontSize(6.8f).FontColor(Colors.Grey.Darken1); });
                    });
                }
            });
        }

        public byte[] GenerarReporteInventarioPdf(ReporteInventarioPdfDto data, string? logoBase64 = null)
        {
            return ConstruirDocumentoReporteInventario(data, logoBase64).GeneratePdf();
        }

        public IDocument ConstruirDocumentoReporteInventario(ReporteInventarioPdfDto data, string? logoBase64 = null)
        {
            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(1.2f, Unit.Centimetre);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(8f).FontFamily(Fonts.Verdana).FontColor(Colors.Grey.Darken4));

                    page.Header().Row(row => ComponerHeaderReporteInventario(row, data, logoBase64));

                    page.Content().PaddingVertical(8).Column(column =>
                    {
                        ComponerMetricasInventario(column, data);
                        ComponerTablaReporteInventario(column, data);
                    });

                    page.Footer().Row(row =>
                    {
                        row.RelativeItem().Text(t =>
                        {
                            t.Span($"{ClinicaNombre} • Sistema Sat Hospitalario • Control de Inventario y Divisiones")
                             .FontSize(7f).FontColor(Colors.Grey.Medium);
                        });
                        row.RelativeItem().Text(t =>
                        {
                            t.AlignRight();
                            t.Span("Página ").FontSize(7.5f);
                            t.CurrentPageNumber().FontSize(7.5f);
                            t.Span(" de ").FontSize(7.5f);
                            t.TotalPages().FontSize(7.5f);
                        });
                    });
                });
            });
        }

        private static void ComponerHeaderReporteInventario(RowDescriptor row, ReporteInventarioPdfDto data, string? logoBase64)
        {
            row.RelativeItem().Column(col =>
            {
                var imageBytes = TryGetLogoBytes(logoBase64);
                if (imageBytes != null)
                {
                    col.Item().PaddingBottom(3).AlignLeft().Height(38).Image(imageBytes).FitHeight();
                }

                col.Item().Text("REPORTE DE INVENTARIO").FontSize(15).Bold().FontColor(Colors.Blue.Darken4);
                col.Item().Text($"SEDE: {data.SedeFiltro.ToUpperInvariant()}  •  DIVISIÓN: {data.CategoriaFiltro.ToUpperInvariant()}")
                    .FontSize(8f).SemiBold().FontColor(Colors.Grey.Darken2);
                string filtroExistencia;
                if (data.SoloDiferentesDeCero)
                {
                    filtroExistencia = "Solo insumos con stock diferente de 0 (≠ 0)";
                }
                else if (data.SoloConExistencia)
                {
                    filtroExistencia = "Solo insumos con existencia (> 0)";
                }
                else
                {
                    filtroExistencia = "Todos los insumos registrados";
                }
                var filtroBusqueda = !string.IsNullOrWhiteSpace(data.Busqueda) ? $"  •  Búsqueda: \"{data.Busqueda}\"" : string.Empty;
                col.Item().PaddingTop(2).Text($"{filtroExistencia}{filtroBusqueda}").FontSize(7.2f).FontColor(Colors.Grey.Darken1);
            });

            row.RelativeItem().Column(col =>
            {
                var fechaLocal = VenezuelaTimeHelper.ToVenezuelaTime(data.FechaEmision);
                col.Item().Text(t => { t.AlignRight(); t.Span(ClinicaNombre).FontSize(9.5f).Bold().FontColor(Colors.Blue.Darken4); });
                col.Item().Text(t => { t.AlignRight(); t.Span(ClinicaRif).FontSize(8f).Bold(); });
                col.Item().Text(t => { t.AlignRight(); t.Span(ClinicaDireccion).FontSize(7f).FontColor(Colors.Grey.Medium); });
                col.Item().PaddingTop(3).Text(t => { t.AlignRight(); t.Span($"Fecha de Emisión: {fechaLocal:dd/MM/yyyy HH:mm}").FontSize(7.8f).SemiBold(); });
            });
        }

        private static void ComponerMetricasInventario(ColumnDescriptor column, ReporteInventarioPdfDto data)
        {
            column.Item().PaddingBottom(8).Row(row =>
            {
                row.RelativeItem().Border(0.8f).BorderColor(Colors.Blue.Lighten3).Background(Colors.Blue.Lighten5).Padding(6).Column(c =>
                {
                    c.Item().Text("TOTAL INSUMOS").FontSize(7f).Bold().FontColor(Colors.Blue.Darken3);
                    c.Item().PaddingTop(2).Text($"{data.TotalItems}").FontSize(13).Bold().FontColor(Colors.Blue.Darken4);
                    c.Item().Text($"Disponibles: {data.ItemsDisponibles} | Stock Bajo: {data.ItemsStockBajo}").FontSize(6.8f).FontColor(Colors.Grey.Darken2);
                });

                row.ConstantItem(8);

                row.RelativeItem().Border(0.8f).BorderColor(Colors.Red.Lighten3).Background(Colors.Red.Lighten5).Padding(6).Column(c =>
                {
                    c.Item().Text("INSUMOS AGOTADOS").FontSize(7f).Bold().FontColor(Colors.Red.Darken3);
                    c.Item().PaddingTop(2).Text($"{data.ItemsAgotados}").FontSize(13).Bold().FontColor(Colors.Red.Darken4);
                    c.Item().Text("Existencia <= 0").FontSize(6.8f).FontColor(Colors.Grey.Darken2);
                });

                row.ConstantItem(8);

                row.RelativeItem().Border(0.8f).BorderColor(Colors.Green.Lighten3).Background(Colors.Green.Lighten5).Padding(6).Column(c =>
                {
                    c.Item().Text("VALOR TOTAL INVENTARIO").FontSize(7f).Bold().FontColor(Colors.Green.Darken3);
                    c.Item().PaddingTop(2).Text($"$ {data.ValorTotalUSD:N2}").FontSize(13).Bold().FontColor(Colors.Green.Darken4);
                    c.Item().Text("Valoración USD ($)").FontSize(6.8f).FontColor(Colors.Grey.Darken2);
                });
            });
        }

        private static void ComponerTablaReporteInventario(ColumnDescriptor column, ReporteInventarioPdfDto data)
        {
            if (data.Items == null || data.Items.Count == 0)
            {
                column.Item().PaddingTop(12).Border(1).BorderColor(Colors.Grey.Lighten2).Padding(16).Column(c =>
                {
                    c.Item().Text(t => { t.AlignCenter(); t.Span("No existen insumos que coincidan con los filtros seleccionados.").FontSize(8f).FontColor(Colors.Grey.Medium); });
                });
                return;
            }

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(52);   // Código
                    columns.ConstantColumn(56);   // Cód. Maestro
                    columns.RelativeColumn(2.2f); // Insumo
                    columns.RelativeColumn(1.3f); // División
                    columns.RelativeColumn(1.2f); // Sede
                    columns.ConstantColumn(40);   // Unidad
                    columns.ConstantColumn(44);   // Stock
                    columns.ConstantColumn(46);   // Stock Mín.
                    columns.ConstantColumn(52);   // Costo USD
                    columns.ConstantColumn(58);   // Valor USD
                    columns.ConstantColumn(54);   // Estado
                });

                table.Header(header =>
                {
                    header.Cell().Element(HeaderStyle).Text("CÓDIGO");
                    header.Cell().Element(HeaderStyle).Text("CÓD. MAESTRO");
                    header.Cell().Element(HeaderStyle).Text("INSUMO / MATERIAL");
                    header.Cell().Element(HeaderStyle).Text("DIVISIÓN");
                    header.Cell().Element(HeaderStyle).Text("SEDE");
                    header.Cell().Element(HeaderStyle).Text(t => { t.AlignCenter(); t.Span("UNIDAD"); });
                    header.Cell().Element(HeaderStyle).Text(t => { t.AlignRight(); t.Span("STOCK"); });
                    header.Cell().Element(HeaderStyle).Text(t => { t.AlignRight(); t.Span("STOCK MÍN."); });
                    header.Cell().Element(HeaderStyle).Text(t => { t.AlignRight(); t.Span("COSTO ($)"); });
                    header.Cell().Element(HeaderStyle).Text(t => { t.AlignRight(); t.Span("VALOR ($)"); });
                    header.Cell().Element(HeaderStyle).Text(t => { t.AlignCenter(); t.Span("ESTADO"); });

                    static IContainer HeaderStyle(IContainer container) => container
                        .Background(Colors.Blue.Darken4)
                        .PaddingVertical(3.5f)
                        .PaddingHorizontal(3)
                        .DefaultTextStyle(x => x.SemiBold().FontSize(6.8f).FontColor(Colors.White));
                });

                int idx = 0;
                foreach (var item in data.Items)
                {
                    var bg = idx % 2 == 1 ? Colors.Grey.Lighten4 : Colors.White;

                    table.Cell().Element(c => CellStyle(c, bg)).Text(item.Codigo).FontSize(6.8f).SemiBold();
                    table.Cell().Element(c => CellStyle(c, bg)).Text(item.CodigoMaestroServicios).FontSize(6.6f).FontColor(Colors.Blue.Darken2);
                    table.Cell().Element(c => CellStyle(c, bg)).Text(item.Nombre).FontSize(7f);
                    table.Cell().Element(c => CellStyle(c, bg)).Text(item.Categoria).FontSize(6.6f);
                    table.Cell().Element(c => CellStyle(c, bg)).Text(item.SedeNombre).FontSize(6.6f);
                    table.Cell().Element(c => CellStyle(c, bg)).Text(t => { t.AlignCenter(); t.Span(item.UnidadMedida).FontSize(6.6f); });
                    table.Cell().Element(c => CellStyle(c, bg)).Text(t => { t.AlignRight(); t.Span($"{item.StockActual:N2}").FontSize(7f).Bold(); });
                    table.Cell().Element(c => CellStyle(c, bg)).Text(t => { t.AlignRight(); t.Span($"{item.StockMinimo:N2}").FontSize(6.8f).FontColor(Colors.Grey.Darken2); });
                    table.Cell().Element(c => CellStyle(c, bg)).Text(t => { t.AlignRight(); t.Span($"$ {item.CostoUnitarioUSD:N2}").FontSize(6.8f); });
                    table.Cell().Element(c => CellStyle(c, bg)).Text(t => { t.AlignRight(); t.Span($"$ {item.ValorTotalUSD:N2}").FontSize(7f).SemiBold().FontColor(Colors.Green.Darken3); });
                    table.Cell().Element(c => CellStyle(c, bg)).Text(t => { t.AlignCenter(); t.Span(item.Estado).FontSize(6.5f).Bold(); });

                    idx++;

                    static IContainer CellStyle(IContainer container, string background) => container
                        .Background(background)
                        .BorderBottom(0.5f)
                        .BorderColor(Colors.Grey.Lighten2)
                        .PaddingVertical(2.5f)
                        .PaddingHorizontal(3);
                }

                table.Cell().ColumnSpan(9).Background(Colors.Blue.Lighten5).BorderTop(1.5f).BorderColor(Colors.Blue.Darken4).PaddingVertical(4).PaddingHorizontal(4)
                    .Text(t => { t.AlignRight(); t.Span("VALOR TOTAL INVENTARIO:").Bold().FontSize(7.8f).FontColor(Colors.Blue.Darken4); });
                table.Cell().Background(Colors.Blue.Lighten5).BorderTop(1.5f).BorderColor(Colors.Blue.Darken4).PaddingVertical(4).PaddingHorizontal(4)
                    .Text(t => { t.AlignRight(); t.Span($"$ {data.ValorTotalUSD:N2}").Bold().FontSize(8.2f).FontColor(Colors.Green.Darken4); });
                table.Cell().Background(Colors.Blue.Lighten5).BorderTop(1.5f).BorderColor(Colors.Blue.Darken4).PaddingVertical(4).PaddingHorizontal(4)
                    .Text(t => { t.AlignCenter(); t.Span($"{data.TotalItems} ítems").FontSize(7f).SemiBold(); });
            });
        }

        public byte[] GenerarLiquidacionLotePdf(LiquidacionLotePdfDto data, string? logoBase64 = null)
        {
            return ConstruirDocumentoLiquidacionLote(data, logoBase64 ?? data.LogoBase64).GeneratePdf();
        }

        public IDocument ConstruirDocumentoLiquidacionLote(LiquidacionLotePdfDto data, string? logoBase64 = null)
        {
            var veCulture = new CultureInfo("es-VE");
            var fechaLocal = VenezuelaTimeHelper.ToVenezuelaTime(data.FechaLiquidacion);

            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.Letter);
                    page.Margin(1.4f, Unit.Centimetre);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily(Fonts.Verdana));

                    page.Header().Column(header =>
                    {
                        header.Item().Row(row =>
                        {
                            var logoBytes = TryGetLogoBytes(logoBase64);
                            if (logoBytes != null)
                            {
                                row.ConstantItem(64).AlignMiddle().PaddingRight(8).Image(logoBytes).FitArea();
                            }

                            row.RelativeItem().Column(col =>
                            {
                                col.Item().Text(ClinicaNombre).Bold().FontSize(10.5f).FontColor(Colors.Blue.Darken4);
                                col.Item().Text(ClinicaRif).SemiBold().FontSize(8f).FontColor(Colors.Grey.Darken2);
                                col.Item().Text(ClinicaDireccion).FontSize(7f).FontColor(Colors.Grey.Darken1);
                            });

                            row.ConstantItem(175).Border(1).BorderColor(Colors.Blue.Darken4).Background(Colors.Blue.Lighten5).Padding(6).Column(box =>
                            {
                                box.Item().AlignCenter().Text("RELACIÓN DE PAGO AGRUPADO").Bold().FontSize(7.5f).FontColor(Colors.Blue.Darken4);
                                box.Item().AlignCenter().PaddingTop(2).Text(data.CodigoLote).Bold().FontSize(10.5f).FontColor(Colors.Blue.Darken3);
                                box.Item().AlignCenter().PaddingTop(2).Text($"Fecha: {fechaLocal:dd/MM/yyyy HH:mm}").FontSize(7f).FontColor(Colors.Grey.Darken2);
                                if (data.Anulado)
                                {
                                    box.Item().AlignCenter().PaddingTop(2).Text("ANULADO").Bold().FontSize(8f).FontColor(Colors.Red.Darken2);
                                }
                            });
                        });

                        header.Item().PaddingTop(6).LineHorizontal(1.2f).LineColor(Colors.Blue.Darken4);
                    });

                    page.Content().PaddingVertical(8).Column(col =>
                    {
                        col.Spacing(8);

                        // Bloque de datos del pagador y cartera
                        col.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten1).Background(Colors.Grey.Lighten4).Padding(7).Row(r =>
                        {
                            r.RelativeItem().Column(c =>
                            {
                                c.Item().Text(t =>
                                {
                                    t.Span("PAGADOR / TITULAR: ").Bold().FontSize(7.8f).FontColor(Colors.Blue.Darken4);
                                    t.Span(data.NombrePagador).FontSize(8.2f);
                                });
                                if (!string.IsNullOrWhiteSpace(data.IdentificacionPagador))
                                {
                                    c.Item().PaddingTop(2).Text(t =>
                                    {
                                        t.Span("C.I. / RIF: ").Bold().FontSize(7.8f).FontColor(Colors.Blue.Darken4);
                                        t.Span(data.IdentificacionPagador).FontSize(8f);
                                    });
                                }
                                if (!string.IsNullOrWhiteSpace(data.Observaciones))
                                {
                                    c.Item().PaddingTop(2).Text(t =>
                                    {
                                        t.Span("OBSERVACIONES: ").Bold().FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                                        t.Span(data.Observaciones).FontSize(7.5f);
                                    });
                                }
                            });

                            r.ConstantItem(180).Column(c =>
                            {
                                c.Item().Text(t =>
                                {
                                    t.Span("CARTERA: ").Bold().FontSize(7.5f).FontColor(Colors.Blue.Darken4);
                                    t.Span(data.EsTasaFija ? "CxC Tasa Fija (Bs.)" : "CxC Estándar").FontSize(7.8f);
                                });
                                c.Item().PaddingTop(2).Text(t =>
                                {
                                    t.Span("AGRUPACIÓN: ").Bold().FontSize(7.5f).FontColor(Colors.Blue.Darken4);
                                    t.Span(data.TipoAgrupacion).FontSize(7.8f);
                                });
                                c.Item().PaddingTop(2).Text(t =>
                                {
                                    t.Span("CUENTAS RELACIONADAS: ").Bold().FontSize(7.5f).FontColor(Colors.Blue.Darken4);
                                    t.Span($"{data.CantidadCuentas}").Bold().FontSize(8f);
                                });
                            });
                        });

                        // 1. Tabla de Cuentas / Recibos Relacionados (Estricto Bs. - Regla 21)
                        col.Item().Text("1. RELACIÓN DE CUENTAS Y RECIBOS LIQUIDADOS").Bold().FontSize(8.5f).FontColor(Colors.Blue.Darken4);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(58);  // Fecha
                                cols.ConstantColumn(72);  // Recibo
                                cols.RelativeColumn(1.4f); // Paciente / Concepto
                                cols.ConstantColumn(68);  // Convenio
                                cols.ConstantColumn(80);  // Aplicado Bs
                                cols.ConstantColumn(72);  // Saldo Rest. Bs
                                cols.ConstantColumn(55);  // Estado
                            });

                            table.Header(h =>
                            {
                                h.Cell().Element(HeaderCell).Text("FECHA");
                                h.Cell().Element(HeaderCell).Text("RECIBO");
                                h.Cell().Element(HeaderCell).Text("PACIENTE / CONCEPTO");
                                h.Cell().Element(HeaderCell).Text("CONVENIO");
                                h.Cell().Element(HeaderCell).Text(t => { t.AlignRight(); t.Span("APLICADO (Bs.)"); });
                                h.Cell().Element(HeaderCell).Text(t => { t.AlignRight(); t.Span("SALDO (Bs.)"); });
                                h.Cell().Element(HeaderCell).Text(t => { t.AlignCenter(); t.Span("ESTADO"); });

                                static IContainer HeaderCell(IContainer c) => c
                                    .Background(Colors.Blue.Darken4)
                                    .PaddingVertical(4)
                                    .PaddingHorizontal(3)
                                    .DefaultTextStyle(x => x.SemiBold().FontSize(7f).FontColor(Colors.White));
                            });

                            int idx = 0;
                            foreach (var item in data.Cuentas)
                            {
                                var bg = idx % 2 == 1 ? Colors.Grey.Lighten4 : Colors.White;
                                var fEmision = VenezuelaTimeHelper.ToVenezuelaTime(item.FechaEmision);

                                table.Cell().Element(c => BodyCell(c, bg)).Text($"{fEmision:dd/MM/yyyy}").FontSize(7f);
                                table.Cell().Element(c => BodyCell(c, bg)).Text(item.NumeroRecibo).FontSize(7f).SemiBold();
                                table.Cell().Element(c => BodyCell(c, bg)).Column(cc =>
                                {
                                    cc.Item().Text($"{item.PacienteNombre} ({item.PacienteCedula})").FontSize(7f).SemiBold();
                                    cc.Item().Text(item.ConceptoResumen).FontSize(6.5f).FontColor(Colors.Grey.Darken2);
                                });
                                table.Cell().Element(c => BodyCell(c, bg)).Text(item.SeguroNombre).FontSize(6.8f);
                                table.Cell().Element(c => BodyCell(c, bg)).Text(t =>
                                {
                                    t.AlignRight();
                                    t.Span($"Bs. {item.MontoAplicadoBs.ToString("N2", veCulture)}").FontSize(7.2f).Bold().FontColor(Colors.Green.Darken3);
                                });
                                table.Cell().Element(c => BodyCell(c, bg)).Text(t =>
                                {
                                    t.AlignRight();
                                    t.Span($"Bs. {item.SaldoRestanteBs.ToString("N2", veCulture)}").FontSize(7f);
                                });
                                table.Cell().Element(c => BodyCell(c, bg)).Text(t =>
                                {
                                    t.AlignCenter();
                                    t.Span(item.EstadoFinal.ToUpperInvariant()).FontSize(6.6f).Bold();
                                });

                                idx++;

                                static IContainer BodyCell(IContainer c, string background) => c
                                    .Background(background)
                                    .BorderBottom(0.5f)
                                    .BorderColor(Colors.Grey.Lighten2)
                                    .PaddingVertical(3)
                                    .PaddingHorizontal(3);
                            }

                            table.Cell().ColumnSpan(4).Background(Colors.Blue.Lighten5).BorderTop(1.2f).BorderColor(Colors.Blue.Darken4).Padding(4)
                                .Text(t => { t.AlignRight(); t.Span("TOTAL APLICADO EN LOTE:").Bold().FontSize(8f).FontColor(Colors.Blue.Darken4); });
                            table.Cell().Background(Colors.Blue.Lighten5).BorderTop(1.2f).BorderColor(Colors.Blue.Darken4).Padding(4)
                                .Text(t => { t.AlignRight(); t.Span($"Bs. {data.MontoTotalAplicadoBs.ToString("N2", veCulture)}").Bold().FontSize(8.5f).FontColor(Colors.Blue.Darken4); });
                            table.Cell().ColumnSpan(2).Background(Colors.Blue.Lighten5).BorderTop(1.2f).BorderColor(Colors.Blue.Darken4).Padding(4)
                                .Text(t => { t.AlignCenter(); t.Span($"{data.Cuentas.Count} cuenta(s)").FontSize(7f).SemiBold(); });
                        });

                        // 2. Tabla de Instrumentos de Pago Recibidos (Estricto Bs. - Regla 21)
                        col.Item().PaddingTop(4).Text("2. INSTRUMENTOS DE PAGO RECIBIDOS").Bold().FontSize(8.5f).FontColor(Colors.Blue.Darken4);
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(1.5f); // Método
                                cols.RelativeColumn(1.2f); // Referencia
                                cols.ConstantColumn(85);   // Tasa Ref
                                cols.ConstantColumn(105);  // Monto Bs
                            });

                            table.Header(h =>
                            {
                                h.Cell().Element(HCell).Text("MÉTODO DE PAGO");
                                h.Cell().Element(HCell).Text("REFERENCIA BANCARIA");
                                h.Cell().Element(HCell).Text(t => { t.AlignRight(); t.Span("TASA REF. (Bs.)"); });
                                h.Cell().Element(HCell).Text(t => { t.AlignRight(); t.Span("MONTO RECIBIDO (Bs.)"); });

                                static IContainer HCell(IContainer c) => c
                                    .Background(Colors.Grey.Darken3)
                                    .PaddingVertical(3.5f)
                                    .PaddingHorizontal(4)
                                    .DefaultTextStyle(x => x.SemiBold().FontSize(7f).FontColor(Colors.White));
                            });

                            foreach (var inst in data.Instrumentos)
                            {
                                table.Cell().Element(ICell).Text(inst.MetodoPagoNombre).FontSize(7.5f).SemiBold();
                                table.Cell().Element(ICell).Text(inst.ReferenciaBancaria).FontSize(7.5f);
                                table.Cell().Element(ICell).Text(t => { t.AlignRight(); t.Span(inst.TasaCambioAplicada.ToString("N4", veCulture)).FontSize(7.2f); });
                                table.Cell().Element(ICell).Text(t => { t.AlignRight(); t.Span($"Bs. {inst.MontoBs.ToString("N2", veCulture)}").FontSize(7.8f).Bold(); });

                                static IContainer ICell(IContainer c) => c
                                    .BorderBottom(0.5f)
                                    .BorderColor(Colors.Grey.Lighten2)
                                    .PaddingVertical(3)
                                    .PaddingHorizontal(4);
                            }
                        });

                        // Bloque de firmas
                        col.Item().PaddingTop(24).Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
                                c.Item().PaddingTop(4).Text(t => { t.AlignCenter(); t.Span("RECIBIDO POR / ADMINISTRACIÓN").FontSize(7.5f).Bold(); });
                                if (!string.IsNullOrWhiteSpace(data.UsuarioOperador))
                                {
                                    c.Item().Text(t => { t.AlignCenter(); t.Span(data.UsuarioOperador).FontSize(7f).FontColor(Colors.Grey.Darken1); });
                                }
                                c.Item().Text(t => { t.AlignCenter(); t.Span(ClinicaNombre).FontSize(6.5f).FontColor(Colors.Grey.Medium); });
                            });

                            row.ConstantItem(40);

                            row.RelativeItem().Column(c =>
                            {
                                c.Item().LineHorizontal(0.5f).LineColor(Colors.Grey.Darken1);
                                c.Item().PaddingTop(4).Text(t => { t.AlignCenter(); t.Span("CONFORME CLIENTE / PAGADOR").FontSize(7.5f).Bold(); });
                                c.Item().Text(t => { t.AlignCenter(); t.Span(data.NombrePagador).FontSize(7.2f); });
                                if (!string.IsNullOrWhiteSpace(data.IdentificacionPagador))
                                {
                                    c.Item().Text(t => { t.AlignCenter(); t.Span($"C.I. / RIF: {data.IdentificacionPagador}").FontSize(6.8f).FontColor(Colors.Grey.Darken1); });
                                }
                            });
                        });
                    });

                    page.Footer().AlignCenter().Text(x =>
                    {
                        x.DefaultTextStyle(s => s.FontSize(7f).FontColor(Colors.Grey.Darken1));
                        x.Span($"Relación de Liquidación {data.CodigoLote} — Documento Administrativo — Página ");
                        x.CurrentPageNumber();
                        x.Span(" de ");
                        x.TotalPages();
                    });
                });
            });
        }
        public byte[] GenerarActaCierreCajaPdf(ActaCierreCajaPdfDto data)
        {
            var culture = new CultureInfo("es-VE");
            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(1.5f, Unit.Centimetre);
                    page.DefaultTextStyle(x => x.FontSize(8));
                    page.Header().Column(column =>
                    {
                        column.Item().Text(ClinicaNombre).FontSize(12).Bold().FontColor(Colors.Blue.Darken3);
                        column.Item().Text(ClinicaRif).FontSize(8).FontColor(Colors.Grey.Darken2);
                        column.Item().Text("ACTA FORMAL DE ARQUEO, CIERRE Y ENTREGA DE CAJA")
                            .FontSize(14).Bold().FontColor(Colors.Blue.Darken4);
                        column.Item().Text($"{data.NumeroActa}   |   Estado: {data.Estado}")
                            .FontSize(8).SemiBold();
                        column.Item().PaddingTop(5).LineHorizontal(1).LineColor(Colors.Blue.Darken2);
                    });
                    page.Content().PaddingVertical(10).Column(column =>
                    {
                        column.Spacing(7);
                        column.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(1);
                                cols.RelativeColumn(1);
                            });
                            table.Cell().Element(InfoCell).Text($"Cajero: {data.Usuario}");
                            table.Cell().Element(InfoCell).Text($"Sede: {data.Sede}");
                            table.Cell().Element(InfoCell).Text($"Fecha operativa: {data.FechaOperativa:dd/MM/yyyy}");
                            table.Cell().Element(InfoCell).Text($"Apertura: {data.FechaApertura:dd/MM/yyyy HH:mm}");
                            table.Cell().Element(InfoCell).Text($"Cierre: {(data.FechaCierre.HasValue ? data.FechaCierre.Value.ToString("dd/MM/yyyy HH:mm") : "—")}");
                            table.Cell().Element(InfoCell).Text($"Fondo inicial: USD {data.FondoInicialUsd.ToString("N2", culture)} / Bs. {data.FondoInicialBs.ToString("N2", culture)}");
                            static IContainer InfoCell(IContainer c) => c.Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5);
                        });

                        column.Item().Text("RESUMEN DEL ARQUEO").Bold().FontSize(10).FontColor(Colors.Blue.Darken3);
                        column.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(1);
                                cols.RelativeColumn(1);
                                cols.RelativeColumn(1);
                            });
                            table.Cell().Element(SummaryCell).Text($"Esperado USD: {data.TotalEsperadoBaseUsd.ToString("N2", culture)}");
                            table.Cell().Element(SummaryCell).Text($"Declarado USD: {data.TotalDeclaradoBaseUsd.ToString("N2", culture)}");
                            table.Cell().Element(SummaryCell).Text(t =>
                            {
                                t.Span($"Diferencia: USD {data.DiferenciaBaseUsd.ToString("N2", culture)}").Bold()
                                    .FontColor(data.DiferenciaBaseUsd < 0 ? Colors.Red.Darken2 : data.DiferenciaBaseUsd > 0 ? Colors.Green.Darken2 : Colors.Grey.Darken3);
                            });
                            static IContainer SummaryCell(IContainer c) => c.Background(Colors.Grey.Lighten4).Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(6);
                        });

                        column.Item().Text("EFECTIVO FÍSICO PARA BÓVEDA").Bold().FontSize(10).FontColor(Colors.Blue.Darken3);
                        column.Item().Text($"USD declarado: {data.EfectivoFisicoDeclaradoUsd.ToString("N2", culture)}     |     Bs. declarados: {data.EfectivoFisicoDeclaradoBs.ToString("N2", culture)}");
                        column.Item().Text($"Tasa de referencia al cierre: {data.TasaReferenciaCierre.ToString("N4", culture)} Bs./USD");

                        column.Item().Text("DECLARACIÓN POR MÉTODO, MONEDA Y BOLSILLO").Bold().FontSize(10).FontColor(Colors.Blue.Darken3);
                        column.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(1.15f);
                                cols.RelativeColumn(0.7f);
                                cols.RelativeColumn(1.6f);
                                cols.RelativeColumn(0.9f);
                                cols.RelativeColumn(0.9f);
                                cols.RelativeColumn(0.9f);
                            });
                            table.Header(h =>
                            {
                                h.Cell().Element(HeaderCell).Text("Bolsillo");
                                h.Cell().Element(HeaderCell).Text("Moneda");
                                h.Cell().Element(HeaderCell).Text("Método");
                                h.Cell().Element(HeaderCell).AlignRight().Text("Esperado");
                                h.Cell().Element(HeaderCell).AlignRight().Text("Declarado");
                                h.Cell().Element(HeaderCell).AlignRight().Text("Dif. USD");
                            });
                            foreach (var item in data.Metodos)
                            {
                                table.Cell().Element(DataCell).Text(item.CategoriaBolsillo);
                                table.Cell().Element(DataCell).Text(item.MonedaCodigo);
                                table.Cell().Element(DataCell).Text(item.Metodo);
                                table.Cell().Element(DataCell).AlignRight().Text(item.EsperadoOriginal.ToString("N2", culture));
                                table.Cell().Element(DataCell).AlignRight().Text(item.DeclaradoOriginal.ToString("N2", culture));
                                table.Cell().Element(DataCell).AlignRight().Text(item.DiferenciaBaseUsd.ToString("N2", culture));
                            }
                            static IContainer HeaderCell(IContainer c) => c.Background(Colors.Blue.Darken3).DefaultTextStyle(x => x.FontColor(Colors.White).Bold().FontSize(7)).Padding(4);
                            static IContainer DataCell(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3).PaddingHorizontal(4);
                        });

                        column.Item().Text("MOVIMIENTOS DEL TURNO").Bold().FontSize(10).FontColor(Colors.Blue.Darken3);
                        column.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(0.9f);
                                cols.RelativeColumn(0.8f);
                                cols.RelativeColumn(1.4f);
                                cols.RelativeColumn(1.1f);
                                cols.RelativeColumn(0.7f);
                                cols.RelativeColumn(0.8f);
                                cols.RelativeColumn(0.8f);
                            });
                            table.Header(h =>
                            {
                                h.Cell().Element(HeaderCell2).Text("Fecha");
                                h.Cell().Element(HeaderCell2).Text("Recibo");
                                h.Cell().Element(HeaderCell2).Text("Paciente");
                                h.Cell().Element(HeaderCell2).Text("Método");
                                h.Cell().Element(HeaderCell2).Text("Moneda");
                                h.Cell().Element(HeaderCell2).AlignRight().Text("Monto");
                                h.Cell().Element(HeaderCell2).AlignRight().Text("USD eq.");
                            });
                            foreach (var mov in data.Movimientos)
                            {
                                table.Cell().Element(MovementCell).Text(mov.Fecha.ToString("dd/MM HH:mm"));
                                table.Cell().Element(MovementCell).Text(mov.Recibo);
                                table.Cell().Element(MovementCell).Text(mov.Paciente);
                                table.Cell().Element(MovementCell).Text($"{mov.Metodo}{(mov.EsVuelto ? " (VUELTO)" : string.Empty)}{(mov.Anulado ? " (ANULADO)" : string.Empty)}");
                                table.Cell().Element(MovementCell).Text(mov.MonedaCodigo);
                                table.Cell().Element(MovementCell).AlignRight().Text(mov.MontoOriginal.ToString("N2", culture));
                                table.Cell().Element(MovementCell).AlignRight().Text(mov.EquivalenteUsd.ToString("N2", culture));
                            }
                            static IContainer HeaderCell2(IContainer c) => c.Background(Colors.Grey.Darken2).DefaultTextStyle(x => x.FontColor(Colors.White).Bold().FontSize(7)).Padding(4);
                            static IContainer MovementCell(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(2).PaddingHorizontal(3).DefaultTextStyle(x => x.FontSize(6.5f));
                        });

                        column.Item().Text("OBSERVACIONES / JUSTIFICACIÓN").Bold().FontSize(9).FontColor(Colors.Blue.Darken3);
                        column.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten2).MinHeight(35).Padding(6)
                            .Text(string.IsNullOrWhiteSpace(data.Observaciones) ? "Sin observaciones." : data.Observaciones);

                        column.Item().PaddingTop(22).Row(row =>
                        {
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().LineHorizontal(0.7f);
                                c.Item().AlignCenter().Text("ENTREGADO POR / CAJERO").Bold().FontSize(7);
                                c.Item().AlignCenter().Text(data.Usuario).FontSize(7);
                            });
                            row.ConstantItem(30);
                            row.RelativeItem().Column(c =>
                            {
                                c.Item().LineHorizontal(0.7f);
                                c.Item().AlignCenter().Text("RECIBIDO POR / ADMINISTRACIÓN").Bold().FontSize(7);
                                c.Item().AlignCenter().Text("Nombre y firma").FontSize(7);
                            });
                        });
                    });
                    page.Footer().AlignCenter().Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(7).FontColor(Colors.Grey.Darken2));
                        t.Span($"{data.NumeroActa} — Documento administrativo — Página ");
                        t.CurrentPageNumber();
                        t.Span(" de ");
                        t.TotalPages();
                    });
                });
            }).GeneratePdf();
        }

    }
}
