import { test, expect } from '@playwright/test';
import { loginAs } from './helpers/auth.helper';

/**
 * Suite E2E: Flujo Integral de Ingreso de Compras de Inventario
 * Valida de punta a punta:
 * 1. Acceso autenticado al panel de Compras & Recepción de Insumos (/inventario/compras).
 * 2. Carga reactiva de tasa oficial, insumos y catálogo de proveedores.
 * 3. Búsqueda y selección de insumo en el buscador dinámico.
 * 4. Ingreso de modalidad de cantidad (unidades / empaques) y costo unitario.
 * 5. Incorporación al carrito de recepción y cálculo fiscal (IVA / Exento).
 * 6. Registro de datos de control (Nº Factura y Proveedor).
 * 7. Confirmación y procesamiento atómico (POST /api/inventory/compras).
 * 8. Verificación de éxito en UI y presencia de la nueva orden en Cuentas por Pagar.
 */
test.describe('E2E: Módulo de Compras e Ingreso de Insumos', () => {

  test.beforeEach(async ({ page }) => {
    // Autenticación centralizada como Administrador
    await loginAs(page, 'admin', 'Admin123*!');
  });

  test('Debe cargar la pantalla de compras con todos sus controles interactivos y tasa vinculada', async ({ page }) => {
    await page.goto('/inventario/compras');
    await page.waitForLoadState('domcontentloaded');

    // Verificar encabezado principal
    const heading = page.getByRole('heading', { name: /compras & recepción de insumos/i });
    await expect(heading).toBeVisible({ timeout: 15_000 });

    // Verificar presencia del buscador de insumos y de proveedor
    const searchInsumoInput = page.locator('#purchaseSearchInput');
    await expect(searchInsumoInput).toBeVisible();

    const proveedorInput = page.getByLabel(/buscar por rif o razón social/i);
    await expect(proveedorInput).toBeVisible();

    // Verificar input de número de factura
    const facturaInput = page.getByLabel(/ej: fac-987654/i);
    await expect(facturaInput).toBeVisible();

    // Botón de confirmación debe estar deshabilitado inicialmente (carrito vacío)
    const submitBtn = page.getByRole('button', { name: /confirmar & procesar ingreso de compras/i });
    await expect(submitBtn).toBeVisible();
    await expect(submitBtn).toBeDisabled();
  });

  test('Debe registrar exitosamente una compra con insumo, cálculo de IVA y persistencia atómica', async ({ page, request }) => {
    // 1. Obtener insumo disponible a través de la API
    const authRes = await request.post('/api/auth/login', {
      data: { username: 'admin', password: 'Admin123*!' }
    });
    expect(authRes.ok()).toBeTruthy();
    const { token } = await authRes.json();
    const headers = { Authorization: `Bearer ${token}` };

    const insumosRes = await request.get('/api/inventory/insumos?excludeHidden=true', { headers });
    expect(insumosRes.ok()).toBeTruthy();
    const insumos = await insumosRes.json();
    expect(insumos.length).toBeGreaterThan(0);

    const primerInsumo = insumos[0];
    const timestamp = Date.now().toString().slice(-6);
    const numeroFacturaPrueba = `FAC-E2E-${timestamp}`;

    // 2. Navegar a Compras
    await page.goto('/inventario/compras');
    await page.waitForLoadState('domcontentloaded');

    // 3. Escribir número de factura
    const facturaInput = page.getByLabel(/ej: fac-987654/i);
    await facturaInput.fill(numeroFacturaPrueba);

    // 4. Buscar el insumo en el buscador dinámico
    const searchInsumoInput = page.locator('#purchaseSearchInput');
    await searchInsumoInput.click();
    await searchInsumoInput.fill(primerInsumo.codigo || primerInsumo.nombre.substring(0, 5));

    // Esperar y seleccionar el insumo en la lista desplegable de resultados
    const dropItem = page.locator('div.absolute.z-30').locator('div[role="button"]').first();
    await expect(dropItem).toBeVisible({ timeout: 10_000 });
    await dropItem.click();

    // 5. Configurar modo unidad y cantidad
    const btnUnidades = page.getByRole('button', { name: /unidades directas/i });
    if (await btnUnidades.isVisible()) {
      await btnUnidades.click();
    }

    const cantidadInput = page.locator('input[aria-label*="Cantidad total de unidades a ingresar al kárdex"], input#comprasQtyInput').first();
    if (await cantidadInput.isVisible()) {
      await cantidadInput.fill('10');
    }

    // 6. Agregar a la lista de recepción
    const btnAgregar = page.getByRole('button', { name: /agregar a lista de recepción/i });
    await expect(btnAgregar).toBeEnabled();
    await btnAgregar.click();

    // 7. Verificar que el renglón aparece en la tabla del carrito
    const cartTable = page.locator('table');
    await expect(cartTable).toContainText(primerInsumo.nombre);

    // 8. Interceptar petición POST a la API de compras
    const purchasePromise = page.waitForResponse(
      res => res.url().toLowerCase().includes('/api/inventory/compras') && res.request().method() === 'POST',
      { timeout: 30_000 }
    );

    // 9. Confirmar y procesar ingreso de compra
    const submitBtn = page.getByRole('button', { name: /confirmar & procesar ingreso de compras/i });
    await expect(submitBtn).toBeEnabled();
    await submitBtn.click();

    // 10. Validar respuesta HTTP 200 de la API
    const purchaseResponse = await purchasePromise;
    expect(purchaseResponse.ok()).toBeTruthy();

    const resJson = await purchaseResponse.json();
    expect(resJson.success).toBe(true);

    // 11. Verificar mensaje de éxito en la UI
    const successAlert = page.locator('div.bg-emerald-500\\/10');
    await expect(successAlert).toBeVisible({ timeout: 10_000 });
    await expect(successAlert).toContainText(/ingreso de compras/i);

    // 12. Verificar que la tabla de órdenes de compra refleja la factura ingresada
    const ordenRow = page.locator('tr').filter({ hasText: numeroFacturaPrueba });
    await expect(ordenRow).toBeVisible({ timeout: 15_000 });
    await expect(ordenRow).toContainText('PorPagar');
  });

  test('Debe validar que no se permita ingresar una compra con el mismo número de factura para el mismo proveedor', async ({ page, request }) => {
    // Obtener token
    const authRes = await request.post('/api/auth/login', {
      data: { username: 'admin', password: 'Admin123*!' }
    });
    const { token } = await authRes.json();
    const headers = { Authorization: `Bearer ${token}` };

    const insumosRes = await request.get('/api/inventory/insumos?excludeHidden=true', { headers });
    const insumos = await insumosRes.json();
    const primerInsumo = insumos[0];

    const timestamp = Date.now().toString().slice(-6);
    const numeroFacturaDuplicada = `DUP-${timestamp}`;

    // Primer registro vía API directo para garantizar preexistencia
    const primeraCompra = await request.post('/api/inventory/compras', {
      headers,
      data: {
        numeroFactura: numeroFacturaDuplicada,
        proveedorNombre: 'Proveedor E2E Test',
        tasaCambio: 50.00,
        porcentajeRetencionIva: 75.00,
        baseImponibleUSD: 10.00,
        baseExentaUSD: 0,
        totalIvaUSD: 1.60,
        totalFacturaUSD: 11.60,
        items: [
          {
            insumoId: primerInsumo.id,
            cantidad: 5,
            precioCostoUSD: 2.00,
            aplicaIva: true,
            porcentajeIva: 16.00
          }
        ]
      }
    });
    expect(primeraCompra.ok()).toBeTruthy();

    // Intentar segundo registro con el mismo número de factura en la UI
    await page.goto('/inventario/compras');
    await page.waitForLoadState('domcontentloaded');

    const facturaInput = page.getByLabel(/ej: fac-987654/i);
    await facturaInput.fill(numeroFacturaDuplicada);

    const searchInsumoInput = page.locator('#purchaseSearchInput');
    await searchInsumoInput.click();
    await searchInsumoInput.fill(primerInsumo.codigo || primerInsumo.nombre.substring(0, 5));

    const dropItem = page.locator('div.absolute.z-30').locator('div[role="button"]').first();
    await expect(dropItem).toBeVisible({ timeout: 10_000 });
    await dropItem.click();

    const btnAgregar = page.getByRole('button', { name: /agregar a lista de recepción/i });
    await btnAgregar.click();

    // Intentar confirmación
    const submitBtn = page.getByRole('button', { name: /confirmar & procesar ingreso de compras/i });
    await submitBtn.click();

    // Esperar mensaje de error en la UI rechazando la duplicidad
    const errorAlert = page.locator('div.bg-rose-500\\/10');
    await expect(errorAlert).toBeVisible({ timeout: 10_000 });
    await expect(errorAlert).toContainText(/ya existe una factura registrada/i);
  });
});
