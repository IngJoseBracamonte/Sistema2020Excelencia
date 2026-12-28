import { ComponentFixture, TestBed } from '@angular/core/testing';
import { SidebarComponent } from './sidebar.component';
import { RouterTestingModule } from '@angular/router/testing';
import { Router } from '@angular/router';
import { HttpClientTestingModule } from '@angular/common/http/testing';
import { AuthService } from '../../../core/services/auth.service';
import { SystemStatusService } from '../../../core/services/system-status.service';
import { signal } from '@angular/core';

const IS_ADMINISTRADOR = 'isAdministrador';
const IS_PARTICULAR_ASSISTANT = 'isParticularAssistant';
const IS_INSURANCE_ASSISTANT = 'isInsuranceAssistant';
const IS_RX_ASSISTANT = 'isRxAssistant';
const IS_TOMOGRAPHY_ASSISTANT = 'isTomographyAssistant';
const IS_SUPERVISOR = 'isSupervisor';
const IS_INVENTORY_SUPERVISOR = 'isInventorySupervisor';
const IS_EMERGENCY_ASSISTANT = 'isEmergencyAssistant';
const IS_HOSPITAL_ASSISTANT = 'isHospitalAssistant';

describe('SidebarComponent', () => {
    let component: SidebarComponent;
    let fixture: ComponentFixture<SidebarComponent>;
    let router: Router;
    let authServiceMock: any;
    let systemStatusMock: any;

    beforeEach(async () => {
        authServiceMock = {
            currentUser: signal({
                token: 'token',
                username: 'admin',
                role: 'Administrador',
                id: '1',
                permissions: [],
                requirePasswordReset: false
            }),
            isAdministrador: jasmine.createSpy(IS_ADMINISTRADOR).and.returnValue(true),
            isParticularAssistant: jasmine.createSpy(IS_PARTICULAR_ASSISTANT).and.returnValue(false),
            isInsuranceAssistant: jasmine.createSpy(IS_INSURANCE_ASSISTANT).and.returnValue(false),
            isRxAssistant: jasmine.createSpy(IS_RX_ASSISTANT).and.returnValue(false),
            isTomographyAssistant: jasmine.createSpy(IS_TOMOGRAPHY_ASSISTANT).and.returnValue(false),
            isSupervisor: jasmine.createSpy(IS_SUPERVISOR).and.returnValue(false),
            isInventorySupervisor: jasmine.createSpy(IS_INVENTORY_SUPERVISOR).and.returnValue(false),
            isEmergencyAssistant: jasmine.createSpy(IS_EMERGENCY_ASSISTANT).and.returnValue(false),
            isHospitalAssistant: jasmine.createSpy(IS_HOSPITAL_ASSISTANT).and.returnValue(false)
        };

        systemStatusMock = {
            latestPullRequest: signal({ number: 166, title: 'Último cambio integrado', url: 'https://github.com/IngJoseBracamonte/Sistema2020Excelencia/pull/166', commitSha: 'abcdef012345', commitDate: '2026-12-28T17:44:32Z' }),
            isLoading: signal(false)
        };

        await TestBed.configureTestingModule({
            imports: [SidebarComponent, RouterTestingModule, HttpClientTestingModule],
            providers: [
                { provide: AuthService, useValue: authServiceMock },
                { provide: SystemStatusService, useValue: systemStatusMock }
            ]
        }).compileComponents();

        router = TestBed.inject(Router);
    });

    it('debe crearse correctamente', () => {
        fixture = TestBed.createComponent(SidebarComponent);
        component = fixture.componentInstance;
        fixture.detectChanges();
        expect(component).toBeTruthy();
    });

    it('debe alternar el estado del dropdown al llamar a toggleDropdown', () => {
        fixture = TestBed.createComponent(SidebarComponent);
        component = fixture.componentInstance;
        fixture.detectChanges();

        expect(component.dropdownsOpen()['caja']).toBeFalse();

        component.toggleDropdown('caja');
        expect(component.dropdownsOpen()['caja']).toBeTrue();

        component.toggleDropdown('caja');
        expect(component.dropdownsOpen()['caja']).toBeFalse();
    });

    it('debe mantener otros dropdowns abiertos al abrir uno nuevo', () => {
        fixture = TestBed.createComponent(SidebarComponent);
        component = fixture.componentInstance;
        fixture.detectChanges();

        component.toggleDropdown('caja');
        expect(component.dropdownsOpen()['caja']).toBeTrue();

        component.toggleDropdown('medica');
        expect(component.dropdownsOpen()['medica']).toBeTrue();
        expect(component.dropdownsOpen()['caja']).toBeTrue();
    });

    it('debe expandir automáticamente el dropdown "caja" si la ruta es /cajas', () => {
        spyOnProperty(router, 'url', 'get').and.returnValue('/cajas');

        fixture = TestBed.createComponent(SidebarComponent);
        component = fixture.componentInstance;
        fixture.detectChanges();

        expect(component.dropdownsOpen()['caja']).toBeTrue();
    });

    it('debe incluir la opción "Sedes & Áreas Clínicas" en el menú de Inventario', () => {
        fixture = TestBed.createComponent(SidebarComponent);
        component = fixture.componentInstance;
        fixture.detectChanges();
        const compiled = fixture.nativeElement as HTMLElement;
        const link = compiled.querySelector('a[routerLink="/inventario/sedes-areas"]');
        expect(link).not.toBeNull();
        expect(link?.textContent).toContain('Sedes & Áreas Clínicas');
    });

    it('debe incluir la opción "Reposición de Insumos" en el menú de Inventario', () => {
        fixture = TestBed.createComponent(SidebarComponent);
        component = fixture.componentInstance;
        fixture.detectChanges();
        const compiled = fixture.nativeElement as HTMLElement;
        const link = compiled.querySelector('a[routerLink="/inventario/reposicion"]');
        expect(link).not.toBeNull();
        expect(link?.textContent).toContain('Reposición de Insumos');
    });

    it('debe mostrar las opciones del módulo de Cirugía para administradores', () => {
        authServiceMock.isAdministrador.and.returnValue(true);
        fixture = TestBed.createComponent(SidebarComponent);
        component = fixture.componentInstance;
        fixture.detectChanges();
        const compiled = fixture.nativeElement as HTMLElement;
        const linkTablero = compiled.querySelector('a[routerLink="/pabellon/tablero"]');
        const linkCalendario = compiled.querySelector('a[routerLink="/pabellon/calendario"]');

        expect(linkTablero).not.toBeNull();
        expect(linkTablero?.textContent).toContain('Tablero de Pacientes');
        expect(linkCalendario).not.toBeNull();
        expect(linkCalendario?.textContent).toContain('Calendario Total');
    });

    it('debe expandir automáticamente el dropdown "cirugia" si la ruta contiene /pabellon', () => {
        spyOnProperty(router, 'url', 'get').and.returnValue('/pabellon/tablero');
        fixture = TestBed.createComponent(SidebarComponent);
        component = fixture.componentInstance;
        fixture.detectChanges();
        expect(component.dropdownsOpen()['cirugia']).toBeTrue();
    });

    it('debe mostrar el último PR integrado en el menú lateral y dirigir al estado del sistema', () => {
        fixture = TestBed.createComponent(SidebarComponent);
        component = fixture.componentInstance;
        fixture.detectChanges();
        const compiled = fixture.nativeElement as HTMLElement;
        const link = compiled.querySelector('a[routerLink="/github-test"]');
        expect(link).not.toBeNull();
        expect(link?.textContent).toContain('v4.0.0');
        expect(link?.textContent).toContain('Último PR en main: #166');
    });
});
