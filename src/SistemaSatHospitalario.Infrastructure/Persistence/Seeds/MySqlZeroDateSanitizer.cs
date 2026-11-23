using System.Collections.Generic;

namespace SistemaSatHospitalario.Infrastructure.Persistence.Seeds
{
    /// <summary>
    /// Utilidad especializada para sanear fechas cero ('0000-00-00 00:00:00' o '0000-00-00')
    /// heredadas de bases de datos MySQL legacy.
    /// 
    /// En MySQL 5.7+ y 8.0+, bajo los modos estrictos STRICT_TRANS_TABLES, NO_ZERO_DATE o NO_ZERO_IN_DATE,
    /// cualquier comparación directa contra una columna DATETIME como `WHERE Columna = '0000-00-00 00:00:00'`
    /// genera la excepción:
    ///   MySqlConnector.MySqlException (0x80004005): Incorrect datetime value: '0000-00-00 00:00:00' for column 'Columna' at row 1.
    /// 
    /// Para evitar que el motor intente parsear el literal como tipo DATETIME, se utiliza conversión a cadena:
    ///   WHERE CAST(Columna AS CHAR) LIKE '0000-00-00%'
    /// Lo cual garantiza compatibilidad universal sin violar las restricciones de modo estricto de MySQL.
    /// </summary>
    public static class MySqlZeroDateSanitizer
    {
        public static readonly IReadOnlyList<string> SanitizationStatements = new[]
        {
            "UPDATE CuentasServicios SET FechaCierre = NULL WHERE CAST(FechaCierre AS CHAR) LIKE '0000-00-00%';",
            "UPDATE CuentasServicios SET FechaValidacion = NULL WHERE CAST(FechaValidacion AS CHAR) LIKE '0000-00-00%';",
            "UPDATE CuentasServicios SET FechaAuditoria = NULL WHERE CAST(FechaAuditoria AS CHAR) LIKE '0000-00-00%';",
            "UPDATE PacientesAdmision SET FechaNacimiento = NULL WHERE CAST(FechaNacimiento AS CHAR) LIKE '0000-00-00%';",
            "UPDATE CajasDiarias SET FechaCierre = NULL WHERE CAST(FechaCierre AS CHAR) LIKE '0000-00-00%';",
            "UPDATE CuentasPorCobrar SET FechaAuditoria = NULL WHERE CAST(FechaAuditoria AS CHAR) LIKE '0000-00-00%';",
            "UPDATE CuentasPorCobrar SET FechaCompromiso = NULL WHERE CAST(FechaCompromiso AS CHAR) LIKE '0000-00-00%';",
            "UPDATE CuentasPorCobrar SET FechaVencimiento = NULL WHERE CAST(FechaVencimiento AS CHAR) LIKE '0000-00-00%';",
            "UPDATE OrdenesImagenes SET FechaProcesado = NULL WHERE CAST(FechaProcesado AS CHAR) LIKE '0000-00-00%';",
            "UPDATE OrdenesImagenes SET FechaValidacion = NULL WHERE CAST(FechaValidacion AS CHAR) LIKE '0000-00-00%';",
            "UPDATE Insumos SET FechaVencimiento = NULL WHERE CAST(FechaVencimiento AS CHAR) LIKE '0000-00-00%';",
            "UPDATE Insumos SET FechaInactivacion = NULL WHERE CAST(FechaInactivacion AS CHAR) LIKE '0000-00-00%';"
        };
    }
}
