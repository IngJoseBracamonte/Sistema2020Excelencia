import { Component, inject, signal, OnInit, computed, ChangeDetectionStrategy, DestroyRef, HostListener } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { InventoryService } from '../../../core/services/inventory.service';
import { CuentasPorPagarService } from '../../../core/services/cuentas-por-pagar.service';
import { SettingsService } from '../../../core/services/settings.service';
import { CatalogService } from '../../../core/services/catalog.service';
import { Insumo, RecordPurchase, PrincipioActivo, Proveedor } from '../../../core/models/inventory.model';
import { OrdenCompraInventario, PagoProveedor, RegistrarPagoRequest, CatalogoMetodoPagoDto, MONEDA_USD_ID, MONEDA_BS_ID } from '../../../core/models/cuentas-por-pagar.model';
import { SearchFocusDirective } from '../../../shared/directives/search-focus.directive';
import { ModalPagoProveedorComponent } from '../../../shared/components/modal-pago-proveedor/modal-pago-proveedor.component';
import { ModalModificarProveedorComponent } from '../../../shared/components/modal-modificar-proveedor/modal-modificar-proveedor.component';
import { ModalAnularOrdenCompraComponent } from '../../../shared/components/modal-anular-orden-compra/modal-anular-orden-compra.component';
import { parseNumeric } from '../../../core/utils/currency.util';
import { 
  LucideAngularModule, 
  ShoppingCart, 
  Search, 
  Plus, 
  Trash2, 
  Check, 
  AlertCircle,
  Package,
  Layers,
  Building2,
  FileText,
  DollarSign,
  History,
  UserPlus,
  Phone,
  MapPin,
  Info,
  X
} from 'lucide-angular';

interface CartItem {
  insumoId: string;
  codigo: string;
  nombre: string;
  cantidad: number;
  precioCostoUSD: number;
  totalUSD: number;
  precioCostoBs: number;
  totalBs: number;
  aplicaIva: boolean;
  porcentajeIva: number;
  presentacionCompra?: string;
  principiosActivosNames?: string[];
  descuentoRenglon?: number;
}

@Component({
  selector: 'app-compras',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule, SearchFocusDirective, ModalPagoProveedorComponent, ModalModificarProveedorComponent, ModalAnularOrdenCompraComponent],
  templateUrl: './compras.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class ComprasComponent implements OnInit {
  private readonly inventoryService = inject(InventoryService);
  private readonly cuentasService = inject(CuentasPorPagarService);
  private readonly settingsService = inject(SettingsService);
  private readonly catalogService = inject(CatalogService);
  private readonly destroyRef = inject(DestroyRef);

  public insumos = signal<Insumo[]>([]);
  public principiosActivosList = signal<PrincipioActivo[]>([]);

  // Catálogo de Métodos de Pago DB-Driven
  public metodosPago = signal<CatalogoMetodoPagoDto[]>([]);

  // Buscador y Selección de Proveedores
  public proveedoresList = signal<Proveedor[]>([]);
  public proveedorSearchTerm = signal<string>('');
  public filteredProveedores = signal<Proveedor[]>([]);
  public selectedProveedor = signal<Proveedor | null>(null);
  public showProveedorDropdown = signal<boolean>(false);

  // Modal para Crear Nuevo Proveedor
  public showNewProveedorModal = signal<boolean>(false);
  public newProveedorRif = signal<string>('');
  public newProveedorRazonSocial = signal<string>('');
  public newProveedorDireccion = signal<string>('');
  public newProveedorTelefono = signal<string>('');
  public newProveedorRetencionIva = signal<number>(75.00);
  public isSavingProveedor = signal<boolean>(false);
  public newProveedorErrorMessage = signal<string | null>(null);

  // Datos de Proveedor e Insumo
  public proveedorNombreInput = signal<string>('');
  public numeroFacturaInput = signal<string>('');
  public tasaOficial = signal<number>(50.00);
  public tasaCompra = signal<number>(50.00);
  public currencyMode = signal<'USD' | 'BS'>('USD');

  // Búsqueda e Insumo Seleccionado
  public purchaseSearchTerm = signal<string>('');
  public filteredInsumos = signal<Insumo[]>([]);
  public totalCoincidentesInsumos = signal<number>(0);
  public selectedInsumo = signal<Insumo | null>(null);

  // Formulario por renglón (Modalidad de Cantidad, Costo e IVA)
  public quantityMode = signal<'paquete' | 'unidad'>('unidad');
  public purchasePackages = signal<number>(1);
  public purchaseUnitsPerPackage = signal<number>(1);
  public purchaseQty = signal<number>(1);
  public costMode = signal<'total' | 'unitario'>('total');
  public purchaseCost = signal<number>(0);
  public purchaseDescuentoRenglon = signal<number>(0); // Descuento opcional por renglón (%)
  public purchaseAplicaIva = signal<boolean>(true); // Por defecto gravado con IVA 16%
  public purchasePorcentajeIva = signal<number>(16.00);

  // Retención de IVA (SENIAT): 0% (Completo), 75% (General SENIAT), 100% (Total SENIAT)
  public retencionIvaPorcentaje = signal<number>(75);
  
  // Descuento por Volumen / Comercial de Factura (Modalidad: Porcentaje %, Monto en Bs., Monto en USD)
  public descuentoModo = signal<'porcentaje' | 'montoBs' | 'montoUSD'>('porcentaje');
  public descuentoPorcentaje = signal<number>(0);
  public descuentoMontoInput = signal<number>(0);

  // Carrito de Compras
  public cart = signal<CartItem[]>([]);
  public isSubmitting = signal<boolean>(false);

  // Condición de Pago al Registrar la Compra (Por Pagar / Crédito vs Pagado / De Contado)
  public condicionPagoCompra = signal<'PorPagar' | 'Pagado'>('PorPagar');
  public metodoPagoCompra = signal<string>('');
  public referenciaPagoCompra = signal<string>('');
  public observacionesPagoCompra = signal<string>('');

  // Órdenes de Compra y Cuentas por Pagar (Compartido)
  public activeOrdenTab = signal<'ordenes' | 'historial'>('ordenes');
  public ordenes = signal<OrdenCompraInventario[]>([]);
  public historialPagos = signal<PagoProveedor[]>([]);
  public isLoadingOrdenes = signal<boolean>(false);
  public estadoFilter = signal<'PorPagar' | 'Pagado' | 'Todos'>('PorPagar');
  public ordenSearchQuery = signal<string>('');

  // Modal de Pago / Abono (Compartido con Cuentas por Pagar)
  public showPaymentModal = signal<boolean>(false);
  public selectedOrden = signal<OrdenCompraInventario | null>(null);

  // Modal de Anulación (Soft Delete - Borrar)
  public showAnularOrdenModal = signal<boolean>(false);
  public ordenParaAnular = signal<OrdenCompraInventario | null>(null);
  public motivoAnulacionInput = signal<string>('');
  public isAnulandoOrden = signal<boolean>(false);
  public anularOrdenErrorMessage = signal<string | null>(null);

  // Modal de Modificación de Proveedor (Corrección con Auditoría)
  public showModificarProveedorModal = signal<boolean>(false);
  public ordenParaModificarProveedor = signal<OrdenCompraInventario | null>(null);
  public nuevoProveedorIdSeleccionado = signal<string>('');
  public motivoModificacionProveedorInput = signal<string>('');
  public isModificandoProveedor = signal<boolean>(false);
  public modificarProveedorErrorMessage = signal<string | null>(null);

  // Mensajes de Alerta
  public successMessage = signal<string | null>(null);
  public errorMessage = signal<string | null>(null);

  readonly icons = {
    ShoppingCart,
    Search,
    Plus,
    Trash2,
    Check,
    AlertCircle,
    Package,
    Layers,
    Building2,
    FileText,
    DollarSign,
    History,
    UserPlus,
    Phone,
    MapPin,
    Info,
    X
  };

  public redondearCuatroDecimales(valor: number): number {
    return Math.round(valor * 10000) / 10000;
  }

  public redondearDosDecimales(valor: number): number {
    return Math.round(valor * 100) / 100;
  }

  public parseNumeric(val: any): number {
    return parseNumeric(val);
  }

  public totalKardexUnits = computed<number>(() => {
    if (this.quantityMode() === 'paquete') {
      const p = Math.max(0, Number(this.purchasePackages()));
      const u = Math.max(0, Number(this.purchaseUnitsPerPackage()));
      return Math.round(p * u);
    }
    return Math.max(0, Number(this.purchaseQty()));
  });

  public calculatedTotalCost = computed<number>(() => {
    const totalUnits = this.totalKardexUnits();
    const packages = this.quantityMode() === 'paquete' ? Number(this.purchasePackages()) : 1;
    const descRenglon = Math.max(0, Math.min(100, Number(this.purchaseDescuentoRenglon()) || 0));
    const factorDescuento = descRenglon > 0 ? (1 - (descRenglon / 100)) : 1;
    const cost = Number(this.purchaseCost()) * factorDescuento;
    const tasa = Number(this.tasaCompra()) > 0 ? Number(this.tasaCompra()) : 1;
    if (totalUnits <= 0) return 0;

    if (this.currencyMode() === 'BS') {
      if (this.costMode() === 'total') {
        return this.redondearDosDecimales(cost / tasa);
      }
      const factorUnidades = this.quantityMode() === 'paquete' ? packages : totalUnits;
      return this.redondearDosDecimales((factorUnidades * cost) / tasa);
    }

    if (this.costMode() === 'total') {
      return this.redondearDosDecimales(cost);
    }
    if (this.quantityMode() === 'paquete') {
      return this.redondearDosDecimales(packages * cost);
    }
    return this.redondearDosDecimales(totalUnits * cost);
  });

  public calculatedTotalCostBs = computed<number>(() => {
    const totalUnits = this.totalKardexUnits();
    const packages = this.quantityMode() === 'paquete' ? Number(this.purchasePackages()) : 1;
    const descRenglon = Math.max(0, Math.min(100, Number(this.purchaseDescuentoRenglon()) || 0));
    const factorDescuento = descRenglon > 0 ? (1 - (descRenglon / 100)) : 1;
    const cost = Number(this.purchaseCost()) * factorDescuento;
    const tasa = Number(this.tasaCompra()) > 0 ? Number(this.tasaCompra()) : 1;
    if (totalUnits <= 0) return 0;

    if (this.currencyMode() === 'BS') {
      if (this.costMode() === 'total') {
        return this.redondearDosDecimales(cost);
      }
      if (this.quantityMode() === 'paquete') {
        return this.redondearDosDecimales(packages * cost);
      }
      return this.redondearDosDecimales(totalUnits * cost);
    }

    return this.redondearDosDecimales(this.calculatedTotalCost() * tasa);
  });

  public calculatedUnitCostBs = computed<number>(() => {
    const totalUnits = this.totalKardexUnits();
    if (totalUnits <= 0) return 0;
    return this.redondearDosDecimales(this.calculatedTotalCostBs() / totalUnits);
  });

  public calculatedUnitCost = computed<number>(() => {
    const totalUnits = this.totalKardexUnits();
    const tasa = Number(this.tasaCompra()) > 0 ? Number(this.tasaCompra()) : 1;
    if (totalUnits <= 0) return 0;

    if (this.currencyMode() === 'BS') {
      return this.redondearCuatroDecimales(this.calculatedUnitCostBs() / tasa);
    }
    return this.redondearCuatroDecimales(this.calculatedTotalCost() / totalUnits);
  });

  public calculatedCostPerPackageBs = computed<number>(() => {
    const packages = this.quantityMode() === 'paquete' ? Number(this.purchasePackages()) : 1;
    if (packages <= 0) return 0;
    return this.redondearDosDecimales(this.calculatedTotalCostBs() / packages);
  });

  public calculatedCostPerPackage = computed<number>(() => {
    const packages = this.quantityMode() === 'paquete' ? Number(this.purchasePackages()) : 1;
    const tasa = Number(this.tasaCompra()) > 0 ? Number(this.tasaCompra()) : 1;
    if (packages <= 0) return 0;

    if (this.currencyMode() === 'BS') {
      return this.redondearCuatroDecimales(this.calculatedCostPerPackageBs() / tasa);
    }
    return this.redondearCuatroDecimales(this.calculatedTotalCost() / packages);
  });

  // Subtotales brutos sin descuento
  public subtotalBrutoUSD = computed(() => {
    return this.redondearDosDecimales(
      this.cart().reduce((sum, item) => sum + item.totalUSD, 0)
    );
  });

  public subtotalBrutoBs = computed(() => {
    return this.redondearDosDecimales(
      this.cart().reduce((sum, item) => sum + item.totalBs, 0)
    );
  });

  public montoDescuentoBs = computed(() => {
    const modo = this.descuentoModo();
    if (modo === 'montoBs') {
      return this.redondearDosDecimales(this.descuentoMontoInput());
    }
    if (modo === 'montoUSD') {
      const tasa = this.tasaCompra() > 0 ? this.tasaCompra() : 1;
      return this.redondearDosDecimales(this.descuentoMontoInput() * tasa);
    }
    const pct = this.descuentoPorcentaje();
    if (pct <= 0) return 0;
    return this.redondearDosDecimales(this.subtotalBrutoBs() * (pct / 100));
  });

  public montoDescuentoUSD = computed(() => {
    const modo = this.descuentoModo();
    if (modo === 'montoUSD') {
      return this.redondearDosDecimales(this.descuentoMontoInput());
    }
    if (modo === 'montoBs') {
      const tasa = this.tasaCompra() > 0 ? this.tasaCompra() : 1;
      return this.redondearDosDecimales(this.descuentoMontoInput() / tasa);
    }
    const pct = this.descuentoPorcentaje();
    if (pct <= 0) return 0;
    const tasa = this.tasaCompra() > 0 ? this.tasaCompra() : 1;
    const tieneItemsBs = this.cart().some(i => i.totalBs > 0);
    if (tieneItemsBs && tasa > 1) {
      return this.redondearDosDecimales(this.montoDescuentoBs() / tasa);
    }
    return this.redondearDosDecimales(this.subtotalBrutoUSD() * (pct / 100));
  });

  public descuentoPorcentajeCalculado = computed(() => {
    const modo = this.descuentoModo();
    if (modo === 'porcentaje') {
      return this.descuentoPorcentaje();
    }
    const subtotal = modo === 'montoBs' ? this.subtotalBrutoBs() : this.subtotalBrutoUSD();
    const monto = modo === 'montoBs' ? this.montoDescuentoBs() : this.montoDescuentoUSD();
    if (subtotal <= 0 || monto <= 0) return 0;
    return this.redondearDosDecimales((monto / subtotal) * 100);
  });

  // Equivalentes en Bolívares (Bs.) acumulados con precisión directa desde cada renglón
  public baseImponibleBs = computed(() => {
    const raw = this.cart().filter(i => i.aplicaIva).reduce((sum, item) => sum + item.totalBs, 0);
    const subtotal = this.subtotalBrutoBs();
    const desc = this.montoDescuentoBs();
    if (subtotal <= 0 || desc <= 0) return this.redondearDosDecimales(raw);
    const descGravado = desc * (raw / subtotal);
    return this.redondearDosDecimales(Math.max(0, raw - descGravado));
  });

  public baseExentaBs = computed(() => {
    const raw = this.cart().filter(i => !i.aplicaIva).reduce((sum, item) => sum + item.totalBs, 0);
    const subtotal = this.subtotalBrutoBs();
    const desc = this.montoDescuentoBs();
    if (subtotal <= 0 || desc <= 0) return this.redondearDosDecimales(raw);
    const descExento = desc * (raw / subtotal);
    return this.redondearDosDecimales(Math.max(0, raw - descExento));
  });

  public totalIvaBs = computed(() => {
    const gravados = this.cart().filter(i => i.aplicaIva);
    if (gravados.length === 0) return 0;
    // Cálculo tributario SENIAT por alícuota sobre base imponible neta
    const subtotal = this.subtotalBrutoBs();
    const desc = this.montoDescuentoBs();
    const ratio = subtotal > 0 && desc > 0 ? Math.max(0, 1 - (desc / subtotal)) : 1;
    const porcentajes = Array.from(new Set(gravados.map(i => i.porcentajeIva)));
    let total = 0;
    for (const pct of porcentajes) {
      const baseAlicuota = gravados.filter(i => i.porcentajeIva === pct).reduce((sum, item) => sum + item.totalBs, 0);
      total += this.redondearDosDecimales((baseAlicuota * ratio) * (pct / 100));
    }
    return this.redondearDosDecimales(total);
  });

  public totalFacturaBs = computed(() => {
    return this.redondearDosDecimales(
      this.baseImponibleBs() + this.baseExentaBs() + this.totalIvaBs()
    );
  });

  public montoIvaRetenidoBs = computed(() => {
    const ivaBs = this.totalIvaBs();
    const ret = this.retencionIvaPorcentaje();
    if (ivaBs <= 0 || ret <= 0) return 0;
    return this.redondearDosDecimales(ivaBs * (ret / 100));
  });

  public montoPagarProveedorBs = computed(() => {
    return this.redondearDosDecimales(
      Math.max(0, this.totalFacturaBs() - this.montoIvaRetenidoBs())
    );
  });

  public ivaNoRetenidoBs = computed(() => {
    return this.redondearDosDecimales(Math.max(0, this.totalIvaBs() - this.montoIvaRetenidoBs()));
  });

  // Cálculos Tributarios y Desglose de Factura (SENIAT) en USD (Moneda Base del Sistema)
  public baseImponibleGravadaUSD = computed(() => {
    const tasa = this.tasaCompra() > 0 ? this.tasaCompra() : 1;
    const tieneItemsBs = this.cart().some(i => i.totalBs > 0);
    if (tieneItemsBs && tasa > 1) {
      return this.redondearDosDecimales(this.baseImponibleBs() / tasa);
    }
    const raw = this.cart().filter(i => i.aplicaIva).reduce((sum, item) => sum + item.totalUSD, 0);
    const subtotal = this.subtotalBrutoUSD();
    const desc = this.montoDescuentoUSD();
    if (subtotal <= 0 || desc <= 0) return this.redondearDosDecimales(raw);
    const descGravado = desc * (raw / subtotal);
    return this.redondearDosDecimales(Math.max(0, raw - descGravado));
  });

  public baseExentaUSD = computed(() => {
    const tasa = this.tasaCompra() > 0 ? this.tasaCompra() : 1;
    const tieneItemsBs = this.cart().some(i => i.totalBs > 0);
    if (tieneItemsBs && tasa > 1) {
      return this.redondearDosDecimales(this.baseExentaBs() / tasa);
    }
    const raw = this.cart().filter(i => !i.aplicaIva).reduce((sum, item) => sum + item.totalUSD, 0);
    const subtotal = this.subtotalBrutoUSD();
    const desc = this.montoDescuentoUSD();
    if (subtotal <= 0 || desc <= 0) return this.redondearDosDecimales(raw);
    const descExento = desc * (raw / subtotal);
    return this.redondearDosDecimales(Math.max(0, raw - descExento));
  });

  public totalIvaUSD = computed(() => {
    const tasa = this.tasaCompra() > 0 ? this.tasaCompra() : 1;
    const tieneItemsBs = this.cart().some(i => i.totalBs > 0);
    if (tieneItemsBs && tasa > 1) {
      return this.redondearDosDecimales(this.totalIvaBs() / tasa);
    }
    const gravados = this.cart().filter(i => i.aplicaIva);
    if (gravados.length === 0) return 0;
    const subtotal = this.subtotalBrutoUSD();
    const desc = this.montoDescuentoUSD();
    const ratio = subtotal > 0 && desc > 0 ? Math.max(0, 1 - (desc / subtotal)) : 1;
    const porcentajes = Array.from(new Set(gravados.map(i => i.porcentajeIva)));
    let total = 0;
    for (const pct of porcentajes) {
      const baseAlicuotaUSD = gravados.filter(i => i.porcentajeIva === pct).reduce((sum, item) => sum + item.totalUSD, 0);
      total += this.redondearDosDecimales((baseAlicuotaUSD * ratio) * (pct / 100));
    }
    return this.redondearDosDecimales(total);
  });

  public totalFacturaUSD = computed(() => {
    return this.redondearDosDecimales(
      this.baseImponibleGravadaUSD() + this.baseExentaUSD() + this.totalIvaUSD()
    );
  });

  public montoIvaRetenidoUSD = computed(() => {
    const iva = this.totalIvaUSD();
    const ret = this.retencionIvaPorcentaje();
    if (iva <= 0 || ret <= 0) return 0;
    return this.redondearDosDecimales(iva * (ret / 100));
  });

  public montoPagarProveedorUSD = computed(() => {
    return this.redondearDosDecimales(
      Math.max(0, this.totalFacturaUSD() - this.montoIvaRetenidoUSD())
    );
  });

  public ivaNoRetenidoUSD = computed(() => {
    return this.redondearDosDecimales(Math.max(0, this.totalIvaUSD() - this.montoIvaRetenidoUSD()));
  });

  public cartTotal = computed(() => {
    return this.totalFacturaUSD();
  });

  ngOnInit() {
    this.settingsService.tasa$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(val => {
        if (val > 0) {
          this.tasaOficial.set(val);
          if (this.tasaCompra() === 50.00 || this.tasaCompra() <= 0) {
            this.tasaCompra.set(val);
          }
        }
      });

    this.loadMetodosPagoDb();
    this.loadInsumos();
    this.loadPrincipiosActivos();
    this.loadProveedores();
    this.cargarOrdenes();
  }

  loadMetodosPagoDb(): void {
    this.catalogService.getPaymentMethods().subscribe({
      next: (res: any[]) => {
        const mapped: CatalogoMetodoPagoDto[] = (res || []).map(x => ({
          id: String(x.id || x.valor || x.value || x.nombre),
          nombre: x.nombre || x.name || x.valor,
          monedaId: (x.grupoMoneda === 2 || x.grupoMoneda === 'VES' || (x.nombre || '').toUpperCase().includes('BS') || (x.nombre || '').toUpperCase().includes('PAGO MÓVIL') || (x.nombre || '').toUpperCase().includes('PUNTO')) ? MONEDA_BS_ID : MONEDA_USD_ID,
          activo: x.activo ?? true
        })).filter(m => m.activo);

        this.metodosPago.set(mapped);
        if (!this.metodoPagoCompra() && mapped.length > 0) {
          this.metodoPagoCompra.set(mapped[0].nombre);
        }
      },
      error: () => {
        const defaultMethods: CatalogoMetodoPagoDto[] = [
          { id: '1', nombre: 'EFECTIVO USD ($)', monedaId: MONEDA_USD_ID, activo: true },
          { id: '2', nombre: 'ZELLE ($)', monedaId: MONEDA_USD_ID, activo: true },
          { id: '3', nombre: 'TRANSFERENCIA USD ($)', monedaId: MONEDA_USD_ID, activo: true },
          { id: '4', nombre: 'PAGO MÓVIL (Bs.)', monedaId: MONEDA_BS_ID, activo: true },
          { id: '5', nombre: 'TRANSFERENCIA (Bs.)', monedaId: MONEDA_BS_ID, activo: true },
          { id: '6', nombre: 'EFECTIVO (Bs.)', monedaId: MONEDA_BS_ID, activo: true },
          { id: '7', nombre: 'PUNTO DE VENTA (Bs.)', monedaId: MONEDA_BS_ID, activo: true }
        ];
        this.metodosPago.set(defaultMethods);
        if (!this.metodoPagoCompra() && defaultMethods.length > 0) {
          this.metodoPagoCompra.set(defaultMethods[0].nombre);
        }
      }
    });
  }

  loadProveedores(query?: string) {
    this.inventoryService.getProveedores(query).subscribe({
      next: (res) => {
        this.proveedoresList.set(res || []);
        this.filteredProveedores.set((res || []).slice(0, 25));
      },
      error: (err) => console.error('Error al cargar proveedores', err)
    });
  }

  onProveedorSearchChange(val: string) {
    this.proveedorSearchTerm.set(val);
    const term = val.trim().toLowerCase();
    if (term) {
      const matches = this.proveedoresList().filter(p => 
        p.razonSocial.toLowerCase().includes(term) ||
        p.rif.toLowerCase().includes(term)
      );
      this.filteredProveedores.set(matches.slice(0, 25));
    } else {
      this.filteredProveedores.set(this.proveedoresList().slice(0, 25));
    }
    this.showProveedorDropdown.set(true);
  }

  public openProveedorDropdown(): void {
    const term = this.proveedorSearchTerm().trim().toLowerCase();
    if (term) {
      const matches = this.proveedoresList().filter(p => 
        p.razonSocial.toLowerCase().includes(term) ||
        p.rif.toLowerCase().includes(term)
      );
      this.filteredProveedores.set(matches.slice(0, 25));
    } else {
      this.filteredProveedores.set(this.proveedoresList().slice(0, 25));
    }
    this.showProveedorDropdown.set(true);
  }

  public closeProveedorDropdown(): void {
    this.showProveedorDropdown.set(false);
  }

  selectProveedor(prov: Proveedor) {
    this.selectedProveedor.set(prov);
    this.proveedorNombreInput.set(prov.razonSocial);
    this.proveedorSearchTerm.set(`${prov.razonSocial} (${prov.rif})`);
    this.showProveedorDropdown.set(false);

    // Auto-configurar retención predeterminada configurada para este proveedor
    const ret = prov.porcentajeRetencionIva ?? 75.00;
    this.retencionIvaPorcentaje.set(ret);
  }

  clearSelectedProveedor() {
    this.selectedProveedor.set(null);
    this.proveedorNombreInput.set('');
    this.proveedorSearchTerm.set('');
    this.showProveedorDropdown.set(false);
  }

  openNewProveedorModal() {
    this.newProveedorRif.set('');
    this.newProveedorRazonSocial.set('');
    this.newProveedorDireccion.set('');
    this.newProveedorTelefono.set('');
    this.newProveedorRetencionIva.set(75.00);
    this.newProveedorErrorMessage.set(null);
    this.showNewProveedorModal.set(true);
  }

  closeNewProveedorModal() {
    this.newProveedorErrorMessage.set(null);
    this.showNewProveedorModal.set(false);
  }

  saveNewProveedor() {
    const rif = this.newProveedorRif().trim();
    const razonSocial = this.newProveedorRazonSocial().trim();

    if (!rif) {
      this.newProveedorErrorMessage.set('El RIF del proveedor es requerido.');
      return;
    }
    if (!razonSocial) {
      this.newProveedorErrorMessage.set('La Razón Social del proveedor es requerida.');
      return;
    }

    this.newProveedorErrorMessage.set(null);
    this.isSavingProveedor.set(true);
    this.inventoryService.createProveedor({
      rif,
      razonSocial,
      direccion: this.newProveedorDireccion().trim() || undefined,
      telefono: this.newProveedorTelefono().trim() || undefined,
      porcentajeRetencionIva: this.newProveedorRetencionIva()
    }).subscribe({
      next: (newProv) => {
        this.isSavingProveedor.set(false);
        this.closeNewProveedorModal();
        this.showSuccess(`Proveedor '${newProv.razonSocial}' registrado exitosamente.`);
        this.loadProveedores();
        this.selectProveedor(newProv);
      },
      error: (err) => {
        this.isSavingProveedor.set(false);
        this.newProveedorErrorMessage.set(err.error?.message || 'Error al guardar el nuevo proveedor.');
      }
    });
  }

  loadInsumos() {
    this.inventoryService.getInsumos(true).subscribe({
      next: (res) => this.insumos.set(res),
      error: (err) => console.error('Error al cargar insumos', err)
    });
  }

  loadPrincipiosActivos() {
    this.inventoryService.getPrincipiosActivos().subscribe({
      next: (res) => this.principiosActivosList.set(res),
      error: (err) => console.error('Error al cargar principios activos', err)
    });
  }

  cargarOrdenes() {
    this.isLoadingOrdenes.set(true);
    if (this.activeOrdenTab() === 'ordenes') {
      this.cuentasService.getOrdenes(
        this.estadoFilter(),
        this.ordenSearchQuery()
      ).subscribe({
        next: (data) => {
          this.ordenes.set(data || []);
          this.isLoadingOrdenes.set(false);
        },
        error: () => {
          this.ordenes.set([]);
          this.isLoadingOrdenes.set(false);
        }
      });
    } else {
      this.cuentasService.getHistorialPagos(
        this.ordenSearchQuery()
      ).subscribe({
        next: (data) => {
          this.historialPagos.set(data || []);
          this.isLoadingOrdenes.set(false);
        },
        error: () => {
          this.historialPagos.set([]);
          this.isLoadingOrdenes.set(false);
        }
      });
    }
  }

  setOrdenTab(tab: 'ordenes' | 'historial') {
    this.activeOrdenTab.set(tab);
    this.cargarOrdenes();
  }

  setEstadoFilter(estado: 'PorPagar' | 'Pagado' | 'Todos') {
    this.estadoFilter.set(estado);
    this.cargarOrdenes();
  }

  onOrdenSearchChange(val: string) {
    this.ordenSearchQuery.set(val);
    this.cargarOrdenes();
  }

  onSearchChange(val: string) {
    this.purchaseSearchTerm.set(val);
    const term = val.trim().toLowerCase();
    if (term.length >= 1) {
      const matches = this.insumos().filter(i => 
        i.nombre.toLowerCase().includes(term) || 
        i.codigo.toLowerCase().includes(term) ||
        (i.principiosActivos?.some(pa => (pa.nombre || '').toLowerCase().includes(term)))
      );
      this.totalCoincidentesInsumos.set(matches.length);
      this.filteredInsumos.set(matches.slice(0, 25));
    } else {
      this.totalCoincidentesInsumos.set(0);
      this.filteredInsumos.set([]);
    }
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    const target = event.target as HTMLElement;
    if (this.showProveedorDropdown() && !target.closest('#proveedorSearchContainer')) {
      this.closeProveedorDropdown();
    }
    if (this.filteredInsumos().length > 0 && !target.closest('#insumoSearchContainer')) {
      this.filteredInsumos.set([]);
    }
  }

  public setCurrencyMode(mode: 'USD' | 'BS'): void {
    if (this.currencyMode() === mode) return;
    const currentCost = this.purchaseCost();
    const tasa = this.tasaCompra() > 0 ? this.tasaCompra() : 1;
    if (mode === 'BS') {
      this.purchaseCost.set(this.redondearDosDecimales(currentCost * tasa));
    } else {
      this.purchaseCost.set(this.redondearCuatroDecimales(currentCost / tasa));
    }
    this.currencyMode.set(mode);
  }

  public setQuantityMode(mode: 'paquete' | 'unidad'): void {
    this.quantityMode.set(mode);
    if (mode === 'unidad') {
      this.purchaseQty.set(this.totalKardexUnits() || 1);
    }
  }

  public onPackagesChange(val: any): void {
    const parsed = this.parseNumeric(val);
    this.purchasePackages.set(parsed > 0 ? parsed : 1);
  }

  public onUnitsPerPackageChange(val: any): void {
    const parsed = this.parseNumeric(val);
    this.purchaseUnitsPerPackage.set(parsed > 0 ? parsed : 1);
  }

  public onTasaCompraChange(val: any): void {
    const parsed = this.parseNumeric(val);
    this.tasaCompra.set(parsed > 0 ? parsed : 1);
  }

  public onPurchaseCostChange(val: any): void {
    this.purchaseCost.set(this.parseNumeric(val));
  }

  public onPurchaseQtyChange(val: any): void {
    this.purchaseQty.set(this.parseNumeric(val));
  }

  public onPorcentajeIvaChange(val: any): void {
    const parsed = this.parseNumeric(val);
    this.purchasePorcentajeIva.set(Math.max(0, parsed));
    this.purchaseAplicaIva.set(parsed > 0);
    if (parsed === 0) {
      this.retencionIvaPorcentaje.set(0);
    }
  }

  public setIvaExento(): void {
    this.purchaseAplicaIva.set(false);
    this.purchasePorcentajeIva.set(0);
    this.retencionIvaPorcentaje.set(0);
  }

  public setIvaGravado(pct: number = 16.00): void {
    this.purchaseAplicaIva.set(true);
    this.purchasePorcentajeIva.set(pct > 0 ? pct : 16.00);
    if (this.retencionIvaPorcentaje() === 0) {
      const defaultRet = this.selectedProveedor()?.porcentajeRetencionIva ?? 75.00;
      this.retencionIvaPorcentaje.set(defaultRet);
    }
  }

  selectInsumo(insumo: Insumo) {
    this.selectedInsumo.set(insumo);
    this.purchaseSearchTerm.set(insumo.nombre);
    this.filteredInsumos.set([]);
    this.quantityMode.set('paquete');
    this.purchasePackages.set(1);
    this.purchaseUnitsPerPackage.set(1);
    this.purchaseQty.set(1);
    this.purchaseDescuentoRenglon.set(0);
    this.costMode.set('total');

    if (this.currencyMode() === 'BS') {
      const tasa = this.tasaCompra() > 0 ? this.tasaCompra() : 1;
      this.purchaseCost.set(this.redondearDosDecimales(insumo.costoUnitarioBaseUSD * tasa));
    } else {
      this.purchaseCost.set(insumo.costoUnitarioBaseUSD);
    }
  }

  addToCart() {
    const item = this.selectedInsumo();
    if (!item) return;

    const qty = this.totalKardexUnits();
    if (qty <= 0) {
      this.showError('La cantidad debe ser mayor a cero.');
      return;
    }

    if (!item.permiteFraccionamiento && !Number.isInteger(qty)) {
      this.showError(`El insumo '${item.nombre}' es de Dosis Entera y no permite fraccionamiento. Ingrese un valor entero.`);
      return;
    }

    if (this.purchaseCost() <= 0) {
      this.showError('El costo del insumo debe ser mayor a cero.');
      return;
    }

    const unitCost = this.calculatedUnitCost();
    if (unitCost <= 0) {
      this.showError('El costo unitario calculado debe ser mayor a cero.');
      return;
    }
    const totalUSD = this.calculatedTotalCost();
    const unitCostBs = this.calculatedUnitCostBs();
    const totalBs = this.calculatedTotalCostBs();
    const aplicaIva = this.purchaseAplicaIva();
    const porcentajeIva = this.purchasePorcentajeIva();
    const descRenglon = this.purchaseDescuentoRenglon();
    const presentacion = this.quantityMode() === 'paquete'
      ? `${this.purchasePackages()} paq × ${this.purchaseUnitsPerPackage()} unid`
      : undefined;

    const paNames = item.principiosActivos ? item.principiosActivos.map(pa => `${pa.nombre} (${pa.concentracion})`) : [];

    const existingIndex = this.cart().findIndex(c => c.insumoId === item.id);
    if (existingIndex > -1) {
      this.cart.update(prev => {
        const updated = [...prev];
        updated[existingIndex].cantidad = qty;
        updated[existingIndex].precioCostoUSD = unitCost;
        updated[existingIndex].totalUSD = totalUSD;
        updated[existingIndex].precioCostoBs = unitCostBs;
        updated[existingIndex].totalBs = totalBs;
        updated[existingIndex].aplicaIva = aplicaIva;
        updated[existingIndex].porcentajeIva = porcentajeIva;
        updated[existingIndex].presentacionCompra = presentacion;
        updated[existingIndex].descuentoRenglon = descRenglon > 0 ? descRenglon : undefined;
        return updated;
      });
    } else {
      this.cart.update(prev => [
        ...prev,
        {
          insumoId: item.id,
          codigo: item.codigo,
          nombre: item.nombre,
          cantidad: qty,
          precioCostoUSD: unitCost,
          totalUSD: totalUSD,
          precioCostoBs: unitCostBs,
          totalBs: totalBs,
          aplicaIva: aplicaIva,
          porcentajeIva: porcentajeIva,
          presentacionCompra: presentacion,
          principiosActivosNames: paNames,
          descuentoRenglon: descRenglon > 0 ? descRenglon : undefined
        }
      ]);
    }

    // Auto-ajustar retención según presencia de IVA en el carrito
    if (this.totalIvaUSD() === 0) {
      this.retencionIvaPorcentaje.set(0);
    } else if (this.retencionIvaPorcentaje() === 0) {
      const defaultRet = this.selectedProveedor()?.porcentajeRetencionIva ?? 75.00;
      this.retencionIvaPorcentaje.set(defaultRet);
    }

    // Reset selección
    this.selectedInsumo.set(null);
    this.purchaseSearchTerm.set('');
    this.quantityMode.set('paquete');
    this.purchasePackages.set(1);
    this.purchaseUnitsPerPackage.set(1);
    this.purchaseQty.set(1);
    this.purchaseCost.set(0);
    this.purchaseDescuentoRenglon.set(0);
    this.costMode.set('total');
    
    // Mantener la modalidad exenta si todos los renglones agregados a la factura son exentos
    const allExempt = this.cart().length > 0 && this.cart().every(x => !x.aplicaIva);
    if (allExempt) {
      this.purchaseAplicaIva.set(false);
      this.purchasePorcentajeIva.set(0);
    } else {
      this.purchaseAplicaIva.set(true);
      this.purchasePorcentajeIva.set(16.00);
    }
  }

  removeFromCart(index: number) {
    this.cart.update(prev => prev.filter((_, i) => i !== index));
    if (this.totalIvaUSD() === 0) {
      this.retencionIvaPorcentaje.set(0);
    }
  }

  public setDescuentoModo(modo: 'porcentaje' | 'montoBs' | 'montoUSD'): void {
    this.descuentoModo.set(modo);
    if (modo === 'porcentaje') {
      const calcPct = this.descuentoPorcentajeCalculado();
      this.descuentoPorcentaje.set(calcPct);
    } else if (modo === 'montoBs') {
      if (this.descuentoMontoInput() === 0 && this.montoDescuentoBs() > 0) {
        this.descuentoMontoInput.set(this.montoDescuentoBs());
      }
    } else if (modo === 'montoUSD') {
      if (this.descuentoMontoInput() === 0 && this.montoDescuentoUSD() > 0) {
        this.descuentoMontoInput.set(this.montoDescuentoUSD());
      }
    }
  }

  public onDescuentoPorcentajeChange(val: any): void {
    this.descuentoModo.set('porcentaje');
    const parsed = this.parseNumeric(val);
    this.descuentoPorcentaje.set(Math.max(0, Math.min(100, parsed)));
    this.descuentoMontoInput.set(this.montoDescuentoBs());
  }

  public onDescuentoMontoChange(val: any): void {
    const parsed = this.parseNumeric(val);
    this.descuentoMontoInput.set(Math.max(0, parsed));
    const modo = this.descuentoModo();
    if (modo === 'montoBs') {
      const subtotal = this.subtotalBrutoBs();
      if (subtotal > 0) {
        this.descuentoPorcentaje.set(this.redondearDosDecimales((parsed / subtotal) * 100));
      }
    } else if (modo === 'montoUSD') {
      const subtotal = this.subtotalBrutoUSD();
      if (subtotal > 0) {
        this.descuentoPorcentaje.set(this.redondearDosDecimales((parsed / subtotal) * 100));
      }
    }
  }

  public onPurchaseDescuentoRenglonChange(val: any): void {
    const parsed = this.parseNumeric(val);
    this.purchaseDescuentoRenglon.set(Math.max(0, Math.min(100, parsed)));
  }

  public clearDescuento(): void {
    this.descuentoPorcentaje.set(0);
    this.descuentoMontoInput.set(0);
  }

  public setCondicionPagoCompra(condicion: 'PorPagar' | 'Pagado'): void {
    this.condicionPagoCompra.set(condicion);
    if (condicion === 'Pagado' && !this.metodoPagoCompra() && this.metodosPago().length > 0) {
      this.metodoPagoCompra.set(this.metodosPago()[0].nombre);
    }
  }

  submitPurchase() {
    if (this.cart().length === 0) {
      this.showError('El carrito de recepción de compras está vacío.');
      return;
    }

    if (this.totalFacturaUSD() <= 0) {
      this.showError('El monto total de la factura de compra debe ser mayor a cero.');
      return;
    }

    this.isSubmitting.set(true);

    const provNombreFinal = this.selectedProveedor()?.razonSocial || 
                           this.proveedorSearchTerm().trim() || 
                           this.proveedorNombreInput().trim() || 
                           'Proveedor General';

    const esPagadoDeContado = this.condicionPagoCompra() === 'Pagado';

    const dto: RecordPurchase = {
      proveedorId: this.selectedProveedor()?.id,
      proveedorNombre: provNombreFinal,
      numeroFactura: this.numeroFacturaInput().trim() || undefined,
      tasaCambio: this.tasaCompra(),
      porcentajeRetencionIva: this.totalIvaUSD() > 0 ? this.retencionIvaPorcentaje() : 0,
      baseImponibleUSD: this.baseImponibleGravadaUSD(),
      baseExentaUSD: this.baseExentaUSD(),
      totalIvaUSD: this.totalIvaUSD(),
      totalFacturaUSD: this.totalFacturaUSD(),
      montoDescuentoUSD: this.montoDescuentoUSD(),
      porcentajeDescuento: this.descuentoPorcentajeCalculado(),
      pagadoDeContado: esPagadoDeContado,
      metodoPago: esPagadoDeContado ? (this.metodoPagoCompra().trim() || 'Contado') : undefined,
      referenciaPago: esPagadoDeContado ? (this.referenciaPagoCompra().trim() || undefined) : undefined,
      observacionesPago: esPagadoDeContado ? (this.observacionesPagoCompra().trim() || undefined) : undefined,
      items: this.cart().map(i => ({
        insumoId: i.insumoId,
        cantidad: i.cantidad,
        precioCostoUSD: i.precioCostoUSD,
        subtotalUSD: i.totalUSD,
        subtotalBs: i.totalBs,
        aplicaIva: i.aplicaIva,
        porcentajeIva: i.porcentajeIva,
        presentacionCompra: i.presentacionCompra
      }))
    };

    this.inventoryService.recordPurchase(dto).subscribe({
      next: () => {
        this.showSuccess(
          esPagadoDeContado
            ? 'Ingreso de compra procesado y registrado como PAGADO (De Contado) exitosamente.'
            : 'Ingreso de compras e inserción en Cuentas por Pagar procesados exitosamente con tasa vinculada.'
        );
        this.cart.set([]);
        this.clearSelectedProveedor();
        this.numeroFacturaInput.set('');
        this.retencionIvaPorcentaje.set(75);
        this.descuentoPorcentaje.set(0);
        this.descuentoMontoInput.set(0);
        this.descuentoModo.set('porcentaje');
        this.purchaseDescuentoRenglon.set(0);
        this.condicionPagoCompra.set('PorPagar');
        this.referenciaPagoCompra.set('');
        this.observacionesPagoCompra.set('');
        this.isSubmitting.set(false);
        this.loadInsumos();
        this.cargarOrdenes();
      },
      error: (err) => {
        this.showError(err.error?.message || 'Error al registrar el ingreso de compras.');
        this.isSubmitting.set(false);
      }
    });
  }

  // --- MÉTODOS DE PAGO Y ABONO (DELEGADOS A MODAL PAGO PROVEEDOR) ---
  openPaymentModal(orden: OrdenCompraInventario) {
    this.selectedOrden.set(orden);
    this.showPaymentModal.set(true);
  }

  closePaymentModal() {
    this.showPaymentModal.set(false);
    this.selectedOrden.set(null);
  }

  onPagoRegistrado() {
    this.cargarOrdenes();
  }

  openAnularOrdenModal(orden: OrdenCompraInventario) {
    this.ordenParaAnular.set(orden);
    this.motivoAnulacionInput.set('');
    this.anularOrdenErrorMessage.set(null);
    this.showAnularOrdenModal.set(true);
  }

  closeAnularOrdenModal() {
    this.showAnularOrdenModal.set(false);
    this.ordenParaAnular.set(null);
    this.motivoAnulacionInput.set('');
    this.anularOrdenErrorMessage.set(null);
  }

  confirmarAnularOrden(motivoFromModal?: string) {
    const orden = this.ordenParaAnular();
    if (!orden) return;

    this.isAnulandoOrden.set(true);
    this.anularOrdenErrorMessage.set(null);
    const motivo = motivoFromModal || this.motivoAnulacionInput().trim() || 'Anulada por equivocación administrativa';

    this.cuentasService.anularOrden(orden.id, motivo)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.isAnulandoOrden.set(false);
          this.closeAnularOrdenModal();
          this.showSuccess(`Factura N° ${orden.numeroFactura} anulada exitosamente. Puede restaurarla desde Configuración > Anulaciones.`);
          this.cargarOrdenes();
          this.loadInsumos();
        },
        error: (err) => {
          this.isAnulandoOrden.set(false);
          this.anularOrdenErrorMessage.set(err.error?.message || 'Error al anular la orden de compra.');
        }
      });
  }

  openModificarProveedorModal(orden: OrdenCompraInventario) {
    this.ordenParaModificarProveedor.set(orden);
    this.nuevoProveedorIdSeleccionado.set(orden.proveedorId || '');
    this.motivoModificacionProveedorInput.set('');
    this.modificarProveedorErrorMessage.set(null);
    this.showModificarProveedorModal.set(true);
  }

  closeModificarProveedorModal() {
    this.showModificarProveedorModal.set(false);
    this.ordenParaModificarProveedor.set(null);
    this.nuevoProveedorIdSeleccionado.set('');
    this.motivoModificacionProveedorInput.set('');
    this.modificarProveedorErrorMessage.set(null);
  }

  confirmarModificarProveedor(event?: { nuevoProveedorId: string; motivo: string }) {
    const orden = this.ordenParaModificarProveedor();
    const nuevoProvId = event?.nuevoProveedorId || this.nuevoProveedorIdSeleccionado();
    if (!orden || !nuevoProvId) return;

    this.isModificandoProveedor.set(true);
    this.modificarProveedorErrorMessage.set(null);
    const motivo = event?.motivo || this.motivoModificacionProveedorInput().trim() || 'Corrección de proveedor por equivocación';

    this.cuentasService.modificarProveedor(orden.id, nuevoProvId, motivo)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.isModificandoProveedor.set(false);
          this.closeModificarProveedorModal();
          this.showSuccess(`Proveedor de la Factura N° ${orden.numeroFactura} actualizado exitosamente.`);
          this.cargarOrdenes();
        },
        error: (err) => {
          this.isModificandoProveedor.set(false);
          this.modificarProveedorErrorMessage.set(err.error?.message || 'Error al modificar el proveedor.');
        }
      });
  }

  private showSuccess(msg: string) {
    this.successMessage.set(msg);
    this.errorMessage.set(null);
    setTimeout(() => this.successMessage.set(null), 5000);
  }

  private showError(msg: string) {
    this.errorMessage.set(msg);
    this.successMessage.set(null);
    setTimeout(() => this.errorMessage.set(null), 5000);
  }
}
