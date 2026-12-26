import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { ChatAssistantToolsService, PendingAssistantAction } from './chat-assistant-tools.service';
import { AreaClinica, MultiSedeService } from './multi-sede.service';
import { Medico, MedicoService } from './medico.service';
import { Especialidad, SpecialtyService } from './specialty.service';

const BED_CLASSIFICATION_ID = '60000000-0000-0000-0000-000000000001';
const BED_ID = '11111111-1111-4111-8111-111111111111';
const SPECIALTY_ID = '22222222-2222-4222-8222-222222222222';

describe('ChatAssistantToolsService', () => {
  let service: ChatAssistantToolsService;
  let multiSede: jasmine.SpyObj<MultiSedeService>;
  let medicoService: jasmine.SpyObj<MedicoService>;
  let specialtyService: jasmine.SpyObj<SpecialtyService>;

  const activeBed: AreaClinica = {
    id: BED_ID,
    codigo: 'C-101',
    nombre: 'Cama 101',
    sedeId: 'sede-1',
    sedeNombre: 'Sede Central',
    clasificacionId: BED_CLASSIFICATION_ID,
    activo: true
  };

  const inactiveBed: AreaClinica = {
    ...activeBed,
    id: '33333333-3333-4333-8333-333333333333',
    codigo: 'C-102',
    nombre: 'Cama 102',
    activo: false
  };

  const activeSpecialty: Especialidad = {
    id: SPECIALTY_ID,
    nombre: 'Cardiología',
    activo: true
  };

  beforeEach(() => {
    multiSede = jasmine.createSpyObj<MultiSedeService>(
      'MultiSedeService',
      ['getAreasClinicas', 'deleteAreaClinica', 'activarAreaClinica']
    );
    medicoService = jasmine.createSpyObj<MedicoService>(
      'MedicoService',
      ['getAll', 'create']
    );
    specialtyService = jasmine.createSpyObj<SpecialtyService>(
      'SpecialtyService',
      ['getAll']
    );

    multiSede.getAreasClinicas.and.returnValue(of([activeBed, inactiveBed]));
    multiSede.deleteAreaClinica.and.returnValue(of({ success: true }));
    multiSede.activarAreaClinica.and.returnValue(of({ success: true }));
    medicoService.getAll.and.returnValue(of([]));
    medicoService.create.and.returnValue(of('44444444-4444-4444-8444-444444444444'));
    specialtyService.getAll.and.returnValue(of([activeSpecialty]));

    TestBed.configureTestingModule({
      providers: [
        ChatAssistantToolsService,
        { provide: MultiSedeService, useValue: multiSede },
        { provide: MedicoService, useValue: medicoService },
        { provide: SpecialtyService, useValue: specialtyService }
      ]
    });

    service = TestBed.inject(ChatAssistantToolsService);
  });

  it('lista únicamente camas activas por defecto y no mezcla otras clasificaciones', async () => {
    multiSede.getAreasClinicas.and.returnValue(of([
      activeBed,
      inactiveBed,
      { ...activeBed, id: '55555555-5555-4555-8555-555555555555', clasificacionId: 'otra-clasificacion' }
    ]));

    const result = await service.prepare('list_beds', {});
    const beds = (result as { kind: 'result'; data: Array<{ id: string }> }).data;

    expect(result.kind).toBe('result');
    expect(beds.map(item => item.id)).toEqual([BED_ID]);
    expect(multiSede.getAreasClinicas).toHaveBeenCalledWith(undefined, true, true);
  });

  it('incluye las camas desactivadas cuando se solicita expresamente', async () => {
    const result = await service.prepare('list_beds', { includeInactive: true });
    const beds = (result as { kind: 'result'; data: Array<{ id: string }> }).data;

    expect(beds.map(item => item.id)).toEqual([BED_ID, inactiveBed.id]);
  });

  it('prepara la desactivación pero no ejecuta el DELETE antes de la confirmación', async () => {
    const result = await service.prepare('deactivate_bed', { areaId: BED_ID });

    expect(result.kind).toBe('confirmation');
    expect((result as { kind: 'confirmation'; action: PendingAssistantAction }).action.kind).toBe('deactivateBed');
    expect(multiSede.deleteAreaClinica).not.toHaveBeenCalled();
  });

  it('ejecuta la desactivación solo después de la confirmación y vuelve a validar el estado', async () => {
    const prepared = await service.prepare('deactivate_bed', { areaId: BED_ID });
    expect(prepared.kind).toBe('confirmation');
    const action = (prepared as { kind: 'confirmation'; action: PendingAssistantAction }).action;

    const result = await service.executeConfirmedAction(action);

    expect(multiSede.getAreasClinicas).toHaveBeenCalledTimes(2);
    expect(multiSede.deleteAreaClinica).toHaveBeenCalledOnceWith(BED_ID);
    expect((result as { success: boolean }).success).toBeTrue();
  });

  it('no desactiva una cama que cambió de estado antes de confirmar', async () => {
    const prepared = await service.prepare('deactivate_bed', { areaId: BED_ID });
    const action = (prepared as { kind: 'confirmation'; action: PendingAssistantAction }).action;
    multiSede.getAreasClinicas.and.returnValue(of([{ ...activeBed, activo: false }]));

    await expectAsync(service.executeConfirmedAction(action)).toBeRejectedWithError(/ya no está disponible/);
    expect(multiSede.deleteAreaClinica).not.toHaveBeenCalled();
  });

  it('prepara el registro del médico sin enviar POST antes de la confirmación', async () => {
    const result = await service.prepare('create_doctor', {
      nombre: 'Dra. Prueba',
      especialidadId: SPECIALTY_ID,
      honorarioBase: 25
    });

    expect(result.kind).toBe('confirmation');
    const action = (result as { kind: 'confirmation'; action: PendingAssistantAction }).action;
    expect(action.kind).toBe('createDoctor');
    expect(action.description).toContain('Cardiología');
    expect(medicoService.create).not.toHaveBeenCalled();
  });

  it('registra el médico únicamente después de confirmar y verificar que la especialidad siga activa', async () => {
    const args = {
      nombre: 'Dra. Prueba',
      especialidadId: SPECIALTY_ID,
      honorarioBase: 25
    };
    const prepared = await service.prepare('create_doctor', args);
    const action = (prepared as { kind: 'confirmation'; action: PendingAssistantAction }).action;

    const result = await service.executeConfirmedAction(action);

    expect(specialtyService.getAll).toHaveBeenCalledTimes(2);
    expect(medicoService.create).toHaveBeenCalledOnceWith(args);
    expect((result as { success: boolean }).success).toBeTrue();
  });

  it('rechaza el registro si la especialidad fue desactivada antes de confirmar', async () => {
    const prepared = await service.prepare('create_doctor', {
      nombre: 'Dra. Prueba',
      especialidadId: SPECIALTY_ID,
      honorarioBase: 25
    });
    const action = (prepared as { kind: 'confirmation'; action: PendingAssistantAction }).action;
    specialtyService.getAll.and.returnValue(of([{ ...activeSpecialty, activo: false }]));

    await expectAsync(service.executeConfirmedAction(action)).toBeRejectedWithError(/especialidad ya no está activa/);
    expect(medicoService.create).not.toHaveBeenCalled();
  });

  it('rechaza crear médicos si no existe una especialidad activa con ese ID', async () => {
    specialtyService.getAll.and.returnValue(of([{ ...activeSpecialty, activo: false }]));

    const result = await service.prepare('create_doctor', {
      nombre: 'Dra. Prueba',
      especialidadId: SPECIALTY_ID,
      honorarioBase: 25
    });

    expect(result.kind).toBe('result');
    expect((result as { kind: 'result'; data: { success: boolean } }).data.success).toBeFalse();
    expect(medicoService.create).not.toHaveBeenCalled();
  });

  it('lista únicamente especialidades activas para que el bot no ofrezca opciones inválidas', async () => {
    specialtyService.getAll.and.returnValue(of([
      activeSpecialty,
      { id: '66666666-6666-4666-8666-666666666666', nombre: 'Inactiva', activo: false }
    ]));

    const result = await service.prepare('list_specialties', {});
    const specialties = (result as { kind: 'result'; data: Array<{ id: string }> }).data;

    expect(specialties.map(item => item.id)).toEqual([SPECIALTY_ID]);
  });

  it('lista médicos mediante el servicio existente y no mediante una ruta alternativa', async () => {
    const doctor: Medico = {
      id: '77777777-7777-4777-8777-777777777777',
      nombre: 'Dr. Registrado',
      especialidadId: SPECIALTY_ID,
      especialidad: 'Cardiología',
      activo: true,
      honorarioBase: 25
    };
    medicoService.getAll.and.returnValue(of([doctor]));

    const result = await service.prepare('list_doctors', {});
    const doctors = (result as { kind: 'result'; data: Array<{ id: string }> }).data;

    expect(doctors.map(item => item.id)).toEqual(['77777777-7777-4777-8777-777777777777']);
    expect(medicoService.getAll).toHaveBeenCalledTimes(1);
  });
});
