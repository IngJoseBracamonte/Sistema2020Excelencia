# Memoria de Arquitectura: Ordenamiento de Pacientes Activos y Resiliencia en Rutas de Inventario

## 1. Resumen Ejecutivo
Se implementó el ordenamiento determinista cronológico descendente (los más recientes primero) en las listas de pacientes activos del sistema (Enfermería y Cierre de Cuentas / Admisión), garantizando que el personal clínico visualice de forma inmediata los ingresos más recientes. Asimismo, se corrigió el error `404 Not Found` en la consulta de historial de reposiciones de inventario (`/api/Inventario/Reposicion/Historial`), habilitando compatibilidad dual en el controlador .NET WebAPI entre convenciones en español (`api/Inventario/Reposicion`) e inglés (`api/inventory/reposicion`).

---

## 2. Ordenamiento de Pacientes Activos (Más Recientes Primero)

### Diagnóstico
En la antesala clínica de Enfermería y Cierre de Cuenta, los pacientes activos se filtraban por área y criterios de búsqueda, pero no aplicaban un ordenamiento explícito por timestamp en la propiedad computada reactiva `filteredAccounts`. Por ende, el orden visual quedaba supeditado a inserciones no ordenadas o dependía del orden devuelto por llamadas intermedias.

### Solución Arquitectónica
- **Cálculo de Timestamp Universal**: Se evalúan las propiedades temporales del ingreso en orden de precedencia: `fechaCarga || fechaIngreso || fechaApertura`.
- **Ordenamiento Descendente Determinista**:
  ```typescript
  return result.slice().sort((a, b) => {
    const rawA = a.fechaCarga || a.fechaIngreso || a.fechaApertura;
    const rawB = b.fechaCarga || b.fechaIngreso || b.fechaApertura;
    const timeA = rawA ? new Date(rawA).getTime() : 0;
    const timeB = rawB ? new Date(rawB).getTime() : 0;
    const validA = !isNaN(timeA) ? timeA : 0;
    const validB = !isNaN(timeB) ? timeB : 0;
    return (validB - validA) || (b.cuentaId || '').localeCompare(a.cuentaId || '');
  });
  ```
- **Componentes Impactados**:
  1. [`enfermeria.component.ts`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/enfermeria/enfermeria.component.ts): Panel principal de Pacientes Activos (Triage / Urgencias / Hospitalización / UCI).
  2. [`cierre-cuenta.component.ts`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/features/admision/cierre-cuenta/cierre-cuenta.component.ts): Directorio y antesala de cuentas clínicas para facturación.
  3. [`admin-billing.service.ts`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.Frontend/src/app/core/services/admin-billing.service.ts): Tipado estricto enriquecido en `CuentaAdministrativaDto`.

---

## 3. Resolución de Error 404 en Reposiciones de Inventario

### Causa Raíz
El frontend invocaba `${environment.apiUrl}/api/Inventario/Reposicion/Historial`, mientras que el controlador backend [`ReposicionController.cs`](file:///c:/Src/src/Sistema2020Excelencia/src/SistemaSatHospitalario.WebAPI/Controllers/Inventario/ReposicionController.cs) solo exponía el atributo `[Route("api/inventory/reposicion")]` en inglés, provocando una respuesta `404 Not Found` en peticiones con el segmento `Inventario`.

### Solución
Se agregaron los alias de ruta en el controlador backend:
```csharp
[Route("api/Inventario/Reposicion")]
[Route("api/inventory/reposicion")]
[Route("api/[controller]")]
public class ReposicionController : ControllerBase
{
    [HttpGet("Historial")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistorial(...)
}
```
Esto garantiza total interoperabilidad tanto para clientes que consuman en español como para endpoints con convenciones REST en inglés.

---

## 4. Validación de Calidad (TDD y Compilación)
- **Backend (.NET 9 xUnit)**:
  - Nueva prueba: `GetCuentasAdministrativasQuery_Should_Order_Accounts_By_FechaCarga_Descending`.
  - 26/26 pruebas unitarias aprobadas (0 errores).
  - Compilación Release: 0 advertencias, 0 errores.
- **Frontend (Angular 19+)**:
  - Pruebas unitarias añadidas en `enfermeria.component.spec.ts` y `cierre-cuenta.component.spec.ts`.
  - `npm run build`: Generación de bundle de producción exitosa (0 errores).
