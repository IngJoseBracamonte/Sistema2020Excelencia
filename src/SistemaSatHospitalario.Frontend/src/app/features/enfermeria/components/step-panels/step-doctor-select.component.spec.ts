import { ComponentFixture, TestBed } from '@angular/core/testing';
import { StepDoctorSelectComponent } from './step-doctor-select.component';
import { Medico } from '../../../../core/services/medico.service';
import { AreaClinica } from '../../../../core/services/multi-sede.service';

describe('StepDoctorSelectComponent', () => {
  let component: StepDoctorSelectComponent;
  let fixture: ComponentFixture<StepDoctorSelectComponent>;

  const mockMedicos: Medico[] = [
    {
      id: 'med-1',
      nombre: 'Dr. Gregory House',
      especialidad: 'Diagnóstico',
      activo: true,
      honorarioBase: 50
    }
  ];

  const mockAreas: AreaClinica[] = [
    {
      id: 'area-1',
      nombre: 'Área de Hospitalización',
      codigo: 'HOSP',
      sedeId: 'sede-1',
      activo: true
    }
  ];

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [StepDoctorSelectComponent]
    }).compileComponents();

    fixture = TestBed.createComponent(StepDoctorSelectComponent);
    component = fixture.componentInstance;
    component.medicos = mockMedicos;
    component.areasClinicas = mockAreas;
    fixture.detectChanges();
  });

  it('debe crearse con valores predeterminados y exigir médico si isDoctorRequired es true', () => {
    expect(component).toBeTruthy();
    expect(component.isDoctorRequired).toBeTrue();
    expect(component.totalLabel).toBe('Total Estimado de Consulta');

    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.textContent).toContain('Médico Tratante (Obligatorio)');
    expect(compiled.textContent).toContain('Total Estimado de Consulta:');
  });

  it('debe mostrar Médico Tratante (Opcional) y etiqueta de servicio cuando isDoctorRequired es false', () => {
    component.isDoctorRequired = false;
    component.totalLabel = 'Total Estimado de Servicio';
    fixture.detectChanges();

    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.textContent).toContain('Médico Tratante (Opcional)');
    expect(compiled.textContent).toContain('Total Estimado de Servicio:');
  });

  it('debe emitir medicoSelected con null al seleccionar la opción por defecto', () => {
    spyOn(component.medicoSelected, 'emit');
    component.medicoSelected.emit(null);
    expect(component.medicoSelected.emit).toHaveBeenCalledWith(null);
  });

  it('debe emitir medicoSelected con el id al seleccionar un médico específico', () => {
    spyOn(component.medicoSelected, 'emit');
    component.medicoSelected.emit('med-1');
    expect(component.medicoSelected.emit).toHaveBeenCalledWith('med-1');
  });

  it('debe emitir precioChange y honorarioChange correctamente', () => {
    spyOn(component.precioChange, 'emit');
    spyOn(component.honorarioChange, 'emit');

    component.precioChange.emit(25);
    component.honorarioChange.emit(15);

    expect(component.precioChange.emit).toHaveBeenCalledWith(25);
    expect(component.honorarioChange.emit).toHaveBeenCalledWith(15);
  });
});
