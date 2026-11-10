import { ComponentFixture, TestBed } from '@angular/core/testing';
import { StepQuantityComponent } from './step-quantity.component';

describe('StepQuantityComponent', () => {
  let component: StepQuantityComponent;
  let fixture: ComponentFixture<StepQuantityComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [StepQuantityComponent]
    }).compileComponents();

    fixture = TestBed.createComponent(StepQuantityComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create the component', () => {
    expect(component).toBeTruthy();
  });

  describe('isFractionable logic', () => {
    it('should return false when permiteFraccionamiento is false', () => {
      component.permiteFraccionamiento = false;
      component.unitLabel = 'ML';
      expect(component.isFractionable).toBeFalse();
    });

    it('should return false when unitLabel is UNIDAD even if permiteFraccionamiento is true', () => {
      component.permiteFraccionamiento = true;
      component.unitLabel = 'UNIDAD';
      expect(component.isFractionable).toBeFalse();
    });

    it('should return false when unitLabel is UND or UD', () => {
      component.permiteFraccionamiento = true;
      component.unitLabel = 'UND';
      expect(component.isFractionable).toBeFalse();

      component.unitLabel = 'UD';
      expect(component.isFractionable).toBeFalse();
    });

    it('should return true when permiteFraccionamiento is true and unit is ML or MG', () => {
      component.permiteFraccionamiento = true;
      component.unitLabel = 'ML';
      expect(component.isFractionable).toBeTrue();

      component.unitLabel = 'MG';
      expect(component.isFractionable).toBeTrue();
    });
  });

  describe('onKeyDown decimal prevention', () => {
    it('should prevent dot, comma, and exponents when item is whole unit (not fractionable)', () => {
      component.permiteFraccionamiento = false;
      component.unitLabel = 'UNIDAD';

      const dotEvent = new KeyboardEvent('keydown', { key: '.' });
      spyOn(dotEvent, 'preventDefault');
      component.onKeyDown(dotEvent);
      expect(dotEvent.preventDefault).toHaveBeenCalled();

      const commaEvent = new KeyboardEvent('keydown', { key: ',' });
      spyOn(commaEvent, 'preventDefault');
      component.onKeyDown(commaEvent);
      expect(commaEvent.preventDefault).toHaveBeenCalled();

      const expEvent = new KeyboardEvent('keydown', { key: 'e' });
      spyOn(expEvent, 'preventDefault');
      component.onKeyDown(expEvent);
      expect(expEvent.preventDefault).toHaveBeenCalled();
    });

    it('should allow dot and comma when item is fractionable', () => {
      component.permiteFraccionamiento = true;
      component.unitLabel = 'ML';

      const dotEvent = new KeyboardEvent('keydown', { key: '.' });
      spyOn(dotEvent, 'preventDefault');
      component.onKeyDown(dotEvent);
      expect(dotEvent.preventDefault).not.toHaveBeenCalled();
    });
  });

  describe('onInputChange sanitization', () => {
    it('should round decimal input to integer when item is by unit', () => {
      component.permiteFraccionamiento = false;
      component.unitLabel = 'UNIDAD';

      spyOn(component.quantityChange, 'emit');
      component.onInputChange('1.6');
      expect(component.quantityChange.emit).toHaveBeenCalledWith(2);

      component.onInputChange('1.2');
      expect(component.quantityChange.emit).toHaveBeenCalledWith(1);
    });

    it('should preserve decimals when item is fractionable', () => {
      component.permiteFraccionamiento = true;
      component.unitLabel = 'ML';

      spyOn(component.quantityChange, 'emit');
      component.onInputChange('1.5');
      expect(component.quantityChange.emit).toHaveBeenCalledWith(1.5);
    });
  });

  describe('increment and decrement step', () => {
    it('should increment by 1 when not fractionable', () => {
      component.permiteFraccionamiento = false;
      component.unitLabel = 'UNIDAD';
      component.quantity = 1;

      spyOn(component.quantityChange, 'emit');
      component.increment();
      expect(component.quantityChange.emit).toHaveBeenCalledWith(2);
    });

    it('should increment by 0.1 when fractionable', () => {
      component.permiteFraccionamiento = true;
      component.unitLabel = 'ML';
      component.quantity = 1;

      spyOn(component.quantityChange, 'emit');
      component.increment();
      expect(component.quantityChange.emit).toHaveBeenCalledWith(1.1);
    });

    it('should decrement by 1 and not go below 1 when not fractionable', () => {
      component.permiteFraccionamiento = false;
      component.unitLabel = 'UNIDAD';
      component.quantity = 2;

      spyOn(component.quantityChange, 'emit');
      component.decrement();
      expect(component.quantityChange.emit).toHaveBeenCalledWith(1);
    });

    it('should allow incrementing and typing quantities even when stockDisponible is 0 or negative (salida en negativo)', () => {
      component.esInventariable = true;
      component.stockDisponible = 0;
      component.permiteFraccionamiento = false;
      component.unitLabel = 'UNIDAD';
      component.quantity = 1;

      spyOn(component.quantityChange, 'emit');
      component.increment();
      expect(component.quantityChange.emit).toHaveBeenCalledWith(2);

      component.onInputChange('5');
      expect(component.quantityChange.emit).toHaveBeenCalledWith(5);
    });
  });
});
