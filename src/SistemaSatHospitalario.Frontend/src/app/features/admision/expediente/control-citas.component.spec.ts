import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { ControlCitasComponent } from './control-citas.component';
import { ExpedienteService } from '../../../core/services/expediente.service';
import { CatalogLookupService } from '../../../core/services/catalog-lookup.service';
import { ServerTimeService } from '../../../core/services/server-time.service';
import { Router } from '@angular/router';

describe('ControlCitasComponent - server time rendering', () => {
  let fixture: ComponentFixture<ControlCitasComponent>;
  let component: ControlCitasComponent;
  let expedienteService: jasmine.SpyObj<ExpedienteService>;

  beforeEach(async () => {
    expedienteService = jasmine.createSpyObj<ExpedienteService>('ExpedienteService', [
      'getControlCitas',
      'exportControlCitasExcel',
      'markAtendida',
      'cancelCita'
    ]);
    expedienteService.getControlCitas.and.returnValue(of([]));

    const catalogLookup = {
      loadEstadosCita: () => of([]),
      estadosCita: () => []
    };

    await TestBed.configureTestingModule({
      imports: [ControlCitasComponent],
      providers: [
        { provide: ExpedienteService, useValue: expedienteService },
        { provide: CatalogLookupService, useValue: catalogLookup },
        { provide: ServerTimeService, useValue: { getServerDate: () => of('2026-12-24') } },
        { provide: Router, useValue: jasmine.createSpyObj('Router', ['navigate']) }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(ControlCitasComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('uses the date returned by the API instead of the browser date', () => {
    expect(component.dateFilter()).toBe('2026-12-24');
    expect(component.getDisplayDateFilter()).toBe('24/12/2026');
    expect(expedienteService.getControlCitas).toHaveBeenCalledWith('2026-12-24');
  });

  it('renders the wall-clock time without shifting it to the browser timezone', () => {
    expect(component.formatServerWallClockTime('2026-12-24T08:35:00Z')).toBe('08:35');
    expect(component.formatServerWallClockTime('2026-12-24T08:35:00-04:00')).toBe('08:35');
    expect(component.formatServerWallClockTime('2026-12-24 08:35:00')).toBe('08:35');
  });
});
