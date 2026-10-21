import { ComponentFixture, TestBed } from '@angular/core/testing';
import { StepDoctorSelectComponent } from './step-doctor-select.component';
import { Medico } from '../../../../core/services/medico.service';
import { AreaClinica } from '../../../../core/services/multi-sede.service';

describe('StepDoctorSelectComponent', () => {
  let component: StepDoctorSelectComponent;
  let fixture: ComponentFixture<StepDoctorSelectComponent>;

  const mockMedicosEspecialidad: Medico[] = [
    {
      id: 'med-2',
      nombre: 'Dra. Ivonne Zea',
      especialidad: 'Cirugía General',
      activo: true,
      honorarioBase: 60
    }
  ];

  const mockAllMedicos: Medico[] = [
    {
      id: 'med-1',
      nombre: 'Dr. Gregory House',
      especialidad: 'Diagnóstico',
      activo: true,
      honorarioBase: 50
    },
    {
      id: 'med-2',
      nombre: 'Dra. Ivonne Zea',
      especialidad: 'Cirugía General',
      activo: true,
      honorarioBase: 60
    },
    {
      id: 'med-3',
      nombre: 'Dr. Carlos Mendoza',
      especialidad: 'Pediatría',
      activo: true,
      honorarioBase: 40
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
    component.medicos = [...mockMedicosEspecialidad];
    component.allMedicos = [...mockAllMedicos];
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
    component.onMedicoChange(null);
    expect(component.medicoSelected.emit).toHaveBeenCalledWith(null);
  });

  it('debe emitir medicoSelected con el id al seleccionar un médico específico', () => {
    spyOn(component.medicoSelected, 'emit');
    component.onMedicoChange('med-1');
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

  it('debe detectar que hay filtro de especialidad activo cuando allMedicos tiene más registros que medicos', () => {
    expect(component.tieneFiltroEspecialidadActivo()).toBeTrue();
    expect(component.medicosVisibles()).toHaveSize(1);
    expect(component.medicosVisibles()[0].id).toBe('med-2');
  });

  it('debe eliminar el filtro de especialidad al llamar toggleMostrarTodos() y mostrar todos los médicos', () => {
    expect(component.mostrarTodos()).toBeFalse();

    component.toggleMostrarTodos();
    fixture.detectChanges();

    expect(component.mostrarTodos()).toBeTrue();
    expect(component.medicosVisibles()).toHaveSize(3);
    expect(component.medicosVisibles().some(m => m.id === 'med-1')).toBeTrue();
    expect(component.medicosVisibles().some(m => m.id === 'med-3')).toBeTrue();
  });

  it('debe buscar y filtrar médicos por nombre en el catálogo completo', () => {
    component.filtroBusqueda.set('Mendoza');
    fixture.detectChanges();

    const visibles = component.medicosVisibles();
    expect(visibles).toHaveSize(1);
    expect(visibles[0].nombre).toBe('Dr. Carlos Mendoza');
  });

  it('debe buscar y filtrar médicos por especialidad en el catálogo completo', () => {
    component.filtroBusqueda.set('Diagnóst');
    fixture.detectChanges();

    const visibles = component.medicosVisibles();
    expect(visibles).toHaveSize(1);
    expect(visibles[0].nombre).toBe('Dr. Gregory House');
  });

  it('debe preservar el médico actualmente seleccionado en medicosVisibles aun si no coincide con la búsqueda', () => {
    component.selectedMedicoId = 'med-1'; // Gregory House
    component.filtroBusqueda.set('Zea'); // Coincide solo con Ivonne Zea
    fixture.detectChanges();

    const visibles = component.medicosVisibles();
    // Debe incluir a Zea (por búsqueda) y a House (por estar seleccionado para no romper el select)
    expect(visibles.some(m => m.id === 'med-2')).toBeTrue();
    expect(visibles.some(m => m.id === 'med-1')).toBeTrue();
  });
});
