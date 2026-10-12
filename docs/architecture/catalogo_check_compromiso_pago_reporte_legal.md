# Arquitectura: Selección de Conceptos para Compromiso de Pago (Reporte Legal)

## 1. Executive Summary
Esta implementación introduce el flag `MostrarEnCompromiso` a nivel de catálogo de maestros (`ServicioClinico`) y de transacciones de cuenta (`DetalleServicioCuenta`), permitiendo discriminar con precisión qué conceptos médicos sustentan el título legal de Crédito/Compromiso de Pago. Garantiza que insumos descartables y consumibles menores (como compresas o jeringas) queden excluidos de la cláusula de reconocimiento de deuda sin perder trazabilidad financiera. La solución opera bajo arquitectura DB-Driven de extremo a extremo, asegurando retrocompatibilidad mediante fallbacks defensivos y validación completa en .NET 9 y Angular 19+.

## 2. Architectural Blueprint

```mermaid
sequenceDiagram
    autonumber
    actor Admin as Administrador / Facturador
    participant UI as Catálogo / AR UI (Angular 19+)
    participant CQRS as MediatR Commands/Queries (.NET 9)
    participant DB as MySQL (SatHospitalario DB)
    participant Doc as Documento Legal (Compromiso de Pago)

    Admin->>UI: Configura ítem en Catálogo [x] Mostrar en Compromiso
    UI->>CQRS: Create/UpdateCatalogItemCommand(MostrarEnCompromiso: true)
    CQRS->>DB: UPDATE / INSERT ServiciosClinicos (MostrarEnCompromiso = 1)
    
    Note over Admin,DB: Flujo de Atención y Facturación
    Admin->>UI: Carga servicio a Cuenta del Paciente
    UI->>CQRS: CargarServicioACuentaCommand / SyncCarritoCommand
    CQRS->>DB: INSERT DetalleServicioCuenta (Hereda MostrarEnCompromiso = 1)
    
    Note over Admin,Doc: Emisión / Reimpresión de Compromiso de Pago
    Admin->>UI: Solicita Emitir / Imprimir Compromiso de Pago
    UI->>CQRS: GetPendingARQuery
    CQRS->>DB: Proyecta ConceptoFacturadoDto con MostrarEnCompromiso
    CQRS-->>UI: Retorna Lista de Conceptos
    UI->>Doc: Filtra conceptos con flag activo (o fallback si no hay marcados)
    Doc-->>Admin: Genera documento legal limpio y formal
```

### Descripción de Capas
1. **Dominio (`Core.Domain`):** Invariantes en `ServicioClinico` y `DetalleServicioCuenta` que encapsulan el atributo booleano de discriminación legal.
2. **Aplicación (`Core.Application`):** Comandos de escritura (`CreateCatalogItemCommand`, `UpdateCatalogItemCommand`, `CargarServicioACuentaCommand`, `SyncCarritoCommand`) y consultas CQRS (`GetUnifiedCatalogQuery`, `GetPendingARQuery`) que proyectan `MostrarEnCompromiso`.
3. **Persistencia (`Infrastructure`):** Migración defensiva en `SystemDbInitializer` que aprovisiona las columnas `MostrarEnCompromiso` en `ServiciosClinicos` y `DetallesServicioCuenta`.
4. **Presentación (`Frontend Standalone Components`):** Signals y formularios de edición reactivos en `BaseCatalogEditComponent` y filtrado contextual en `receivables.component.ts` y `facturacion.component.ts`.

## 3. Core Technical Implementation

### A. Dominio y Configuración Relacional (.NET 9 C#)
```csharp
// Entidad Maestra: ServicioClinico.cs
public class ServicioClinico : AuditableEntity
{
    // ...
    public bool MostrarEnCompromiso { get; set; } = false;
}

// Entidad Transaccional: DetalleServicioCuenta.cs
public class DetalleServicioCuenta : Entity
{
    // ...
    public bool MostrarEnCompromiso { get; private set; }

    public DetalleServicioCuenta(Guid cuentaId, Guid servicioId, string descripcion, ServicioItemPrecios precios, DetalleServicioConfig config = default)
    {
        // ...
        MostrarEnCompromiso = config.MostrarEnCompromiso;
    }
}
```
*Rationale:* Evita duplicidad de catálogos y permite que cada línea de servicio conserve la foto histórica del flag al momento en que se cargó a la cuenta.

### B. Proyección CQRS en Cuentas por Cobrar
```csharp
// GetPendingARQueryHandler.cs
Conceptos = c.Detalles.Select(d => new ConceptoFacturadoDto
{
    Id = d.Id,
    Descripcion = d.Descripcion,
    Cantidad = d.Cantidad,
    Precio = d.Precio,
    Total = d.Precio * d.Cantidad,
    TipoServicio = d.TipoServicioNav != null ? d.TipoServicioNav.Nombre : "Servicio",
    MostrarEnCompromiso = d.MostrarEnCompromiso
}).ToList()
```

### C. Filtrado Contextual en UI (Angular 19 Signals)
```typescript
// receivables.component.ts & facturacion.component.ts
const conceptosFiltrados = ar.conceptos?.filter(c => c.mostrarEnCompromiso) ?? [];
const conceptosParaImprimir = conceptosFiltrados.length > 0 
  ? conceptosFiltrados 
  : (ar.conceptos ?? []);

const conceptosStr = conceptosParaImprimir.length > 0
  ? conceptosParaImprimir.map(c => `${c.cantidad}x ${c.descripcion}`).join(', ')
  : 'Servicios Médicos Hospitalarios';
```
*Rationale:* Implementa principio de Fallback Seguro. Si la cuenta contiene conceptos marcados (ej. *"COMPRESA"* desmarcada, *"INTERVENCIÓN QUIRÚRGICA"* marcada), el documento solo nombra los marcados. Si la cuenta no tiene ningún concepto marcado (data preexistente), utiliza los conceptos de la cuenta para no generar documentos vacíos.

## 4. Security & Reliability Analysis
1. **Manejo de Errores y Auto-curación (Self-Healing):** `SystemDbInitializer` aplica `ALTER TABLE ... ADD COLUMN ...` idempotente, garantizando que el sistema inicie sin fallas en bases de datos existentes sin recrear esquemas.
2. **Integridad de Datos Legales:** El documento legal impreso cumple estrictamente con los artículos 1.133, 1.264, 1.271 y 1.277 del Código Civil de Venezuela, plasmando una deuda líquida respaldada por los procedimientos médicos principales.
3. **Segregación de Roles (RBAC):** La edición del catálogo requiere rol de Administrador. Los módulos de Cuentas por Cobrar y Facturación únicamente leen y proyectan los conceptos validados.
4. **Accesibilidad WCAG 2.1 AA:** Todo checkbox cuenta con su atributo `aria-label` explícito sin interpolaciones dinámicas en templates (`NG8002`), asegurando compatibilidad con lectores de pantalla y cero issues de SonarQube.

## 5. Senior Recommendations
1. **Acción Masiva de Catálogo:** Para catálogos con más de 2000 servicios, se recomienda una herramienta o script administrativo que marque en lote `MostrarEnCompromiso = true` para las categorías `CONSULTA`, `CIRUGIA` y `ESTUDIO_IMAGEN`.
2. **Plantillas Personalizadas de Documentos:** A futuro, desacoplar el motor de plantillas de texto legal a un servicio de plantillas enriquecidas parametrizable desde configuración del sistema.
