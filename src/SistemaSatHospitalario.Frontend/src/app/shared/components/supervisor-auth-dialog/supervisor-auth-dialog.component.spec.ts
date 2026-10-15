import { ComponentFixture, TestBed } from '@angular/core/testing';
import { SupervisorAuthDialogComponent } from './supervisor-auth-dialog.component';

describe('SupervisorAuthDialogComponent', () => {
  let component: SupervisorAuthDialogComponent;
  let fixture: ComponentFixture<SupervisorAuthDialogComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [SupervisorAuthDialogComponent]
    }).compileComponents();

    fixture = TestBed.createComponent(SupervisorAuthDialogComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('debe crearse correctamente con estado inicial cerrado', () => {
    expect(component).toBeTruthy();
    expect(component.isOpen()).toBeFalse();
    expect(component.error()).toBeFalse();
    expect(component.key).toBe('');
  });

  it('debe abrir el diálogo y limpiar errores y clave al invocar open()', () => {
    component.key = '1234';
    component.error.set(true);

    component.open();

    expect(component.isOpen()).toBeTrue();
    expect(component.key).toBe('');
    expect(component.error()).toBeFalse();
  });

  it('debe cerrar el diálogo y emitir evento cancelled al invocar close()', () => {
    spyOn(component.cancelled, 'emit');
    component.open();

    component.close();

    expect(component.isOpen()).toBeFalse();
    expect(component.cancelled.emit).toHaveBeenCalled();
  });

  it('debe activar error y no emitir confirmed si la clave tiene menos de 4 caracteres', () => {
    spyOn(component.confirmed, 'emit');
    component.open();
    component.key = '123';

    component.confirm();

    expect(component.error()).toBeTrue();
    expect(component.confirmed.emit).not.toHaveBeenCalled();
    expect(component.isOpen()).toBeTrue();
  });

  it('debe cerrar el diálogo y emitir confirmed con la clave si es válida (>= 4 caracteres)', () => {
    spyOn(component.confirmed, 'emit');
    component.open();
    component.key = 'admin123';

    component.confirm();

    expect(component.error()).toBeFalse();
    expect(component.isOpen()).toBeFalse();
    expect(component.confirmed.emit).toHaveBeenCalledWith('admin123');
  });
});
