using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace SistemaSatHospitalario.WebAPI.Infrastructure;

/// <summary>
/// Canonical closed catalogue for the eight planned read-only hospital query domains.
/// This catalogue is not exposed as an LLM tool until the corresponding API endpoint,
/// role checks, audit action and tests are implemented.
/// </summary>
public static class ChatAssistantQueryCatalog
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> QueryMap =
        new ReadOnlyDictionary<string, IReadOnlyList<string>>(
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["paciente_medico"] = new[]
                {
                    "medico_asignado_y_tratantes",
                    "consultas_recibidas",
                    "cirugias_y_equipo_quirurgico",
                    "estudios_e_interpretes",
                    "visitas_y_estancias"
                },
                ["paciente_finanzas"] = new[]
                {
                    "resumen_deuda_y_pagos",
                    "como_pago_detalle_metodos",
                    "cargos_facturados_detalle",
                    "carga_familiar_titular"
                },
                ["paciente_documentos"] = new[]
                {
                    "documentos_disponibles",
                    "descarga_pdf_documento"
                },
                ["inventario_total"] = new[]
                {
                    "stock_y_alertas",
                    "kardex_entradas_salidas",
                    "consumo_periodo",
                    "compras_y_proveedores",
                    "descartes_y_mermas",
                    "pedidos_intersede_y_reposicion",
                    "insumos_quirofano"
                },
                ["cxp_proveedores"] = new[]
                {
                    "deuda_proveedores",
                    "trazabilidad_factura_compra",
                    "pagos_a_proveedores_periodo"
                },
                ["facturacion_caja"] = new[]
                {
                    "ventas_periodo",
                    "items_de_factura",
                    "recaudacion_por_metodo_y_moneda",
                    "estado_cajas_y_cierres",
                    "cuentas_abiertas_en_piso",
                    "auditoria_anulaciones_y_cortesias"
                },
                ["cxc_seguros"] = new[]
                {
                    "cartera_pendiente_y_vencida",
                    "cxc_por_convenio_o_tasa_fija",
                    "compromisos_por_vencer"
                },
                ["medicos_operaciones"] = new[]
                {
                    "consultas_y_honorarios_medico",
                    "honorarios_sin_medico_o_pendientes",
                    "programacion_pabellon",
                    "estudios_imagenes_pendientes"
                }
            });

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Domains => QueryMap;

    public static IReadOnlyList<string> PatientDocumentTypes { get; } = Array.AsReadOnly(new[]
    {
        "cortes_cuenta",
        "recibos_emitidos",
        "compromisos_pago",
        "garantias",
        "conformidades_seguro",
        "lotes_cxc"
    });

    public static int TotalQueryCount => QueryMap.Values.Sum(queries => queries.Count);

    public static bool IsAllowed(string domain, string query) =>
        QueryMap.TryGetValue(domain, out var queries) &&
        queries.Contains(query, StringComparer.Ordinal);
}
