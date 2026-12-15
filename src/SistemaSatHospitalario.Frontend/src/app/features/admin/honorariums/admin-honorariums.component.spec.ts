import { ComponentFixture, TestBed } from '@angular/core/testing';
import { AdminHonorariumsComponent } from './admin-honorariums.component';
import { Medico, MedicoService, DoctorHonorariumSummaryDto } from '../../../core/services/medico.service';
import { of, throwError } from 'rxjs';
import * as fileDownloadUtil from '../../../core/utils/file-download.util';

describe('AdminHonorariumsComponent', () => {
  let component: AdminHonorariumsComponent;
  let fixture: ComponentFixture<AdminHonorariumsComponent>;
  let mockMedicoService: jasmine.SpyObj<MedicoService>;

  const mockMedicos: Medico[] = [
    { id: '769e0982-1111-2222-3333-444455556666', nombre: 'DR. ANGEL VILLASMIL', especialidad: 'Traumatología', activo: true },
    { id: '8d8e8f94-2222-3333-4444-555566667777', nombre: 'RAUL HERRERA', especialidad: 'Medicina General', activo: true }
  ];

  const mockHonorarios: DoctorHonorariumSummaryDto[] = [
    {
      medicoId: '769e0982-1111-2222-3333-444455556666',
      medicoNombre: 'DR. ANGEL VILLASMIL',
      especialidad: 'Traumatología',
      cantidadServicios: 1,
      totalHonorarios: 40.00,
      desglose: [
        { categoria: 'CONSULTA', cantidad: 1, total: 40.00 }
      ],
      detalles: [
        {
          detalleId: '11111111-1111-1111-1111-111111111111',
          fecha: '2026-11-20T09:00:00',
          pacienteNombre: 'PACIENTE PRUEBA',
          pacienteCedula: 'V-12345678',
          descripcion: 'CONSULTA TRAUMATOLOGIA',
          categoria: 'CONSULTA',
          precioServicio: 40.00,
          cantidad: 1,
          montoHonorario: 40.00
        }
      ]
    },
    {
      medicoId: '8d8e8f94-2222-3333-4444-555566667777',
      medicoNombre: 'RAUL HERRERA',
      especialidad: 'Medicina General',
      cantidadServicios: 1,
      totalHonorarios: 50.00,
      desglose: [
        { categoria: 'CONSULTA', cantidad: 1, total: 50.00 }
      ],
      detalles: []
    }
  ];

  beforeEach(async () => {
    mockMedicoService = jasmine.createSpyObj<MedicoService>('MedicoService', [
      'getAll',
      'getHonorariumSummary',
      'descargarReporteHonorariosPdf',
      'descargarReporteHonorariosExcel'
    ]);

    mockMedicoService.getAll.and.returnValue(of(mockMedicos));
    mockMedicoService.getHonorariumSummary.and.returnValue(of(mockHonorarios));
    mockMedicoService.descargarReporteHonorariosPdf.and.returnValue(of(new Blob(['%PDF-1.4'], { type: 'application/pdf' })));
    mockMedicoService.descargarReporteHonorariosExcel.and.returnValue(of(new Blob(['PK'], { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' })));

    await TestBed.configureTestingModule({
      imports: [AdminHonorariumsComponent],
      providers: [
        { provide: MedicoService, useValue: mockMedicoService }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(AdminHonorariumsComponent);
    component = fixture.componentInstance;
  });

  it('debe crearse e invocar la carga de honorarios y médicos en ngOnInit', () => {
    fixture.detectChanges();
    expect(component).toBeTruthy();
    expect(mockMedicoService.getAll).toHaveBeenCalled();
    expect(mockMedicoService.getHonorariumSummary).toHaveBeenCalled();
    expect(component.data()).toHaveSize(2);
    expect(component.medicos()).toHaveSize(2);
  });

  it('debe calcular totales acumulados, cantidad de servicios y promedio con precisión', () => {
    fixture.detectChanges();
    expect(component.totalAcumulado()).toBe(90.00);
    expect(component.totalServicios()).toBe(2);
    expect(component.promedioPorServicio()).toBe(45.00);
  });

  it('debe llamar a descargarReporteHonorariosPdf y abrir el blob al ejecutar imprimirReporte', () => {
    const openBlobSpy = spyOn(fileDownloadUtil, 'openBlobInNewTab');
    fixture.detectChanges();

    component.imprimirReporte();

    expect(mockMedicoService.descargarReporteHonorariosPdf).toHaveBeenCalledWith(
      component.startDate(),
      component.endDate(),
      null,
      component.startTime(),
      component.endTime()
    );
    expect(openBlobSpy).toHaveBeenCalled();
    expect(component.isGeneratingPdf()).toBeFalse();
  });

  it('debe filtrar por médico y emitir reporte individual en PDF y Excel', () => {
    const openBlobSpy = spyOn(fileDownloadUtil, 'openBlobInNewTab');
    const downloadSpy = spyOn(fileDownloadUtil, 'triggerFileDownload');
    fixture.detectChanges();

    const docId = '769e0982-1111-2222-3333-444455556666';
    component.selectedMedicoId.set(docId);
    component.calcular();

    expect(mockMedicoService.getHonorariumSummary).toHaveBeenCalledWith(
      component.startDate(),
      component.endDate(),
      docId,
      component.startTime(),
      component.endTime()
    );

    const mockEvent = new MouseEvent('click');
    spyOn(mockEvent, 'stopPropagation');
    component.imprimirReporteIndividual(docId, mockEvent);

    expect(mockEvent.stopPropagation).toHaveBeenCalled();
    expect(mockMedicoService.descargarReporteHonorariosPdf).toHaveBeenCalledWith(
      component.startDate(),
      component.endDate(),
      docId,
      component.startTime(),
      component.endTime()
    );
    expect(openBlobSpy).toHaveBeenCalled();

    component.exportarExcel();
    expect(mockMedicoService.descargarReporteHonorariosExcel).toHaveBeenCalledWith(
      component.startDate(),
      component.endDate(),
      docId,
      component.startTime(),
      component.endTime()
    );
    expect(downloadSpy).toHaveBeenCalled();
  });

  it('no debe disparar descarga si la lista está vacía o ya se está procesando', () => {
    fixture.detectChanges();
    component.data.set([]);
    mockMedicoService.descargarReporteHonorariosPdf.calls.reset();

    component.imprimirReporte();

    expect(mockMedicoService.descargarReporteHonorariosPdf).not.toHaveBeenCalled();
  });

  it('debe manejar errores en la descarga restableciendo isGeneratingPdf a false', () => {
    spyOn(console, 'error');
    mockMedicoService.descargarReporteHonorariosPdf.and.returnValue(throwError(() => new Error('Error de red')));
    fixture.detectChanges();

    component.imprimirReporte();

    expect(component.isGeneratingPdf()).toBeFalse();
    expect(component.errorMessage()).toBeTruthy();
  });

  it('debe expandir y contraer filas de médicos correctamente con toggleExpand', () => {
    fixture.detectChanges();
    const docId = '769e0982-1111-2222-3333-444455556666';

    component.toggleExpand(docId);
    expect(component.expandedRow()).toBe(docId);

    component.toggleExpand(docId);
    expect(component.expandedRow()).toBeNull();
  });
});
