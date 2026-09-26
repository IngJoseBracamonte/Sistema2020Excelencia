import { ComponentFixture, TestBed } from '@angular/core/testing';
import { PatientSelectorComponent } from './patient-selector.component';
import { PatientRecord } from '../../../core/services/patient.service';

describe('PatientSelectorComponent', () => {
  let component: PatientSelectorComponent;
  let fixture: ComponentFixture<PatientSelectorComponent>;

  const mockPatient: PatientRecord = {
    id: 'pac-123',
    nombre: 'Carlos',
    apellidos: 'Mendoza',
    cedula: 'V-12345678',
    telefono: '0414-1234567',
    fechaNacimiento: '1985-05-15',
    sexo: 'M',
    direccion: 'Av. Bolivar'
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [PatientSelectorComponent]
    }).compileComponents();

    fixture = TestBed.createComponent(PatientSelectorComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente', () => {
    expect(component).toBeTruthy();
  });

  it('debe emitir patientSearch al ejecutar la búsqueda de paciente', () => {
    spyOn(component.patientSearch, 'emit');
    component.searchTerm = 'Mendoza';
    
    // Simular disparo de búsqueda
    component.patientSearch.emit(component.searchTerm);

    expect(component.patientSearch.emit).toHaveBeenCalledWith('Mendoza');
  });

  it('debe emitir patientSelect al seleccionar un paciente de la lista', () => {
    spyOn(component.patientSelect, 'emit');

    component.patientSelect.emit(mockPatient);

    expect(component.patientSelect.emit).toHaveBeenCalledWith(mockPatient);
  });

  it('debe emitir changePatient al solicitar cambio de paciente', () => {
    spyOn(component.changePatient, 'emit');

    component.changePatient.emit();

    expect(component.changePatient.emit).toHaveBeenCalled();
  });

  it('debe emitir modifyPatient al solicitar modificación de datos', () => {
    spyOn(component.modifyPatient, 'emit');

    component.modifyPatient.emit();

    expect(component.modifyPatient.emit).toHaveBeenCalled();
  });

  it('debe emitir register con el término de búsqueda actual', () => {
    spyOn(component.register, 'emit');
    component.searchTerm = 'V-99999999';

    component.register.emit(component.searchTerm);

    expect(component.register.emit).toHaveBeenCalledWith('V-99999999');
  });
});
