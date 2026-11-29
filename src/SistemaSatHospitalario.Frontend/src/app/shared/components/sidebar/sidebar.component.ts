import { Component, inject, signal, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterLink, RouterLinkActive, Router } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { PermissionService } from '../../../core/services/permission.service';
import { environment } from '../../../../environments/environment';
import {
    LucideAngularModule,
    LayoutDashboard,
    Files,
    Box,
    Users,
    LogOut,
    Settings,
    ClipboardList,
    CreditCard,
    FileText,
    Package,
    Stethoscope,
    Activity,
    Bookmark,
    ChevronDown,
    ShieldCheck,
    BarChart3,
    Github,
    FlaskConical,
    Bed,
    Building,
    Scissors
} from 'lucide-angular';

@Component({
    selector: 'app-sidebar',
    standalone: true,
    imports: [CommonModule, RouterLink, RouterLinkActive, LucideAngularModule],
    templateUrl: './sidebar.component.html'
})
export class SidebarComponent implements OnInit {
    readonly auth = inject(AuthService);
    public readonly permissionService = inject(PermissionService);
    private readonly router = inject(Router);
    public readonly systemVersion = environment.systemVersion;
    public readonly baseSystemVersion = environment.baseSystemVersion;
    public readonly lastPr = environment.lastPr;
    public readonly lastPrTitle = environment.lastPrTitle;

    public dropdownsOpen = signal({
        caja: false,
        reportes: false,
        medica: false,
        settings: false,
        facturacion: false,
        enfermeria: false,
        cirugia: false,
        inventario: false
    });

    ngOnInit() {
        const url = this.router.url;
        if (url.includes('/cajas') || url.includes('/catalog')) {
            this.dropdownsOpen.set({ ...this.dropdownsOpen(), caja: true });
        }
        if (url.includes('/admin/audit') || url.includes('/cxc') || url.includes('/rx-orders') || url.includes('/expedientes') || url.includes('/expediente-facturacion') || url.includes('/control-citas')) {
            this.dropdownsOpen.set({ ...this.dropdownsOpen(), reportes: true });
        }
        if (url.includes('/medicos') || url.includes('/especialidades')) {
            this.dropdownsOpen.set({ ...this.dropdownsOpen(), medica: true });
        }
        if (url.includes('/settings') || url.includes('/admin/reset-requests') || url.includes('/tickets')) {
            this.dropdownsOpen.set({ ...this.dropdownsOpen(), settings: true });
        }
        if (url.includes('/facturacion')) {
            this.dropdownsOpen.set({ ...this.dropdownsOpen(), facturacion: true });
        }
        if (url.includes('/enfermeria')) {
            this.dropdownsOpen.set({ ...this.dropdownsOpen(), enfermeria: true });
        }
        if (url.includes('/pabellon')) {
            this.dropdownsOpen.set({ ...this.dropdownsOpen(), cirugia: true });
        }
        if (url.includes('/inventario')) {
            this.dropdownsOpen.set({ ...this.dropdownsOpen(), inventario: true });
        }
    }

    readonly icons = {
        Dashboard: LayoutDashboard,
        Billing: Files,
        Cajas: Box,
        Orders: ClipboardList,
        Settings: Settings,
        User: Users,
        Logout: LogOut,
        AR: CreditCard,
        History: FileText,
        Catalog: Package,
        Doctor: Stethoscope,
        RX: Activity,
        Enfermeria: Activity,
        Category: Bookmark,
        ChevronDown: ChevronDown,
        Audit: ShieldCheck,
        ShieldCheck: ShieldCheck,
        Reportes: BarChart3,
        Github: Github,
        Lab: FlaskConical,
        Bed: Bed,
        Building: Building,
        Scissors: Scissors
    };

    toggleDropdown(key: 'caja' | 'medica' | 'settings' | 'reportes' | 'facturacion' | 'enfermeria' | 'cirugia' | 'inventario') {
        this.dropdownsOpen.update(prev => ({
            ...prev,
            [key]: !prev[key as keyof typeof prev]
        }));
    }

    // Role Helpers (Senior Pattern)
    isAdmin(): boolean {
        return this.auth.isAdministrador();
    }

    isParticularAssistant(): boolean {
        return this.auth.isParticularAssistant();
    }

    isInsuranceAssistant(): boolean {
        return this.auth.isInsuranceAssistant();
    }

    isRxAssistant(): boolean {
        return this.auth.isRxAssistant();
    }

    isTomographyAssistant(): boolean {
        return this.auth.isTomographyAssistant();
    }

    isAdministrativeGroup(): boolean {
        return this.isAdmin() || this.isParticularAssistant() || this.isInsuranceAssistant() || this.isSupervisor();
    }

    isSupervisor(): boolean {
        return this.auth.isSupervisor();
    }

    isEmergencyAssistant(): boolean {
        return this.auth.isEmergencyAssistant();
    }

    isHospitalAssistant(): boolean {
        return this.auth.isHospitalAssistant();
    }
}
