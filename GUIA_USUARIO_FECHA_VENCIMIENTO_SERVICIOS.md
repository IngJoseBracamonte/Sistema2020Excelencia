# Guía de Usuario: Fecha de Vencimiento en Facturación de Servicios

## ¿Dónde se configura la fecha de vencimiento?
Al cerrar o generar el compromiso de pago de una cuenta en el módulo de **Facturación**, dentro del bloque **Términos del Financiamiento**, ahora encontrará el campo **Fecha de vencimiento** (`<input type="date">`) junto a las opciones rápidas de días (`7`, `15`, `30`, `45 Días`) y el campo **Otro plazo**.

## Cómo introducir o modificar la fecha manualmente
1. Abra el modal de **Términos del Financiamiento / Compromiso de Pago**.
2. Ubique el campo **Fecha de vencimiento**.
3. Seleccione una fecha en el calendario o escríbala directamente.
4. El indicador **Vence: dd/MM/yyyy** y el campo **Días para Liquidar** se actualizarán automáticamente.

## Vigencia predeterminada (1 día)
- Al iniciar una nueva facturación, el sistema conserva el valor inicial predeterminado de **1 día** para **Días para Liquidar**.
- Si selecciona uno de los botones rápidos (`7`, `15`, `30`, `45 Días`) o escribe un número en **Otro plazo**, la **Fecha de vencimiento** se recalcula automáticamente.
- Si luego modifica la **Fecha de vencimiento** manualmente, la fecha elegida prevalece y se envía al servidor sin ser sobrescrita.

## Validaciones
- No se permiten fechas con formato inválido (por ejemplo, `2027-02-31`).
- No se permiten fechas anteriores a la fecha actual del equipo.
- Si ocurre un error de validación, el formulario muestra un mensaje descriptivo antes de continuar.

## Consulta y persistencia
- Una vez registrada la cuenta por pagar / compromiso, la fecha seleccionada queda persistida en base de datos (`CuentaPorCobrar.FechaVencimiento`) como fecha de calendario en hora de Venezuela (`UTC-4`), por lo que se mantiene tras recargar la pantalla y no cambia si luego se modifica el plazo predeterminado.
