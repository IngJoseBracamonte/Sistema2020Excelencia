import { test, expect } from '@playwright/test';

test.describe('E2E: Sincronización CxC, Clasificación por Área y Trazabilidad de Cobros', () => {

  const mockReceivables = [
    {
      id: 'ar-101',
      cuentaServicioId: 'acc-101',
      pacienteNombre: 'VALENTINA RIVAS',
      pacienteCedula: 'V-24889102',
      seguroNombre: 'Particular',
      convenioId: null,
      fechaEmision: '2026-10-28T10:00:00',
      montoTotal: 750.00,
      montoPagado: 250.00,
      saldoPendiente: 500.00,
      estado: 'Parcial',
      areaClinicaId: 'area-emg-01',
      areaClinicaNombre: 'Emergencia Adultos',
      subAreaClinica: 'Emergencia',
      compromisoGenerado: false,
      garantiaGenerada: false,
      conceptos: [
        {
          id: 'con-1',
          descripcion: 'ATENCIÓN MÉDICA INICIAL DE EMERGENCIA',
          tipoServicio: 'CONSULTA',
          montoBase: 150.00,
          cantidad: 1,
          areaClinicaId: 'area-emg-01',
          areaOrigen: 'Emergencia Adultos'
        },
        {
          id: 'con-2',
          descripcion: 'ESTANCIA HOSPITALARIA PISO 2',
          tipoServicio: 'HOSPITALARIO',
          montoBase: 600.00,
          cantidad: 1,
          areaClinicaId: 'area-hosp-01',
          areaOrigen: 'Hospitalización General'
        }
      ],
      pagos: [
        {
          fecha: '2026-10-28T11:00:00',
          metodo: 'Efectivo Dólar ($)',
          referencia: 'REF-CAJA-001',
          montoBase: 250.00,
          montoCambiario: 250.00
        }
      ]
    },
    {
      id: 'ar-102',
      cuentaServicioId: 'acc-102',
      pacienteNombre: 'CARLOS MENDOZA',
      pacienteCedula: 'V-18776231',
      seguroNombre: 'Particular',
      convenioId: null,
      fechaEmision: '2026-10-27T08:30:00',
      montoTotal: 1200.00,
      montoPagado: 0.00,
      saldoPendiente: 1200.00,
      estado: 'Pendiente',
      areaClinicaId: 'area-hosp-01',
      areaClinicaNombre: 'Hospitalización General',
      subAreaClinica: 'Hospitalización',
      compromisoGenerado: false,
      garantiaGenerada: false,
      conceptos: [
        {
          id: 'con-3',
          descripcion: 'HABITACIÓN PRIVADA 204',
          tipoServicio: 'HOSPITALARIO',
          montoBase: 1200.00,
          cantidad: 2,
          areaClinicaId: 'area-hosp-01',
          areaOrigen: 'Hospitalización General'
        }
      ],
      pagos: []
    }
  ];

  test.beforeEach(async ({ page }) => {
    // Interceptar rutas de autenticación y datos para ejecución determinística
    await page.route('**/api/auth/login', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({
          token: 'mock-jwt-token-testing',
          id: 'user-admin',
          username: 'admin',
          role: 'Administrador'
        })
      });
    });

    await page.route('**/api/Receivables/pending*', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(mockReceivables)
      });
    });

    await page.route('**/api/Settings/tasa', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ monto: 36.50, fecha: new Date().toISOString() })
      });
    });

    await page.route('**/api/Catalog/payment-methods*', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify([
          { id: '1', nombre: 'Efectivo Dólar ($)', valor: 'Efectivo Dólar ($)', grupoMoneda: 1 },
          { id: '2', nombre: 'Pago Móvil', valor: 'Pago Móvil', grupoMoneda: 2 }
        ])
      });
    });

    // Login mock
    await page.goto('/');
    const userField = page.locator('input#username');
    if (await userField.isVisible({ timeout: 3000 }).catch(() => false)) {
      await userField.fill('admin');
      await page.fill('input#password', 'Admin123*!');
      await page.click('button[type="submit"]');
      await page.waitForTimeout(1000);
    }
  });

  test('Debe cargar la pantalla de Cuentas por Cobrar con clasificación por área y fechas abiertas', async ({ page }) => {
    await page.goto('/cxc');
    await page.waitForLoadState('domcontentloaded');

    // Verificar título y selector de área
    await expect(page.locator('h1')).toContainText('Cuentas por Cobrar');
    const areaFilter = page.locator('select[aria-label="Filtrar por Área"]');
    await expect(areaFilter).toBeVisible();

    // Las opciones deben incluir "Todas las Áreas" y las áreas presentes en la data
    const options = await areaFilter.locator('option').allTextContents();
    expect(options.some(o => o.includes('Todas las Áreas'))).toBeTruthy();
    expect(options.some(o => o.includes('Emergencia Adultos'))).toBeTruthy();
    expect(options.some(o => o.includes('Hospitalización General'))).toBeTruthy();

    // Debe mostrar ambas cuentas inicialmente
    const rows = page.locator('tbody tr.group');
    await expect(rows).toHaveCount(2);
  });

  test('Debe filtrar reactivamente la grilla al seleccionar un Área específica', async ({ page }) => {
    await page.goto('/cxc');
    await page.waitForLoadState('domcontentloaded');

    const areaFilter = page.locator('select[aria-label="Filtrar por Área"]');
    await areaFilter.selectOption({ label: 'Emergencia Adultos' });

    // Sólo debe mostrar la fila de Valentina Rivas
    const rows = page.locator('tbody tr.group');
    await expect(rows).toHaveCount(1);
    await expect(page.locator('text=VALENTINA RIVAS')).toBeVisible();
    await expect(page.locator('text=CARLOS MENDOZA')).not.toBeVisible();

    // Cambiar a Hospitalización General
    await areaFilter.selectOption({ label: 'Hospitalización General' });
    await expect(rows).toHaveCount(1);
    await expect(page.locator('text=CARLOS MENDOZA')).toBeVisible();
    await expect(page.locator('text=VALENTINA RIVAS')).not.toBeVisible();
  });

  test('Debe mostrar la trazabilidad de AreaOrigen por cada concepto facturado en el acordeón', async ({ page }) => {
    await page.goto('/cxc');
    await page.waitForLoadState('domcontentloaded');

    // Expandir el acordeón de la primera cuenta (Valentina Rivas)
    const firstRow = page.locator('tbody tr.group').first();
    await firstRow.click();

    // Verificar que se muestre el encabezado del desglose
    await expect(page.locator('text=Desglose de Cobros por Área')).toBeVisible();

    // Verificar que el concepto de Emergencia muestre su badge de AreaOrigen
    const emgConcept = page.locator('text=ATENCIÓN MÉDICA INICIAL DE EMERGENCIA');
    await expect(emgConcept).toBeVisible();
    const emgBadge = page.locator('span:has-text("Emergencia Adultos")').first();
    await expect(emgBadge).toBeVisible();

    // Verificar que el concepto de Hospitalización muestre su badge de AreaOrigen correspondiente
    const hospConcept = page.locator('text=ESTANCIA HOSPITALARIA PISO 2');
    await expect(hospConcept).toBeVisible();
    const hospBadge = page.locator('span:has-text("Hospitalización General")').first();
    await expect(hospBadge).toBeVisible();
  });

  test('Debe listar los abonos ya procesados y mostrar aviso de sobrepaso (> 0.005 USD) en el modal de cobro', async ({ page }) => {
    await page.goto('/cxc');
    await page.waitForLoadState('domcontentloaded');

    // Hacer clic en Liquidar en la cuenta Parcial ($500 restante)
    const liquidarBtn = page.locator('button:has-text("Liquidar")').first();
    await liquidarBtn.click();

    // Verificar que el modal de liquidación se haya abierto
    await expect(page.locator('h3:has-text("Liquidación de Factura")')).toBeVisible();

    // Verificar que se muestre el historial de abonos previos ya procesados
    await expect(page.locator('text=Abonos Ya Registrados en Caja')).toBeVisible();
    await expect(page.locator('text=REF-CAJA-001')).toBeVisible();
    await expect(page.locator('text=$ 250.00')).toBeVisible();

    // Ingresar un pago que sobrepase el saldo restante ($500) en el carrito borrador
    const montoInput = page.locator('input[aria-label="Monto abonado en moneda original"]');
    await montoInput.fill('600');
    await page.click('button[aria-label="Agregar abono al desglose"]');

    // Comprobar que aparezca la alerta reactiva de sobrepaso
    const sobrepasoAlert = page.locator('text=AVISO DE SOBREPASO');
    await expect(sobrepasoAlert).toBeVisible();
    await expect(sobrepasoAlert).toContainText('supera el saldo restante de la cuenta');
  });

  test('Debe permitir registrar abono parcial sin activar alerta de sobrepaso si el monto es <= saldo restante', async ({ page }) => {
    await page.goto('/cxc');
    await page.waitForLoadState('domcontentloaded');

    const liquidarBtn = page.locator('button:has-text("Liquidar")').first();
    await liquidarBtn.click();

    // Ingresar un abono dentro del límite ($300 <= $500)
    const montoInput = page.locator('input[aria-label="Monto abonado en moneda original"]');
    await montoInput.fill('300');
    await page.click('button[aria-label="Agregar abono al desglose"]');

    // No debe existir el aviso de sobrepaso
    const sobrepasoAlert = page.locator('text=AVISO DE SOBREPASO');
    await expect(sobrepasoAlert).not.toBeVisible();

    // El botón debe mostrar la opción de registrar abono parcial
    const confirmBtn = page.locator('button:has-text("REGISTRAR ABONO PARCIAL")');
    await expect(confirmBtn).toBeVisible();
  });

});

