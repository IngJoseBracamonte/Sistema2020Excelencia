import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpClientTestingModule } from '@angular/common/http/testing';
import { FormsModule } from '@angular/forms';
import { of, throwError } from 'rxjs';
import { ComprasComponent } from './compras.component';
import { InventoryService } from '../../../core/services/inventory.service';
import { CuentasPorPagarService } from '../../../core/services/cuentas-por-pagar.service';
import { SettingsService } from '../../../core/services/settings.service';
import { CatalogService } from '../../../core/services/catalog.service';

describe('ComprasComponent', () => {
  let component: ComprasComponent;
  let fixture: ComponentFixture<ComprasComponent>;
  let mockInventoryService: jasmine.SpyObj<InventoryService>;
  let mockCuentasService: jasmine.SpyObj<CuentasPorPagarService>;
  let mockSettingsService: jasmine.SpyObj<SettingsService>;
  let mockCatalogService: jasmine.SpyObj<CatalogService>;

  const mockInsumos = [
    {
      id: 'ins-1',
      codigo: 'MED-001',
      nombre: 'Vitamina C Ampollas',
      stockActual: 50,
      unidadMedidaBase: 'UNIDAD',
      costoUnitarioBaseUSD: 0.25,
      permiteFraccionamiento: true
    }
  ];

  beforeEach(async () => {
    mockInventoryService = jasmine.createSpyObj('InventoryService', [
      'getInsumos',
      'getPrincipiosActivos',
      'getProveedores',
      'recordPurchase',
      'createProveedor'
    ]);
    mockCuentasService = jasmine.createSpyObj('CuentasPorPagarService', [
      'getOrdenes',
      'getHistorialPagos',
      'registrarPago'
    ]);
    mockSettingsService = jasmine.createSpyObj('SettingsService', [], {
      tasa$: of(50.00)
    });
    mockCatalogService = jasmine.createSpyObj('CatalogService', [
      'getPaymentMethods'
    ]);

    mockInventoryService.getInsumos.and.returnValue(of(mockInsumos));
    mockInventoryService.getPrincipiosActivos.and.returnValue(of([]));
    mockInventoryService.getProveedores.and.returnValue(of([]));
    mockInventoryService.recordPurchase.and.returnValue(of({ message: 'Success' }));
    mockCuentasService.getOrdenes.and.returnValue(of([]));
    mockCuentasService.getHistorialPagos.and.returnValue(of([]));
    mockCuentasService.registrarPago.and.returnValue(of({
      id: 'pago-1',
      ordenCompraId: 'ord-1',
      numeroFactura: 'FAC-001',
      proveedorNombre: 'DROGUERIA TEST',
      fechaPago: new Date().toISOString(),
      montoAbonadoUSD: 4.00,
      tasaCambio: 850.00,
      montoAbonadoBs: 3400.00,
      metodoPago: 'PAGO MÓVIL',
      referencia: '12345678',
      usuarioId: 'admin'
    }));
    mockCatalogService.getPaymentMethods.and.returnValue(of([
      { id: '1', nombre: 'EFECTIVO USD ($)', isUSD: true, activo: true, grupoMoneda: 1 },
      { id: '2', nombre: 'PAGO MÓVIL', isUSD: false, activo: true, grupoMoneda: 2 }
    ]));

    await TestBed.configureTestingModule({
      imports: [HttpClientTestingModule, FormsModule, ComprasComponent],
      providers: [
        { provide: InventoryService, useValue: mockInventoryService },
        { provide: CuentasPorPagarService, useValue: mockCuentasService },
        { provide: SettingsService, useValue: mockSettingsService },
        { provide: CatalogService, useValue: mockCatalogService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(ComprasComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente e inicializar el formulario de compras', () => {
    expect(component).toBeTruthy();
    expect(component.purchaseQty()).toBe(1);
  });

  it('debe agregar un renglon con cantidad kardex directa, costo calculado y flag de IVA', () => {
    component.selectedInsumo.set(mockInsumos[0]);
    component.purchaseQty.set(10000); // 10000 unidades directas
    component.costMode.set('unitario');
    component.purchaseCost.set(0.25);
    component.purchaseAplicaIva.set(true);

    component.addToCart();

    const cart = component.cart();
    expect(cart).toHaveSize(1);
    expect(cart[0].cantidad).toBe(10000);
    expect(cart[0].precioCostoUSD).toBe(0.25);
    expect(cart[0].totalUSD).toBe(2500);
    expect(cart[0].aplicaIva).toBeTrue();
    expect(cart[0].porcentajeIva).toBe(16);

    // Formulario debe resetearse
    expect(component.selectedInsumo()).toBeNull();
  });

  it('debe agregar un renglon exento cuando aplicaIva es falso', () => {
    component.selectedInsumo.set(mockInsumos[0]);
    component.purchaseQty.set(100);
    component.costMode.set('unitario');
    component.purchaseCost.set(5.00);
    component.purchaseAplicaIva.set(false);

    component.addToCart();

    const cart = component.cart();
    expect(cart).toHaveSize(1);
    expect(cart[0].aplicaIva).toBeFalse();
    expect(cart[0].porcentajeIva).toBe(0);
    expect(cart[0].totalUSD).toBe(500);
  });

  it('debe permitir ingresar una alicuota de IVA abierta o personalizada (ej. 8%) y persistirla en el renglon', () => {
    component.selectedInsumo.set(mockInsumos[0]);
    component.purchaseQty.set(10);
    component.costMode.set('unitario');
    component.purchaseCost.set(10.00); // Subtotal $100.00

    // Establecer alícuota abierta 8%
    component.setIvaGravado(8);
    expect(component.purchaseAplicaIva()).toBeTrue();
    expect(component.purchasePorcentajeIva()).toBe(8);

    component.addToCart();

    const cart = component.cart();
    expect(cart).toHaveSize(1);
    expect(cart[0].aplicaIva).toBeTrue();
    expect(cart[0].porcentajeIva).toBe(8);
    expect(cart[0].totalUSD).toBe(100.00);

    // Verificar cálculo en resumen fiscal con alícuota 8%: IVA = 100 * 0.08 = $8.00
    expect(component.baseImponibleGravadaUSD()).toBe(100.00);
    expect(component.totalIvaUSD()).toBe(8.00);
    expect(component.totalFacturaUSD()).toBe(108.00);
  });

  it('debe actualizar la tasa de compra tolerando formatos y recalculando costos', () => {
    component.onTasaCompraChange('865,50');
    expect(component.tasaCompra()).toBe(865.50);

    component.onPorcentajeIvaChange('12.5');
    expect(component.purchasePorcentajeIva()).toBe(12.5);
    expect(component.purchaseAplicaIva()).toBeTrue();

    component.setIvaExento();
    expect(component.purchaseAplicaIva()).toBeFalse();
    expect(component.purchasePorcentajeIva()).toBe(0);
  });

  it('debe calcular con precision la base imponible, IVA, retencion SENIAT 75% y total a pagar proveedor', () => {
    // Escenario idéntico a factura DROCAR:
    // Item 1: Gravado $41.03
    // Item 2: Exento $10.00
    component.cart.set([
      {
        insumoId: 'ins-1',
        codigo: 'MED-001',
        nombre: 'Item Gravado',
        cantidad: 1,
        precioCostoUSD: 41.03,
        totalUSD: 41.03,
        precioCostoBs: 2051.50,
        totalBs: 2051.50,
        aplicaIva: true,
        porcentajeIva: 16
      },
      {
        insumoId: 'ins-2',
        codigo: 'MED-002',
        nombre: 'Item Exento',
        cantidad: 1,
        precioCostoUSD: 10.00,
        totalUSD: 10.00,
        precioCostoBs: 500.00,
        totalBs: 500.00,
        aplicaIva: false,
        porcentajeIva: 0
      }
    ]);

    // Caso 1: Retención General 75% SENIAT
    component.retencionIvaPorcentaje.set(75);

    expect(component.baseImponibleGravadaUSD()).toBe(41.03);
    expect(component.baseExentaUSD()).toBe(10.00);
    expect(component.totalIvaUSD()).toBe(6.56); // 41.03 * 0.16 = 6.5648 -> 6.56
    expect(component.totalFacturaUSD()).toBe(57.59); // 41.03 + 10.00 + 6.56
    expect(component.montoIvaRetenidoUSD()).toBe(4.92); // 6.56 * 0.75 = 4.92
    expect(component.montoPagarProveedorUSD()).toBe(52.67); // 57.59 - 4.92 = 52.67

    // Caso 2: Retención Total 100% SENIAT
    component.retencionIvaPorcentaje.set(100);
    expect(component.montoIvaRetenidoUSD()).toBe(6.56);
    expect(component.montoPagarProveedorUSD()).toBe(51.03); // 41.03 + 10.00

    // Caso 3: Sin Retención (0%)
    component.retencionIvaPorcentaje.set(0);
    expect(component.montoIvaRetenidoUSD()).toBe(0.00);
    expect(component.montoPagarProveedorUSD()).toBe(57.59);
  });

  describe('Modelo Híbrido de Retención SENIAT', () => {
    it('debe precargar la retencion predeterminada del proveedor al seleccionarlo', () => {
      const proveedorExento = {
        id: 'prov-exento',
        rif: 'J-00000000-1',
        razonSocial: 'PROVEEDOR NO RETENCION',
        porcentajeRetencionIva: 0.00
      };

      component.selectProveedor(proveedorExento);

      expect(component.selectedProveedor()).toEqual(proveedorExento);
      expect(component.retencionIvaPorcentaje()).toBe(0.00);

      const proveedorEspecial = {
        id: 'prov-100',
        rif: 'J-11111111-2',
        razonSocial: 'PROVEEDOR RETENCION 100',
        porcentajeRetencionIva: 100.00
      };

      component.selectProveedor(proveedorEspecial);
      expect(component.retencionIvaPorcentaje()).toBe(100.00);
    });

    it('debe asumir 75% si el proveedor no tiene porcentajeRetencionIva definido', () => {
      const proveedorSinRet = {
        id: 'prov-std',
        rif: 'J-22222222-3',
        razonSocial: 'PROVEEDOR ESTANDAR'
      };

      component.selectProveedor(proveedorSinRet);
      expect(component.retencionIvaPorcentaje()).toBe(75.00);
    });

    it('debe enviar porcentajeRetencionIva al crear un nuevo proveedor', () => {
      mockInventoryService.createProveedor.and.returnValue(of({
        id: 'prov-new',
        rif: 'J-55555555-5',
        razonSocial: 'NUEVA DROGUERIA',
        porcentajeRetencionIva: 100.00
      }));

      component.openNewProveedorModal();
      component.newProveedorRif.set('J-55555555-5');
      component.newProveedorRazonSocial.set('NUEVA DROGUERIA');
      component.newProveedorRetencionIva.set(100.00);

      component.saveNewProveedor();

      expect(mockInventoryService.createProveedor).toHaveBeenCalledWith(
        jasmine.objectContaining({
          rif: 'J-55555555-5',
          razonSocial: 'NUEVA DROGUERIA',
          porcentajeRetencionIva: 100.00
        })
      );
      expect(component.retencionIvaPorcentaje()).toBe(100.00);
    });

    it('debe permitir al operador cambiar puntualmente la retencion en la compra sin alterar la persistencia del proveedor', () => {
      // Proveedor viene con 75%
      component.selectProveedor({
        id: 'prov-std',
        rif: 'J-33333333-3',
        razonSocial: 'PROVEEDOR NORMAL',
        porcentajeRetencionIva: 75.00
      });
      expect(component.retencionIvaPorcentaje()).toBe(75.00);

      // Operador decide cambiar a 0% para esta factura específica
      component.retencionIvaPorcentaje.set(0);
      expect(component.retencionIvaPorcentaje()).toBe(0);
    });

    it('debe colocar 0% de retencion automaticamente al pulsar la opcion de Exento para no confundir a los auxiliares', () => {
      component.retencionIvaPorcentaje.set(75.00);
      component.setIvaExento();

      expect(component.purchaseAplicaIva()).toBeFalse();
      expect(component.purchasePorcentajeIva()).toBe(0);
      expect(component.retencionIvaPorcentaje()).toBe(0);
    });

    it('debe restaurar la retencion del proveedor si se cambia a Con IVA (Gravado)', () => {
      component.selectProveedor({
        id: 'prov-75',
        rif: 'J-44444444-4',
        razonSocial: 'PROVEEDOR CON IVA',
        porcentajeRetencionIva: 75.00
      });
      component.setIvaExento();
      expect(component.retencionIvaPorcentaje()).toBe(0);

      component.setIvaGravado(16);
      expect(component.purchaseAplicaIva()).toBeTrue();
      expect(component.purchasePorcentajeIva()).toBe(16);
      expect(component.retencionIvaPorcentaje()).toBe(75.00);
    });

    it('debe enviar 0% de retencion al backend si la factura es totalmente exenta aunque la retencion tuviese otro valor', () => {
      component.cart.set([
        {
          insumoId: 'ins-exento',
          codigo: 'MED-EX',
          nombre: 'Solucion Fisiologica',
          cantidad: 10,
          precioCostoUSD: 2.00,
          totalUSD: 20.00,
          precioCostoBs: 1000.00,
          totalBs: 10000.00,
          aplicaIva: false,
          porcentajeIva: 0
        }
      ]);
      expect(component.totalIvaUSD()).toBe(0);

      component.retencionIvaPorcentaje.set(75);
      component.submitPurchase();

      expect(mockInventoryService.recordPurchase).toHaveBeenCalledWith(
        jasmine.objectContaining({
          porcentajeRetencionIva: 0
        })
      );
    });
  });

  it('debe permitir ingresar el costo en Bs con tasa de compra y calcular el costo en dolares', () => {
    component.selectedInsumo.set(mockInsumos[0]);
    component.setCurrencyMode('BS');
    component.tasaCompra.set(50.00);
    component.costMode.set('unitario');
    component.purchaseCost.set(250.00); // 250 Bs.
    component.purchaseQty.set(10); // 10 unidades

    // 250 Bs / 50 Bs/$ = 5.00 USD unitario
    expect(component.calculatedUnitCost()).toBe(5.00);
    // 10 * 5.00 USD = 50.00 USD total
    expect(component.calculatedTotalCost()).toBe(50.00);
    expect(component.calculatedUnitCostBs()).toBe(250.00);
    expect(component.calculatedTotalCostBs()).toBe(2500.00);

    component.addToCart();

    const cart = component.cart();
    expect(cart).toHaveSize(1);
    expect(cart[0].precioCostoUSD).toBe(5.00);
    expect(cart[0].totalUSD).toBe(50.00);
    expect(cart[0].precioCostoBs).toBe(250.00);
    expect(cart[0].totalBs).toBe(2500.00);
  });

  it('debe calcular con precision matematica exacta el subtotal en Bs sin desfase por redondeo bidireccional en USD', () => {
    // Escenario real: Insumo Macrogoteros (DROCAR): 6 unidades a 6.115,54 Bs = 36.693,24 Bs
    component.selectedInsumo.set(mockInsumos[0]);
    component.setCurrencyMode('BS');
    component.tasaCompra.set(852.41);
    component.costMode.set('unitario');
    component.purchaseCost.set(6115.54);
    component.purchaseQty.set(6);

    // En Bs: 6 * 6115.54 = 36.693,24 Bs exactos (NO 36.696,25 por redondeo previo en USD)
    expect(component.calculatedUnitCostBs()).toBe(6115.54);
    expect(component.calculatedTotalCostBs()).toBe(36693.24);

    // En USD: 36693.24 / 852.41 = 43.04639... -> 43.05 USD
    expect(component.calculatedTotalCost()).toBe(43.05);
    // Costo unitario USD: 6115.54 / 852.41 = 7.174399... -> 7.1744 USD
    expect(component.calculatedUnitCost()).toBe(7.1744);

    component.addToCart();

    const cart = component.cart();
    expect(cart).toHaveSize(1);
    expect(cart[0].precioCostoBs).toBe(6115.54);
    expect(cart[0].totalBs).toBe(36693.24);
    expect(cart[0].precioCostoUSD).toBe(7.1744);
    expect(cart[0].totalUSD).toBe(43.05);
  });

  it('debe calcular el costo unitario exacto en Bs cuando se ingresa el Costo Total Renglon en Bolivares', () => {
    component.selectedInsumo.set(mockInsumos[0]);
    component.setCurrencyMode('BS');
    component.tasaCompra.set(852.41);
    component.costMode.set('total');
    component.purchaseCost.set(36693.24); // Costo total del renglón en Bs
    component.purchaseQty.set(6);

    // En Bs: Costo total = 36.693,24, Costo unitario = 36.693,24 / 6 = 6.115,54 Bs
    expect(component.calculatedTotalCostBs()).toBe(36693.24);
    expect(component.calculatedUnitCostBs()).toBe(6115.54);

    // En USD
    expect(component.calculatedTotalCost()).toBe(43.05);
    expect(component.calculatedUnitCost()).toBe(7.1744);
  });

  describe('Modalidad de Ingreso por Empaque / Paquete (Conversión Kárdex)', () => {
    it('debe calcular el total de unidades kardex multiplicando paquetes por unidades por paquete', () => {
      component.selectedInsumo.set(mockInsumos[0]);
      component.setQuantityMode('paquete');
      component.purchasePackages.set(6);
      component.purchaseUnitsPerPackage.set(25);

      // 6 paquetes * 25 unidades = 150 unidades de kárdex
      expect(component.totalKardexUnits()).toBe(150);
    });

    it('debe calcular el costo unitario por unidad kardex y costo por paquete cuando se ingresa el Precio Total del Renglon Sin IVA', () => {
      // Caso Real: MACROGOTEROS x 25: 6 paquetes de 25 unidades = 150 unidades kárdex. Total sin IVA: 36.693,24 Bs @ Tasa 875.65
      component.selectedInsumo.set(mockInsumos[0]);
      component.setQuantityMode('paquete');
      component.purchasePackages.set(6);
      component.purchaseUnitsPerPackage.set(25);
      expect(component.totalKardexUnits()).toBe(150);

      component.costMode.set('total');
      component.setCurrencyMode('BS');
      component.tasaCompra.set(875.65);
      component.purchaseCost.set(36693.24); // Precio Total Renglón Sin IVA

      // En Bolívares
      expect(component.calculatedTotalCostBs()).toBe(36693.24);
      // Costo por paquete: 36693.24 / 6 = 6.115,54 Bs
      expect(component.calculatedCostPerPackageBs()).toBe(6115.54);
      // Costo por unidad kárdex: 36693.24 / 150 = 244.62 Bs
      expect(component.calculatedUnitCostBs()).toBe(244.62);

      // En Dólares
      expect(component.calculatedTotalCost()).toBe(41.90); // 36693.24 / 875.65
      expect(component.calculatedCostPerPackage()).toBe(6.9840); // 6115.54 / 875.65
      expect(component.calculatedUnitCost()).toBe(0.2794); // 244.62 / 875.65

      component.addToCart();

      const cart = component.cart();
      expect(cart).toHaveSize(1);
      // Al inventario entran 150 unidades individuales
      expect(cart[0].cantidad).toBe(150);
      expect(cart[0].precioCostoBs).toBe(244.62);
      expect(cart[0].totalBs).toBe(36693.24);
      expect(cart[0].precioCostoUSD).toBe(0.2794);
      expect(cart[0].totalUSD).toBe(41.90);
      expect(cart[0].presentacionCompra).toBe('6 paq × 25 unid');
    });

    it('debe permitir ingresar el costo unitario por paquete y calcular el total del renglon y costo unitario kardex', () => {
      component.selectedInsumo.set(mockInsumos[0]);
      component.setQuantityMode('paquete');
      component.purchasePackages.set(6);
      component.purchaseUnitsPerPackage.set(25);
      expect(component.totalKardexUnits()).toBe(150);

      component.costMode.set('unitario'); // Costo por paquete
      component.setCurrencyMode('BS');
      component.tasaCompra.set(875.65);
      component.purchaseCost.set(6115.54); // 6.115,54 Bs por paquete

      expect(component.calculatedCostPerPackageBs()).toBe(6115.54);
      expect(component.calculatedTotalCostBs()).toBe(36693.24);
      expect(component.calculatedUnitCostBs()).toBe(244.62);
      expect(component.calculatedTotalCost()).toBe(41.90);
      expect(component.calculatedCostPerPackage()).toBe(6.9840);
      expect(component.calculatedUnitCost()).toBe(0.2794);
    });
  });

  it('debe conmutar entre moneda USD y BS recalculando purchaseCost de forma tolerante', () => {
    component.currencyMode.set('USD');
    component.tasaCompra.set(50.00);
    component.purchaseCost.set(10.00);

    // Cambiar a BS: 10 * 50 = 500 Bs.
    component.setCurrencyMode('BS');
    expect(component.currencyMode()).toBe('BS');
    expect(component.purchaseCost()).toBe(500.00);

    // Cambiar de vuelta a USD: 500 / 50 = 10 USD
    component.setCurrencyMode('USD');
    expect(component.currencyMode()).toBe('USD');
    expect(component.purchaseCost()).toBe(10.00);
  });

  it('debe enviar la compra al backend con los items del carrito, flag de IVA y retencion SENIAT', () => {
    component.cart.set([
      {
        insumoId: 'ins-1',
        codigo: 'MED-001',
        nombre: 'Vitamina C Ampollas',
        cantidad: 10000,
        precioCostoUSD: 0.25,
        totalUSD: 2500,
        precioCostoBs: 12.50,
        totalBs: 125000,
        aplicaIva: true,
        porcentajeIva: 16
      }
    ]);
    component.numeroFacturaInput.set('FAC-001');
    component.retencionIvaPorcentaje.set(75);
    component.tasaCompra.set(50.00);

    component.submitPurchase();

    expect(mockInventoryService.recordPurchase).toHaveBeenCalledWith(
      jasmine.objectContaining({
        numeroFactura: 'FAC-001',
        porcentajeRetencionIva: 75,
        tasaCambio: 50.00,
        items: [
          {
            insumoId: 'ins-1',
            cantidad: 10000,
            precioCostoUSD: 0.25,
            aplicaIva: true,
            porcentajeIva: 16
          }
        ]
      })
    );
  });

  describe('Modal de Abono a Proveedor (CxP)', () => {
    const mockOrden = {
      id: 'ord-1',
      numeroFactura: 'FAC-20260921111100',
      proveedorId: 'prov-1',
      proveedorNombre: 'DROGUERIA TEST',
      fechaEmision: new Date().toISOString(),
      montoTotalUSD: 10.00,
      totalAbonadoUSD: 0,
      saldoPendienteUSD: 10.00,
      estado: 'PorPagar' as const,
      observaciones: 'Test orden',
      pagos: []
    };

    it('debe abrir y cerrar el modal de abono vinculando la orden seleccionada', () => {
      component.openPaymentModal(mockOrden);

      expect(component.showPaymentModal()).toBeTrue();
      expect(component.selectedOrden()).toEqual(mockOrden);

      component.closePaymentModal();
      expect(component.showPaymentModal()).toBeFalse();
      expect(component.selectedOrden()).toBeNull();
    });

    it('debe recargar ordenes al registrarse el pago mediante onPagoRegistrado', () => {
      spyOn(component, 'cargarOrdenes');
      component.onPagoRegistrado();
      expect(component.cargarOrdenes).toHaveBeenCalled();
    });
  });

  describe('Factura Real DROCAR 00019988 (Validación Tributaria Exacta SENIAT)', () => {
    it('debe calcular con precision matematica exacta los 11 renglones de la Factura DROCAR sin desfase de centavos', () => {
      // Configurar Proveedor DROCAR con Retención 75% SENIAT
      component.selectProveedor({
        id: 'prov-drocar',
        rif: 'V15057787',
        razonSocial: 'ANGULO REPRESENTACIONES / DROCAR, FP',
        porcentajeRetencionIva: 75.00
      });
      component.tasaCompra.set(875.65);
      component.numeroFacturaInput.set('00019988');

      // 11 Renglones de la Factura DROCAR:
      // 1. MACRO1: 6 paquetes x 25 unid = 150 unid. Total Bs: 36.693,24 (Exento)
      // 2. BRECOR: 20 unid. Total Bs: 9.173,20 (16%)
      // 3. ALCOHGAL: 3 unid. Total Bs: 48.414,72 (Exento)
      // 4. OBTU: 1 paquete x 100 unid = 100 unid. Total Bs: 7.219,74 (Exento)
      // 5. TUENDO6: 10 unid. Total Bs: 11.126,90 (Exento)
      // 6. TUENDO8: 10 unid. Total Bs: 12.740,80 (Exento)
      // 7. VICRY30: 24 unid. Total Bs: 35.062,56 (16%)
      // 8. VICRY3.0RB: 24 unid. Total Bs: 48.312,72 (16%)
      // 9. SUTU0: 24 unid. Total Bs: 36.693,12 (16%)
      // 10. BOMINF100: 3 unid. Total Bs: 39.292,35 (16%)
      // 11. CECUIOD: 20 unid. Total Bs: 12.061,20 (Exento)
      component.cart.set([
        {
          insumoId: 'ins-1',
          codigo: 'MACRO1',
          nombre: 'MACROGOTERO X 25 (E)',
          cantidad: 150,
          precioCostoUSD: 0.2794,
          totalUSD: 41.90,
          precioCostoBs: 244.62,
          totalBs: 36693.24,
          aplicaIva: false,
          porcentajeIva: 0,
          presentacionCompra: '6 paq × 25 unid'
        },
        {
          insumoId: 'ins-2',
          codigo: 'BRECOR',
          nombre: 'BOLSA RECOLECTORA DE ORINA 2000 ML (BAJO)',
          cantidad: 20,
          precioCostoUSD: 0.5238,
          totalUSD: 10.48,
          precioCostoBs: 458.66,
          totalBs: 9173.20,
          aplicaIva: true,
          porcentajeIva: 16
        },
        {
          insumoId: 'ins-3',
          codigo: 'ALCOHGAL',
          nombre: 'ALCOHOL DE GALON AL 70% (E)',
          cantidad: 3,
          precioCostoUSD: 18.43,
          totalUSD: 55.29,
          precioCostoBs: 16138.24,
          totalBs: 48414.72,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'ins-4',
          codigo: 'OBTU',
          nombre: 'OBTURADOR X 100 (AMARILLO)',
          cantidad: 100,
          precioCostoUSD: 0.0825,
          totalUSD: 8.25,
          precioCostoBs: 72.20,
          totalBs: 7219.74,
          aplicaIva: false,
          porcentajeIva: 0,
          presentacionCompra: '1 paq × 100 unid'
        },
        {
          insumoId: 'ins-5',
          codigo: 'TUENDO6',
          nombre: 'TUBO ENDOTRAQUEAL CON BALON # 6 (E)',
          cantidad: 10,
          precioCostoUSD: 1.2707,
          totalUSD: 12.71,
          precioCostoBs: 1112.69,
          totalBs: 11126.90,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'ins-6',
          codigo: 'TUENDO8',
          nombre: 'TUBO ENDOTRAQUEAL CON BALON # 8 (E)',
          cantidad: 10,
          precioCostoUSD: 1.4550,
          totalUSD: 14.55,
          precioCostoBs: 1274.08,
          totalBs: 12740.80,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'ins-7',
          codigo: 'VICRY30',
          nombre: 'SUTURA VICRYL 3.0 SH 316 SH 26MM 28" 70 CM',
          cantidad: 24,
          precioCostoUSD: 1.6684,
          totalUSD: 40.04,
          precioCostoBs: 1460.94,
          totalBs: 35062.56,
          aplicaIva: true,
          porcentajeIva: 16
        },
        {
          insumoId: 'ins-8',
          codigo: 'VICRY3.0RB',
          nombre: 'SUTURA VICRYL 3.0 RB1 J305 KAREMAX',
          cantidad: 24,
          precioCostoUSD: 2.2989,
          totalUSD: 55.17,
          precioCostoBs: 2013.03,
          totalBs: 48312.72,
          aplicaIva: true,
          porcentajeIva: 16
        },
        {
          insumoId: 'ins-9',
          codigo: 'SUTU0',
          nombre: 'SUTURA SUTUPACK 0 SA86 KAREMAX',
          cantidad: 24,
          precioCostoUSD: 1.7460,
          totalUSD: 41.90,
          precioCostoBs: 1528.88,
          totalBs: 36693.12,
          aplicaIva: true,
          porcentajeIva: 16
        },
        {
          insumoId: 'ins-10',
          codigo: 'BOMINF100',
          nombre: 'BOMBA DE INFUSION ELASTOMERICA 100ML VALVE',
          cantidad: 3,
          precioCostoUSD: 14.9574,
          totalUSD: 44.87,
          precioCostoBs: 13097.45,
          totalBs: 39292.35,
          aplicaIva: true,
          porcentajeIva: 16
        },
        {
          insumoId: 'ins-11',
          codigo: 'CECUIOD',
          nombre: 'CEPILLO QUIRURGICO SOLUCION IODADA 7,5% (E)',
          cantidad: 20,
          precioCostoUSD: 0.6887,
          totalUSD: 13.77,
          precioCostoBs: 603.06,
          totalBs: 12061.20,
          aplicaIva: false,
          porcentajeIva: 0
        }
      ]);

      // Aserciones en Bolívares (deben ser 100% idénticas a la factura física)
      expect(component.baseExentaBs()).toBe(128256.60);
      expect(component.baseImponibleBs()).toBe(168533.95);
      expect(component.totalIvaBs()).toBe(26965.43);
      expect(component.totalFacturaBs()).toBe(323755.98);

      // Aserciones en Dólares (USD base del sistema)
      expect(component.baseExentaUSD()).toBe(146.47);
      expect(component.baseImponibleGravadaUSD()).toBe(192.47);
      expect(component.totalIvaUSD()).toBe(30.79);
      expect(component.totalFacturaUSD()).toBe(369.73);

      // Retención 75% SENIAT y Saldo Neto
      expect(component.montoIvaRetenidoUSD()).toBe(23.09);
      expect(component.montoPagarProveedorUSD()).toBe(346.64);

      // Envío de la compra al backend
      component.submitPurchase();

      expect(mockInventoryService.recordPurchase).toHaveBeenCalledWith(
        jasmine.objectContaining({
          numeroFactura: '00019988',
          tasaCambio: 875.65,
          porcentajeRetencionIva: 75.00,
          baseImponibleUSD: 192.47,
          baseExentaUSD: 146.47,
          totalIvaUSD: 30.79,
          totalFacturaUSD: 369.73
        })
      );
    });

    it('debe calcular exactamente la Factura Real Drogueria JOSKAR 00072377 con Descuento Volumen 1%', () => {
      component.tasaCompra.set(876.80);
      component.numeroFacturaInput.set('00072377');
      component.cart.set([
        {
          insumoId: 'j-1',
          codigo: 'CLEO1512',
          nombre: 'AZOLINA',
          cantidad: 10,
          precioCostoUSD: 6.3609,
          totalUSD: 63.61,
          precioCostoBs: 5577.35,
          totalBs: 55773.54,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'j-2',
          codigo: 'CLEO1517',
          nombre: 'CEFTRIAXONA',
          cantidad: 100,
          precioCostoUSD: 1.1592,
          totalUSD: 115.92,
          precioCostoBs: 1016.39,
          totalBs: 101639.39,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'j-3',
          codigo: 'CLEO1530',
          nombre: 'FLUMACENIL',
          cantidad: 10,
          precioCostoUSD: 14.5645,
          totalUSD: 145.65,
          precioCostoBs: 12770.17,
          totalBs: 127701.72,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'j-4',
          codigo: 'CLEO1536',
          nombre: 'HALOPERIDOL',
          cantidad: 20,
          precioCostoUSD: 1.3910,
          totalUSD: 27.82,
          precioCostoBs: 1219.66,
          totalBs: 24393.13,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'j-5',
          codigo: 'CLEO1544',
          nombre: 'MEROPENEM 1GR',
          cantidad: 10,
          precioCostoUSD: 7.4719,
          totalUSD: 74.72,
          precioCostoBs: 6551.33,
          totalBs: 65513.33,
          aplicaIva: false,
          porcentajeIva: 0
        }
      ]);

      // Sub-Total Bruto antes de descuento
      expect(component.subtotalBrutoUSD()).toBe(427.72);
      expect(component.subtotalBrutoBs()).toBe(375021.11);

      // Aplicar Descuento Volumen 1.00%
      component.onDescuentoPorcentajeChange(1.00);

      // Aserciones en Bolívares (Exactamente como en la factura física de JOSKAR)
      expect(component.montoDescuentoBs()).toBe(3750.21);
      expect(component.baseExentaBs()).toBe(371270.90);
      expect(component.totalIvaBs()).toBe(0.00);
      expect(component.totalFacturaBs()).toBe(371270.90);
      expect(component.montoPagarProveedorBs()).toBe(371270.90);

      // Aserciones en Dólares (USD base del sistema)
      expect(component.montoDescuentoUSD()).toBe(4.28);
      expect(component.baseExentaUSD()).toBe(423.44);
      expect(component.totalIvaUSD()).toBe(0.00);
      expect(component.totalFacturaUSD()).toBe(423.44);
      expect(component.montoPagarProveedorUSD()).toBe(423.44);

      // Envío de la compra al backend
      component.submitPurchase();

      expect(mockInventoryService.recordPurchase).toHaveBeenCalledWith(
        jasmine.objectContaining({
          numeroFactura: '00072377',
          tasaCambio: 876.80,
          porcentajeRetencionIva: 0.00,
          baseImponibleUSD: 0.00,
          baseExentaUSD: 423.44,
          totalIvaUSD: 0.00,
          totalFacturaUSD: 423.44,
          montoDescuentoUSD: 4.28,
          porcentajeDescuento: 1.00
        })
      );
    });

    it('debe permitir aplicar Descuento Global ingresando directamente el Monto en Bolivares (Bs. 3750.21)', () => {
      component.tasaCompra.set(876.80);
      component.numeroFacturaInput.set('00072377');
      component.cart.set([
        {
          insumoId: 'j-1',
          codigo: 'CLEO1512',
          nombre: 'AZOLINA',
          cantidad: 10,
          precioCostoUSD: 6.3609,
          totalUSD: 63.61,
          precioCostoBs: 5577.35,
          totalBs: 55773.54,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'j-2',
          codigo: 'CLEO1517',
          nombre: 'CEFTRIAXONA',
          cantidad: 100,
          precioCostoUSD: 1.1592,
          totalUSD: 115.92,
          precioCostoBs: 1016.39,
          totalBs: 101639.39,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'j-3',
          codigo: 'CLEO1530',
          nombre: 'FLUMACENIL',
          cantidad: 10,
          precioCostoUSD: 14.5645,
          totalUSD: 145.65,
          precioCostoBs: 12770.17,
          totalBs: 127701.72,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'j-4',
          codigo: 'CLEO1536',
          nombre: 'HALOPERIDOL',
          cantidad: 20,
          precioCostoUSD: 1.3910,
          totalUSD: 27.82,
          precioCostoBs: 1219.66,
          totalBs: 24393.13,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'j-5',
          codigo: 'CLEO1544',
          nombre: 'MEROPENEM 1GR',
          cantidad: 10,
          precioCostoUSD: 7.4719,
          totalUSD: 74.72,
          precioCostoBs: 6551.33,
          totalBs: 65513.33,
          aplicaIva: false,
          porcentajeIva: 0
        }
      ]);

      // Cambiar a modalidad monto en Bolivares e ingresar 3.750,21 Bs.
      component.setDescuentoModo('montoBs');
      component.onDescuentoMontoChange(3750.21);

      expect(component.descuentoModo()).toBe('montoBs');
      expect(component.montoDescuentoBs()).toBe(3750.21);
      expect(component.baseExentaBs()).toBe(371270.90);
      expect(component.totalFacturaBs()).toBe(371270.90);

      // Verificacion en Dolares (USD base)
      expect(component.montoDescuentoUSD()).toBe(4.28);
      expect(component.baseExentaUSD()).toBe(423.44);
      expect(component.totalFacturaUSD()).toBe(423.44);
    });

    it('debe permitir aplicar Descuento Global ingresando directamente el Monto en Dolares ($4.28)', () => {
      component.tasaCompra.set(876.80);
      component.numeroFacturaInput.set('00072377');
      component.cart.set([
        {
          insumoId: 'j-1',
          codigo: 'CLEO1512',
          nombre: 'AZOLINA',
          cantidad: 10,
          precioCostoUSD: 6.3609,
          totalUSD: 63.61,
          precioCostoBs: 5577.35,
          totalBs: 55773.54,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'j-2',
          codigo: 'CLEO1517',
          nombre: 'CEFTRIAXONA',
          cantidad: 100,
          precioCostoUSD: 1.1592,
          totalUSD: 115.92,
          precioCostoBs: 1016.39,
          totalBs: 101639.39,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'j-3',
          codigo: 'CLEO1530',
          nombre: 'FLUMACENIL',
          cantidad: 10,
          precioCostoUSD: 14.5645,
          totalUSD: 145.65,
          precioCostoBs: 12770.17,
          totalBs: 127701.72,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'j-4',
          codigo: 'CLEO1536',
          nombre: 'HALOPERIDOL',
          cantidad: 20,
          precioCostoUSD: 1.3910,
          totalUSD: 27.82,
          precioCostoBs: 1219.66,
          totalBs: 24393.13,
          aplicaIva: false,
          porcentajeIva: 0
        },
        {
          insumoId: 'j-5',
          codigo: 'CLEO1544',
          nombre: 'MEROPENEM 1GR',
          cantidad: 10,
          precioCostoUSD: 7.4719,
          totalUSD: 74.72,
          precioCostoBs: 6551.33,
          totalBs: 65513.33,
          aplicaIva: false,
          porcentajeIva: 0
        }
      ]);

      // Cambiar a modalidad monto en Dolares e ingresar $4.28
      component.setDescuentoModo('montoUSD');
      component.onDescuentoMontoChange(4.28);

      expect(component.descuentoModo()).toBe('montoUSD');
      expect(component.montoDescuentoUSD()).toBe(4.28);
      expect(component.baseExentaUSD()).toBe(423.44);
      expect(component.totalFacturaUSD()).toBe(423.44);
    });

    it('debe aplicar descuento en renglon individual al calcular el costo si se especifica', () => {
      component.selectedInsumo.set(mockInsumos[0]);
      component.tasaCompra.set(100.00);
      component.currencyMode.set('USD');
      component.quantityMode.set('unidad');
      component.purchaseQty.set(10);
      component.costMode.set('unitario');
      component.purchaseCost.set(10.00); // 10 USD c/u => 100 USD sin descuento

      // Aplicar 10% de descuento en el renglon
      component.onPurchaseDescuentoRenglonChange(10);

      // 10 u * (10 USD * 0.90) = 90 USD
      expect(component.calculatedTotalCost()).toBe(90.00);
      expect(component.calculatedUnitCost()).toBe(9.00);
    });
  });

  describe('Optimizaciones Anti-Bloqueo y Rendimiento UI (Prevención de Freezes sin Logs)', () => {
    it('debe limitar el autocompletado de insumos a un maximo seguro de 25 renglones', () => {
      const largeCatalog = Array.from({ length: 100 }, (_, idx) => ({
        id: `ins-${idx}`,
        codigo: `MED-${1000 + idx}`,
        nombre: `Amoxicilina ${idx + 1} mg`,
        stockActual: 10,
        unidadMedidaBase: 'UNIDAD',
        costoUnitarioBaseUSD: 1.0,
        permiteFraccionamiento: false
      }));
      component.insumos.set(largeCatalog);

      component.onSearchChange('amox');

      expect(component.filteredInsumos()).toHaveSize(25);
      expect(component.totalCoincidentesInsumos()).toBe(100);
    });

    it('debe limitar el dropdown de proveedores a un maximo seguro de 25 registros', () => {
      const largeProveedores = Array.from({ length: 60 }, (_, idx) => ({
        id: `prov-${idx}`,
        rif: `J-${10000000 + idx}`,
        razonSocial: `Drogueria Proveedor ${idx + 1} C.A.`,
        porcentajeRetencionIva: 75
      }));
      component.proveedoresList.set(largeProveedores);

      component.onProveedorSearchChange('drog');

      expect(component.filteredProveedores()).toHaveSize(25);
    });

    it('debe cerrar el dropdown de proveedores al invocar closeProveedorDropdown', () => {
      component.showProveedorDropdown.set(true);
      component.closeProveedorDropdown();
      expect(component.showProveedorDropdown()).toBeFalse();
    });

    it('debe renderizar y almacenar el mensaje de error dentro del modal de nuevo proveedor (Regla 16)', () => {
      mockInventoryService.createProveedor.and.returnValue(
        throwError(() => ({ error: { message: 'El RIF ya se encuentra registrado en el sistema.' } }))
      );

      component.openNewProveedorModal();
      component.newProveedorRif.set('J-12345678-0');
      component.newProveedorRazonSocial.set('PROVEEDOR REPETIDO C.A.');

      component.saveNewProveedor();

      expect(component.newProveedorErrorMessage()).toBe('El RIF ya se encuentra registrado en el sistema.');
      expect(component.isSavingProveedor()).toBeFalse();
      expect(component.showNewProveedorModal()).toBeTrue();
    });

    it('debe limpiar el error contextual del modal de nuevo proveedor al abrirlo o cerrarlo', () => {
      component.newProveedorErrorMessage.set('Error previo');
      component.openNewProveedorModal();
      expect(component.newProveedorErrorMessage()).toBeNull();

      component.newProveedorErrorMessage.set('Otro error');
      component.closeNewProveedorModal();
      expect(component.newProveedorErrorMessage()).toBeNull();
    });
  });
});


