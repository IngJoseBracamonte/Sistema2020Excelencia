import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { MultiSedeService, AreaClinica } from './multi-sede.service';
import { MedicoService } from './medico.service';
import { SpecialtyService } from './specialty.service';
import { ChatAssistantApiService, ChatAssistantModule } from './chat-assistant-api.service';
import { ApiCapabilityRegistry } from './chat-assistant-api-capability-registry';

const BED_CLASSIFICATION_ID = '60000000-0000-0000-0000-000000000001';
const GUID_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const MODEL_SENSITIVE_FIELD_PATTERN = /cedula|documento|patient|paciente|nombre|apellido|telefono|celular|phone|email|correo|direccion|historia|diagnostico|signosvitales|motivo|observacion|comentario|descripcion|password|token|secret|apikey|jwt|connectionstring|hash/i;

export interface PendingAssistantAction {
  kind: 'reactivateBed' | 'createDoctor' | 'apiRequest';
  title: string;
  description: string;
  payload: Record<string, unknown>;
}

export type ToolPreparation =
  | { kind: 'result'; data: unknown; displayData?: unknown; displayTitle?: string }
  | { kind: 'confirmation'; action: PendingAssistantAction };

@Injectable({ providedIn: 'root' })
export class ChatAssistantToolsService {
  private readonly http = inject(HttpClient);
  private readonly multiSede = inject(MultiSedeService);
  private readonly medicoService = inject(MedicoService);
  private readonly specialtyService = inject(SpecialtyService);
  private readonly assistantApi = inject(ChatAssistantApiService);

  async prepare(name: string, args: Record<string, unknown>): Promise<ToolPreparation> {
    switch (name) {
      case 'list_beds': {
        const includeInactive = args['includeInactive'] === true;
        const beds = await this.loadBeds();
        return {
          kind: 'result',
          data: beds
            .filter(bed => includeInactive || bed.activo !== false)
            .map(bed => this.toBedSummary(bed))
        };
      }

      case 'reactivate_bed': {
        const bed = await this.findBed(args['areaId']);
        if (!bed) {
          return { kind: 'result', data: { success: false, message: 'No se encontró esa cama. Vuelve a listar las camas y selecciona una existente.' } };
        }
        if (bed.activo !== false) {
          return { kind: 'result', data: { success: false, message: 'La cama ya está activa.' } };
        }
        return {
          kind: 'confirmation',
          action: {
            kind: 'reactivateBed',
            title: 'Reactivar cama',
            description: bed.codigo + ' — ' + bed.nombre + ' | Sede: ' + (bed.sedeNombre || 'No especificada') + '.',
            payload: { areaId: bed.id }
          }
        };
      }

      case 'list_specialties': {
        const specialties = await firstValueFrom(this.specialtyService.getAll());
        return {
          kind: 'result',
          data: specialties
            .filter(item => item.activo)
            .map(item => ({ id: item.id, nombre: item.nombre, activo: item.activo }))
        };
      }

      case 'list_doctors': {
        const doctors = await firstValueFrom(this.medicoService.getAll());
        return {
          kind: 'result',
          data: doctors.map(item => ({
            id: item.id,
            nombre: item.nombre,
            especialidad: item.especialidad,
            especialidadId: item.especialidadId,
            honorarioBase: item.honorarioBase,
            activo: item.activo
          }))
        };
      }

      case 'create_doctor':
        return await this.prepareCreateDoctor(args);

      case 'get_module_overview': {
        const module = String(args['module'] || '') as ChatAssistantModule;
        const allowedModules: ChatAssistantModule[] = ['pacientes', 'inventario', 'enfermeria', 'cxc'];
        if (!allowedModules.includes(module)) {
          return { kind: 'result', data: { success: false, message: 'El módulo solicitado no está habilitado.' } };
        }

        const fromDate = args['fromDate'] === undefined ? undefined : String(args['fromDate']);
        const toDate = args['toDate'] === undefined ? undefined : String(args['toDate']);
        const datePattern = /^\d{4}-\d{2}-\d{2}$/;
        if ((fromDate && !datePattern.test(fromDate)) || (toDate && !datePattern.test(toDate))) {
          return { kind: 'result', data: { success: false, message: 'Las fechas deben usar el formato YYYY-MM-DD.' } };
        }

        const data = await firstValueFrom(
          this.assistantApi.getModuleSummary(module, fromDate, toDate)
        );
        return { kind: 'result', data };
      }

      case 'execute_api_request':
        return await this.prepareApiRequest(args);

      default:
        return { kind: 'result', data: { success: false, message: 'La función solicitada no está habilitada.' } };
    }
  }

  async executeConfirmedAction(action: PendingAssistantAction): Promise<unknown> {
    switch (action.kind) {
      case 'apiRequest': {
        const method = String(action.payload['method'] || '').toUpperCase();
        const path = String(action.payload['path'] || '').trim();
        const query = action.payload['query'] as Record<string, unknown> | undefined;
        const body = action.payload['body'];
        const validationError = this.validateApiRequest(method, path, body, query);
        if (validationError) throw new Error(validationError);
        const url = `${environment.apiUrl}${path}`;
        const params = this.buildHttpParams(query);
        if (method === 'POST') return await firstValueFrom(this.http.post(url, body ?? {}, { params }));
        if (method === 'PUT') return await firstValueFrom(this.http.put(url, body ?? {}, { params }));
        if (method === 'PATCH') return await firstValueFrom(this.http.patch(url, body ?? {}, { params }));
        throw new Error('Método HTTP no permitido.');
      }

      case 'reactivateBed': {
        const areaId = String(action.payload['areaId'] || '');
        if (!GUID_PATTERN.test(areaId)) throw new Error('El identificador de cama no es válido.');
        const currentBed = await this.findBed(areaId);
        if (!currentBed || currentBed.activo !== false) throw new Error('La cama ya no está desactivada. Actualiza la lista e inténtalo nuevamente.');
        await firstValueFrom(this.multiSede.activarAreaClinica(areaId));
        return { success: true, message: 'La solicitud de reactivación fue aceptada por la API.' };
      }

      case 'createDoctor': {
        const nombre = String(action.payload['nombre'] || '').trim();
        const especialidadId = String(action.payload['especialidadId'] || '');
        const honorarioBase = Number(action.payload['honorarioBase']);
        if (nombre.length < 2 || nombre.length > 120) throw new Error('El nombre del médico no es válido.');
        if (!GUID_PATTERN.test(especialidadId)) throw new Error('La especialidad no es válida.');
        if (!Number.isFinite(honorarioBase) || honorarioBase < 0) throw new Error('El honorario base no es válido.');
        const specialties = await firstValueFrom(this.specialtyService.getAll());
        const specialtyIsActive = specialties.some(item => item.id.toLowerCase() === especialidadId.toLowerCase() && item.activo);
        if (!specialtyIsActive) throw new Error('La especialidad ya no está activa. Actualiza el listado antes de registrar el médico.');

        const id = await firstValueFrom(this.medicoService.create({
          nombre,
          especialidadId,
          honorarioBase
        }));
        return { success: true, message: 'El médico fue registrado por la API.', id };
      }

      default:
        throw new Error('Tipo de acción no admitido.');
    }
  }

  private async prepareCreateDoctor(args: Record<string, unknown>): Promise<ToolPreparation> {
    const nombre = String(args['nombre'] || '').trim();
    const especialidadId = String(args['especialidadId'] || '');
    const honorarioBase = Number(args['honorarioBase']);

    if (nombre.length < 2 || nombre.length > 120) {
      return { kind: 'result', data: { success: false, message: 'Indica un nombre de médico válido.' } };
    }
    if (!GUID_PATTERN.test(especialidadId)) {
      return { kind: 'result', data: { success: false, message: 'La especialidad seleccionada no es válida. Consulta primero las especialidades disponibles.' } };
    }
    if (!Number.isFinite(honorarioBase) || honorarioBase < 0) {
      return { kind: 'result', data: { success: false, message: 'Debes indicar un honorario base válido. No se asignará uno automáticamente.' } };
    }

    const specialties = await firstValueFrom(this.specialtyService.getAll());
    const specialty = specialties.find(item => item.id.toLowerCase() === especialidadId.toLowerCase() && item.activo);
    if (!specialty) {
      return { kind: 'result', data: { success: false, message: 'La especialidad no existe o está inactiva. Consulta las especialidades disponibles.' } };
    }

    return {
      kind: 'confirmation',
      action: {
        kind: 'createDoctor',
        title: 'Registrar médico',
        description: nombre + ' | Especialidad: ' + specialty.nombre + ' | Honorario base: ' + honorarioBase,
        payload: { nombre, especialidadId: specialty.id, honorarioBase }
      }
    };
  }

  private async prepareApiRequest(args: Record<string, unknown>): Promise<ToolPreparation> {
    const method = String(args['method'] || '').trim().toUpperCase();
    const path = String(args['path'] || '').trim();
    const query = args['query'] && typeof args['query'] === 'object'
      ? (args['query'] as Record<string, unknown>)
      : undefined;
    const body = args['body'];
    const summary = String(args['summary'] || '').trim();

    const validationError = this.validateApiRequest(method, path, body, query);
    if (validationError) {
      return { kind: 'result', data: { success: false, message: validationError } };
    }

    if (method === 'GET') {
      const url = `${environment.apiUrl}${path}`;
      const params = this.buildHttpParams(query);
      const data = await firstValueFrom(this.http.get(url, { params }));
      return {
        kind: 'result',
        data: this.sanitizeForModel(data),
        displayData: data,
        displayTitle: `${ApiCapabilityRegistry.getDomainLabel(path)} — ${path}`
      };
    }

    return {
      kind: 'confirmation',
      action: {
        kind: 'apiRequest',
        title: `${method} ${path}`,
        description: summary || `Ejecutar ${method} sobre ${path}${body ? ' con los datos indicados.' : '.'}`,
        payload: { method, path, query, body }
      }
    };
  }

  private validateApiRequest(
    method: string,
    path: string,
    body?: unknown,
    query?: Record<string, unknown>
  ): string | null {
    return ApiCapabilityRegistry.validateRequest(method, path, body, query);
  }

  /**
   * Mantiene la respuesta completa solo en memoria local para la tarjeta del chat.
   * El contexto que vuelve a Groq/Cloudflare se limita y elimina campos identificables,
   * clínicos, texto libre y secretos, evitando que el proveedor reciba el JSON original.
   */
  private sanitizeForModel(value: unknown, depth = 0): unknown {
    if (depth >= 6) return '[contenido omitido por profundidad]';

    if (Array.isArray(value)) {
      return value.slice(0, 25).map(item => this.sanitizeForModel(item, depth + 1));
    }

    if (value !== null && typeof value === 'object') {
      const safe: Record<string, unknown> = {};
      for (const [key, nested] of Object.entries(value as Record<string, unknown>)) {
        const normalizedKey = key
          .normalize('NFD')
          .replace(/[\u0300-\u036f]/g, '')
          .replace(/[^a-zA-Z0-9]/g, '')
          .toLowerCase();
        if (MODEL_SENSITIVE_FIELD_PATTERN.test(normalizedKey)) continue;
        safe[key] = this.sanitizeForModel(nested, depth + 1);
      }
      return safe;
    }

    if (typeof value === 'string') {
      const safeText = value.replace(/<untrusted_api_data/gi, '[untrusted_api_data');
      return safeText.length > 500 ? safeText.slice(0, 500) + '…' : safeText;
    }

    return value;
  }

  private buildHttpParams(query?: Record<string, unknown>): HttpParams {
    let params = new HttpParams();
    if (!query) return params;
    for (const [key, value] of Object.entries(query)) {
      if (value !== undefined && value !== null && value !== '') {
        params = params.set(key, String(value));
      }
    }
    return params;
  }

  private async findBed(rawId: unknown): Promise<AreaClinica | undefined> {
    const id = String(rawId || '');
    if (!GUID_PATTERN.test(id)) return undefined;
    const beds = await this.loadBeds();
    return beds.find(item => item.id.toLowerCase() === id.toLowerCase());
  }

  private async loadBeds(): Promise<AreaClinica[]> {
    const areas = await firstValueFrom(this.multiSede.getAreasClinicas(undefined, true, true));
    return areas.filter(area =>
      !area.clasificacionId ||
      area.clasificacionId.toLowerCase() === BED_CLASSIFICATION_ID
    );
  }

  private toBedSummary(bed: AreaClinica) {
    return {
      id: bed.id,
      codigo: bed.codigo,
      nombre: bed.nombre,
      sedeId: bed.sedeId,
      sedeNombre: bed.sedeNombre,
      activo: bed.activo !== false
    };
  }
}
