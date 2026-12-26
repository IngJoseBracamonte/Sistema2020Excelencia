import { CommonModule } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../../../core/services/auth.service';
import {
  ChatAssistantApiService,
  ChatAssistantMessage,
  ChatAssistantToolCall
} from '../../../core/services/chat-assistant-api.service';
import {
  ChatAssistantToolsService,
  PendingAssistantAction
} from '../../../core/services/chat-assistant-tools.service';

interface ChatDisplayItem {
  id: number;
  role: 'user' | 'assistant';
  content: string;
  data?: unknown;
}

interface DoctorSpecialtyOption {
  id: string;
  nombre: string;
}

@Component({
  selector: 'app-chat-assistant',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './chat-assistant.component.html',
  styleUrl: './chat-assistant.component.css'
})
export class ChatAssistantComponent implements OnInit {
  private readonly authService = inject(AuthService);
  private readonly api = inject(ChatAssistantApiService);
  private readonly tools = inject(ChatAssistantToolsService);

  readonly isAdmin = this.authService.isAdmin;
  readonly enabled = signal(false);
  readonly open = signal(false);
  readonly loading = signal(false);
  readonly pendingAction = signal<PendingAssistantAction | null>(null);
  readonly provider = signal<string>('');
  readonly displayItems = signal<ChatDisplayItem[]>([]);
  readonly doctorStepperOpen = signal(false);
  readonly doctorStepperStep = signal(1);
  readonly doctorSpecialties = signal<DoctorSpecialtyOption[]>([]);
  doctorSpecialtyId = '';
  doctorName = '';
  doctorHonorarium = '0';

  draft = '';

  get selectedDoctorSpecialtyName(): string {
    return this.doctorSpecialties().find(item => item.id === this.doctorSpecialtyId)?.nombre ?? '';
  }

  private modelMessages: ChatAssistantMessage[] = [];
  private pendingToolCall: ChatAssistantToolCall | null = null;
  private remainingToolCalls: ChatAssistantToolCall[] = [];
  private pendingTurnDepth = 0;
  private displaySequence = 0;

  async ngOnInit(): Promise<void> {
    if (!this.isAdmin()) return;
    try {
      const status = await firstValueFrom(this.api.getStatus());
      this.enabled.set(status.enabled === true);
    } catch {
      this.enabled.set(false);
    }
  }

  onEnterKey(event: Event): void {
    const keyboardEvent = event as KeyboardEvent;
    if (!keyboardEvent.shiftKey) {
      event.preventDefault();
      void this.sendMessage();
    }
  }

  toggle(): void {
    this.open.update(value => !value);
  }

  async runQuickTool(name: string, args: Record<string, unknown>, label: string): Promise<void> {
    if (this.loading() || this.pendingAction() || this.doctorStepperOpen()) return;
    this.loading.set(true);
    try {
      const prepared = await this.tools.prepare(name, args);
      if (prepared.kind === 'confirmation') {
        this.addDisplayItem('assistant', 'Esta operación requiere un flujo guiado y no se ejecutará desde un acceso rápido.');
      } else if (prepared.displayData !== undefined) {
        this.addDisplayDataItem(prepared.displayTitle || label, prepared.displayData);
      } else {
        this.addDisplayDataItem(label, prepared.data);
      }
    } catch (error) {
      this.addDisplayItem('assistant', this.getErrorMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  async startDoctorStepper(): Promise<void> {
    if (this.loading() || this.pendingAction() || this.doctorStepperOpen()) return;
    this.loading.set(true);
    try {
      const prepared = await this.tools.prepare('list_specialties', {});
      if (prepared.kind !== 'result' || !Array.isArray(prepared.data)) {
        throw new Error('No fue posible cargar las especialidades activas.');
      }

      this.doctorSpecialties.set(prepared.data as DoctorSpecialtyOption[]);
      if (this.doctorSpecialties().length === 0) {
        throw new Error('No hay especialidades activas disponibles. Registra o reactiva una especialidad desde su módulo.');
      }

      this.doctorSpecialtyId = this.doctorSpecialties()[0].id;
      this.doctorName = '';
      this.doctorHonorarium = '0';
      this.doctorStepperStep.set(1);
      this.doctorStepperOpen.set(true);
    } catch (error) {
      this.addDisplayItem('assistant', this.getErrorMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  nextDoctorStepperStep(): void {
    if (this.doctorStepperStep() === 1) {
      if (!this.doctorSpecialties().some(item => item.id === this.doctorSpecialtyId)) {
        this.addDisplayItem('assistant', 'Selecciona una especialidad activa.');
        return;
      }
      this.doctorStepperStep.set(2);
      return;
    }

    if (this.doctorStepperStep() === 2) {
      const name = this.doctorName.trim();
      const fee = Number(this.doctorHonorarium);
      if (name.length < 2 || name.length > 120) {
        this.addDisplayItem('assistant', 'El nombre debe contener entre 2 y 120 caracteres.');
        return;
      }
      if (!Number.isFinite(fee) || fee < 0) {
        this.addDisplayItem('assistant', 'El honorario debe ser un número válido mayor o igual a cero.');
        return;
      }
      this.doctorStepperStep.set(3);
    }
  }

  previousDoctorStepperStep(): void {
    this.doctorStepperStep.update(step => Math.max(1, step - 1));
  }

  cancelDoctorStepper(): void {
    if (this.loading()) return;
    this.doctorStepperOpen.set(false);
    this.doctorStepperStep.set(1);
  }

  async confirmDoctorStepper(): Promise<void> {
    if (this.loading() || this.doctorStepperStep() !== 3) return;
    this.loading.set(true);
    try {
      const prepared = await this.tools.prepare('create_doctor', {
        nombre: this.doctorName.trim(),
        especialidadId: this.doctorSpecialtyId,
        honorarioBase: Number(this.doctorHonorarium)
      });

      if (prepared.kind !== 'confirmation') {
        const failure = prepared.kind === 'result' ? prepared.data : 'No se pudo preparar el registro.';
        this.addDisplayItem('assistant', typeof failure === 'string' ? failure : JSON.stringify(failure));
        return;
      }

      const result = await this.tools.executeConfirmedAction(prepared.action);
      this.addDisplayItem('assistant', 'El médico fue registrado correctamente. Resultado de la API: ' + JSON.stringify(result));
      this.doctorStepperOpen.set(false);
      this.doctorStepperStep.set(1);
    } catch (error) {
      this.addDisplayItem('assistant', this.getErrorMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  async sendMessage(): Promise<void> {
    const content = this.draft.trim();
    if (!content || this.loading() || this.pendingAction() || this.doctorStepperOpen()) return;
    this.draft = '';
    this.modelMessages.push({ role: 'user', content });
    this.addDisplayItem('user', content);
    this.loading.set(true);
    await this.runAssistantTurn(0);
  }

  async confirmAction(): Promise<void> {
    const action = this.pendingAction();
    const toolCall = this.pendingToolCall;
    if (!action || !toolCall || this.loading()) return;

    this.pendingAction.set(null);
    this.loading.set(true);
    let result: unknown;

    try {
      result = await this.tools.executeConfirmedAction(action);
    } catch (error) {
      result = { success: false, message: this.getErrorMessage(error) };
    }

    this.appendToolResult(toolCall, result);
    this.pendingToolCall = null;
    const remaining = this.remainingToolCalls;
    this.remainingToolCalls = [];
    await this.processToolCalls(remaining, this.pendingTurnDepth);
  }

  async cancelAction(): Promise<void> {
    const toolCall = this.pendingToolCall;
    if (!toolCall || this.loading()) return;

    this.pendingAction.set(null);
    this.appendToolResult(toolCall, {
      success: false,
      cancelled: true,
      message: 'El usuario canceló la operación. No se realizó ningún cambio.'
    });
    this.pendingToolCall = null;
    const remaining = this.remainingToolCalls;
    this.remainingToolCalls = [];
    this.loading.set(true);
    await this.processToolCalls(remaining, this.pendingTurnDepth);
  }

  clearConversation(): void {
    if (this.loading() || this.pendingAction()) return;
    this.modelMessages = [];
    this.displayItems.set([]);
    this.provider.set('');
    this.doctorStepperOpen.set(false);
    this.doctorStepperStep.set(1);
  }

  private async runAssistantTurn(depth: number): Promise<void> {
    if (depth > 4) {
      this.addDisplayItem('assistant', 'La conversación alcanzó el límite de pasos para una sola solicitud. Puedes continuar con otra pregunta.');
      this.loading.set(false);
      return;
    }

    try {
      const response = await firstValueFrom(this.api.send(this.modelMessages.slice(-24)));
      this.provider.set(response.headers.get('X-Chat-Assistant-Provider') || '');
      const assistantMessage = response.body?.choices?.[0]?.message;
      if (!assistantMessage) throw new Error('El proveedor no devolvió una respuesta válida.');

      this.modelMessages.push(assistantMessage);
      const calls = assistantMessage.tool_calls || [];
      if (calls.length > 0) {
        await this.processToolCalls(calls, depth);
        return;
      }

      this.addDisplayItem('assistant', assistantMessage.content || 'No recibí contenido en la respuesta.');
      this.loading.set(false);
    } catch (error) {
      this.addDisplayItem('assistant', this.getErrorMessage(error));
      this.loading.set(false);
    }
  }

  private async processToolCalls(calls: ChatAssistantToolCall[], depth: number): Promise<void> {
    for (let index = 0; index < calls.length; index++) {
      const call = calls[index];
      try {
        const args = JSON.parse(call.function.arguments || '{}') as Record<string, unknown>;
        const prepared = await this.tools.prepare(call.function.name, args);

        if (prepared.kind === 'confirmation') {
          this.pendingToolCall = call;
          this.remainingToolCalls = calls.slice(index + 1);
          this.pendingTurnDepth = depth;
          this.pendingAction.set(prepared.action);
          this.loading.set(false);
          return;
        }

        this.appendToolResult(call, prepared.data);
        this.addDisplayDataItem(
          prepared.displayTitle || this.getToolDisplayTitle(call.function.name),
          prepared.displayData !== undefined ? prepared.displayData : prepared.data
        );
      } catch (error) {
        this.appendToolResult(call, { success: false, message: this.getErrorMessage(error) });
      }
    }

    await this.runAssistantTurn(depth + 1);
  }

  private appendToolResult(call: ChatAssistantToolCall, result: unknown): void {
    this.modelMessages.push({
      role: 'tool',
      tool_call_id: call.id,
      name: call.function.name,
      content: JSON.stringify(result)
    });
  }

  private addDisplayItem(role: 'user' | 'assistant', content: string): void {
    this.displaySequence += 1;
    this.displayItems.update(items => [...items, { id: this.displaySequence, role, content }]);
  }

  private addDisplayDataItem(title: string, data: unknown): void {
    this.displaySequence += 1;
    this.displayItems.update(items => [
      ...items,
      { id: this.displaySequence, role: 'assistant', content: title, data }
    ]);
  }

  private getToolDisplayTitle(toolName: string): string {
    const labels: Record<string, string> = {
      list_beds: 'Camas y habitaciones',
      reactivate_bed: 'Reactivación de cama',
      list_specialties: 'Especialidades activas',
      list_doctors: 'Médicos registrados',
      create_doctor: 'Registro de médico',
      get_module_overview: 'Indicadores del módulo',
      execute_api_request: 'Resultado de consulta API'
    };
    return labels[toolName] || 'Resultado de herramienta';
  }

  private getErrorMessage(error: unknown): string {
    const candidate = error as { error?: { message?: string }; message?: string };
    return candidate?.error?.message ||
      candidate?.message ||
      'No se pudo completar la solicitud. Verifica tu conexión e inténtalo nuevamente.';
  }
}
