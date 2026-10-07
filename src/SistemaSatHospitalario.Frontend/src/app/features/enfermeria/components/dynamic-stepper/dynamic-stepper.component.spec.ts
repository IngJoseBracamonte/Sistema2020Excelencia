import { ComponentFixture, TestBed } from '@angular/core/testing';
import { DynamicStepperComponent } from './dynamic-stepper.component';

describe('DynamicStepperComponent', () => {
  let component: DynamicStepperComponent;
  let fixture: ComponentFixture<DynamicStepperComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [DynamicStepperComponent]
    }).compileComponents();

    fixture = TestBed.createComponent(DynamicStepperComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente', () => {
    expect(component).toBeTruthy();
  });

  it('debe retornar etiquetas con Médico en paso 2 para modo consulta', () => {
    component.stepperMode = 'consulta';
    expect(component.stepLabels).toEqual(['Búsqueda', 'Médico', 'Confirmación']);
  });

  it('debe retornar etiquetas con Médico en paso 2 para modo servicio y procedimiento', () => {
    component.stepperMode = 'servicio';
    expect(component.stepLabels).toEqual(['Búsqueda', 'Médico', 'Confirmación']);

    component.stepperMode = 'procedimiento';
    expect(component.stepLabels).toEqual(['Búsqueda', 'Médico', 'Confirmación']);
  });

  it('debe retornar etiquetas para medicamentos y laboratorio/rx', () => {
    component.stepperMode = 'medicamento';
    expect(component.stepLabels).toEqual(['Búsqueda', 'Cantidad', 'Confirmación']);

    component.stepperMode = 'lab-rx';
    expect(component.stepLabels).toEqual(['Búsqueda', 'Precios', 'Confirmación']);
  });
});
