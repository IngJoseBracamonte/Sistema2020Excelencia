import { CommonModule } from '@angular/common';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { firstValueFrom, Observable } from 'rxjs';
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
import { MultiSedeService, Sede } from '../../../core/services/multi-sede.service';
import { ChatAssistantLocalIntentInterceptor } from '../../../core/services/chat-assistant-local-intent.interceptor';
import {
  ActiveDoctorOption,
  InvoiceItemsResponse,
  InvoiceMatchOption,
  ProductSearchOption
} from '../../../core/services/chat-assistant-query.models';

interface ChatDisplayItem {
  id: number;
  role: 'user' | 'assistant';
  content: string;
  data?: unknown;
  dataType?: 'tool' | 'patientBilling' | 'productDay' | 'invoiceItems' | 'doctorConsultations';
}

interface DoctorSpecialtyOption {
  id: string;
  nombre: string;
}

type ProductOption = ProductSearchOption;
type DoctorOption = ActiveDoctorOption;

type ChatAssistantStepper =
  | 'doctor'
  | 'patientBilling'
  | 'productDay'
  | 'invoiceItems'
  | 'doctorConsultations'
  | null;

@Component({
  selector: 'app-chat-assistant',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  templateUrl: './chat-assistant.component.html',
  styleUrl: './chat-assistant.component.css'
})
export class ChatAssistantComponent implements OnInit {
  private readonly authService = inject(AuthService);
  private readonly api = inject(ChatAssistantApiService);
  private readonly tools = inject(ChatAssistantToolsService);
  private readonly multiSede = inject(MultiSedeService);
  private readonly localIntent = new ChatAssistantLocalIntentInterceptor();

  readonly isAdmin = this.authService.isAdmin;
  readonly enabled = signal(false);
  readonly open = signal(false);
  readonly loading = signal(false);
  readonly pendingAction = signal<PendingAssistantAction | null>(null);
  readonly provider = signal<string>('');
  readonly displayItems = signal<ChatDisplayItem[]>([]);
  readonly activeStepper = signal<ChatAssistantStepper>(null);
  readonly doctorStepperStep = signal(1);
  readonly doctorSpecialties = signal<DoctorSpecialtyOption[]>([]);
  readonly productOptions = signal<ProductOption[]>([]);
  readonly activeSedes = signal<Sede[]>([]);
  readonly activeDoctors = signal<DoctorOption[]>([]);
  readonly invoiceOptions = signal<InvoiceMatchOption[]>([]);
  readonly invoiceResolution = signal<InvoiceItemsResponse | null>(null);
  readonly serverDate = signal('');
  readonly productSearchLoading = signal(false);

  doctorSpecialtyId = '';
  doctorName = '';
  doctorHonorarium = '0';
  patientCedula = '';
  patientFecha = '';
  productSearchTerm = '';
  selectedProductId = '';
  productFecha = '';
  productSedeId = '';
  invoiceNumber = '';
  invoiceType: 'auto' | 'paciente' | 'compra' = 'auto';
  doctorId = '';
  doctorFechaDesde = '';
  doctorFechaHasta = '';

  draft = '';

  get selectedDoctorSpecialtyName(): string {
    return this.doctorSpecialties().find(item => item.id === this.doctorSpecialtyId)?.nombre ?? '';
  }

  private modelMessages: ChatAssistantMessage[] = [];
  private pendingUserTurnSnapshot: ChatAssistantMessage[] | null = null;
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
    if (this.loading() || this.pendingAction() || this.activeStepper() !== null) return;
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
    if (this.loading() || this.pendingAction() || this.activeStepper() !== null) return;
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
      this.activeStepper.set('doctor');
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
    this.activeStepper.set(null);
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
      this.activeStepper.set(null);
      this.doctorStepperStep.set(1);
    } catch (error) {
      this.addDisplayItem('assistant', this.getErrorMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  async sendMessage(): Promise<void> {
    const content = this.draft.trim();
    if (!content || this.loading() || this.pendingAction() || this.activeStepper() !== null) return;
    this.draft = '';
    this.addDisplayItem('user', content);

    // Detecta intención e identificadores antes de escribir en modelMessages.
    // Cédulas, teléfonos, correos y números de documento jamás salen hacia la IA.
    if (await this.tryHandleLocalIntent(content)) return;

    this.pendingUserTurnSnapshot = this.modelMessages.slice();
    this.modelMessages.push({ role: 'user', content });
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
    this.pendingUserTurnSnapshot = null;
    this.displayItems.set([]);
    this.provider.set('');
    this.activeStepper.set(null);
    this.doctorStepperStep.set(1);
    this.invoiceResolution.set(null);
    this.invoiceOptions.set([]);
    this.productOptions.set([]);
  }

  async openSpecificStepper(stepper: Exclude<ChatAssistantStepper, null>): Promise<void> {
    if (this.loading() || this.pendingAction() || this.activeStepper() !== null) return;
    this.loading.set(true);
    try {
      const server = await firstValueFrom(this.api.getServerDate());
      const today = server.fechaServidor;
      this.serverDate.set(today);
      this.patientCedula = '';
      this.patientFecha = today;
      this.productSearchTerm = '';
      this.selectedProductId = '';
      this.productFecha = today;
      this.productSedeId = '';
      this.invoiceNumber = '';
      this.invoiceType = 'auto';
      this.invoiceResolution.set(null);
      this.invoiceOptions.set([]);
      this.doctorId = '';
      this.doctorFechaDesde = today;
      this.doctorFechaHasta = today;

      if (stepper === 'productDay') {
        const sedes = await firstValueFrom(this.multiSede.getSedes(false, false, false));
        this.activeSedes.set(sedes.filter(sede => sede.activo));
      }

      if (stepper === 'doctorConsultations') {
        const doctors = await firstValueFrom(this.api.getActiveDoctors());
        this.activeDoctors.set(doctors);
        if (this.activeDoctors().length > 0) {
          this.doctorId = this.activeDoctors()[0].id;
        }
      }

      this.activeStepper.set(stepper);
    } catch (error) {
      this.addDisplayItem('assistant', this.getErrorMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  closeSpecificStepper(): void {
    if (this.loading()) return;
    this.activeStepper.set(null);
    this.invoiceResolution.set(null);
  }

  async searchProductOptions(query: string): Promise<void> {
    this.productSearchTerm = query;
    this.selectedProductId = '';
    if (query.trim().length < 2) {
      this.productOptions.set([]);
      return;
    }

    this.productSearchLoading.set(true);
    try {
      const results = await firstValueFrom(this.api.searchInventoryItems(query.trim()));
      this.productOptions.set(results);
    } catch (error) {
      this.productOptions.set([]);
      this.addDisplayItem('assistant', this.getErrorMessage(error));
    } finally {
      this.productSearchLoading.set(false);
    }
  }

  async submitPatientBilling(): Promise<void> {
    const cedula = this.patientCedula.trim();
    if (cedula.length < 5 || !this.patientFecha) {
      this.addDisplayItem('assistant', 'Indica la cédula del paciente y una fecha válida.');
      return;
    }

    await this.runLocalSpecificQuery(
      () => this.api.getPatientBilling(cedula, this.patientFecha),
      'Facturación del paciente',
      'patientBilling'
    );
  }

  async submitProductDay(): Promise<void> {
    if (!this.selectedProductId || !this.productFecha) {
      this.addDisplayItem('assistant', 'Selecciona un producto y una fecha válida.');
      return;
    }

    await this.runLocalSpecificQuery(
      () => this.api.getInventoryProductDay(this.selectedProductId, this.productFecha, this.productSedeId || undefined),
      'Movimientos y facturación del producto',
      'productDay'
    );
  }

  async submitInvoiceItems(): Promise<void> {
    const number = this.invoiceNumber.trim();
    if (number.length < 2) {
      this.addDisplayItem('assistant', 'Escribe el número de factura o recibo.');
      return;
    }

    this.loading.set(true);
    this.invoiceResolution.set(null);
    try {
      const data = await firstValueFrom(this.api.getInvoiceItems(number, this.invoiceType));
      if (data.requiereSeleccion === true && data.coincidencias) {
        this.invoiceOptions.set(data.coincidencias);
        this.invoiceResolution.set(data);
        return;
      }

      this.addDisplayDataItem('Ítems de factura o recibo', data, 'invoiceItems');
      this.activeStepper.set(null);
    } catch (error) {
      this.addDisplayItem('assistant', this.getErrorMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  async selectInvoiceOption(option: InvoiceMatchOption): Promise<void> {
    const id = option.id;
    const type = option.tipo;
    if (!id) return;

    this.loading.set(true);
    try {
      const data = await firstValueFrom(this.api.getInvoiceItems(this.invoiceNumber.trim(), type, id));
      this.addDisplayDataItem('Ítems del documento seleccionado', data, 'invoiceItems');
      this.activeStepper.set(null);
      this.invoiceResolution.set(null);
      this.invoiceOptions.set([]);
    } catch (error) {
      this.addDisplayItem('assistant', this.getErrorMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  async submitDoctorConsultations(): Promise<void> {
    if (!this.doctorId || !this.doctorFechaDesde || !this.doctorFechaHasta ||
        this.doctorFechaHasta < this.doctorFechaDesde) {
      this.addDisplayItem('assistant', 'Selecciona un médico y un rango de fechas válido.');
      return;
    }

    await this.runLocalSpecificQuery(
      () => this.api.getDoctorConsultations(this.doctorId, this.doctorFechaDesde, this.doctorFechaHasta),
      'Consultas y honorarios del médico',
      'doctorConsultations'
    );
  }

  setPatientDateShortcut(daysAgo: number): void {
    this.patientFecha = this.shiftOperationalDate(this.serverDate(), -daysAgo);
  }

  setProductDateShortcut(daysAgo: number): void {
    this.productFecha = this.shiftOperationalDate(this.serverDate(), -daysAgo);
  }

  setDoctorDateShortcut(daysAgo: number): void {
    const today = this.serverDate();
    if (daysAgo === 7) {
      this.doctorFechaHasta = today;
      this.doctorFechaDesde = this.shiftOperationalDate(today, -6);
      return;
    }

    const selectedDay = this.shiftOperationalDate(today, -daysAgo);
    this.doctorFechaDesde = selectedDay;
    this.doctorFechaHasta = selectedDay;
  }

  private async runLocalSpecificQuery<T>(
    request: () => Observable<T>,
    title: string,
    dataType: NonNullable<ChatDisplayItem['dataType']>
  ): Promise<void> {
    this.loading.set(true);
    try {
      const data = await firstValueFrom(request());
      // El resultado solo se agrega al estado de presentación local. Nunca a modelMessages.
      this.addDisplayDataItem(title, data, dataType);
      this.activeStepper.set(null);
    } catch (error) {
      this.addDisplayItem('assistant', this.getErrorMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  private async tryHandleLocalIntent(text: string): Promise<boolean> {
    const detected = this.localIntent.intercept(text);
    const stepper = detected.stepper;

    if (stepper) {
      await this.openSpecificStepper(stepper);
      if (this.activeStepper() !== stepper) return true;

      if (stepper === 'patientBilling' && detected.patientDocument) {
        this.patientCedula = detected.patientDocument;
        const normalized = text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
        const explicitDate = text.match(/\b(20\d{2}-\d{2}-\d{2})\b/)?.[1];
        this.patientFecha = explicitDate ||
          (normalized.includes('ayer') ? this.shiftOperationalDate(this.serverDate(), -1) : this.serverDate());
        await this.submitPatientBilling();
      } else if (stepper === 'invoiceItems' && detected.invoiceNumber) {
        this.invoiceNumber = detected.invoiceNumber;
        await this.submitInvoiceItems();
      }
      return true;
    }

    if (detected.containsSensitiveIdentifier) {
      this.addDisplayItem(
        'assistant',
        'Por privacidad, no enviaré ese identificador a Groq ni a Cloudflare. Abre la consulta específica correspondiente para buscarlo directamente en el servidor.'
      );
      return true;
    }

    return false;
  }

  private shiftOperationalDate(baseDate: string, days: number): string {
    if (!baseDate) return '';
    const [year, month, day] = baseDate.split('-').map(Number);
    const date = new Date(Date.UTC(year, month - 1, day + days));
    return date.toISOString().slice(0, 10);
  }

  private async runAssistantTurn(depth: number): Promise<void> {
    if (depth > 4) {
      this.rollbackPendingUserTurn();
      this.addDisplayItem('assistant', 'La conversación alcanzó el límite de pasos para una sola solicitud. Puedes continuar con otra pregunta.');
      this.loading.set(false);
      return;
    }

    try {
      const response = await firstValueFrom(this.api.send(this.modelMessages.slice(-24)));
      this.provider.set(response.headers.get('X-Chat-Assistant-Provider') || '');
      const providerMessage = response.body?.choices?.[0]?.message;
      if (!providerMessage) throw new Error('El proveedor no devolvió una respuesta válida.');

      const assistantMessage = this.normalizeAssistantMessage(providerMessage);
      this.modelMessages.push(assistantMessage);
      const calls = assistantMessage.tool_calls || [];
      if (calls.length > 0) {
        await this.processToolCalls(calls, depth);
        return;
      }

      this.addDisplayItem('assistant', assistantMessage.content || 'No recibí contenido en la respuesta.');
      this.pendingUserTurnSnapshot = null;
      this.loading.set(false);
    } catch (error) {
      this.rollbackPendingUserTurn();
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

  private normalizeAssistantMessage(message: ChatAssistantMessage): ChatAssistantMessage {
    const normalized: ChatAssistantMessage = {
      role: 'assistant',
      content: typeof message.content === 'string' ? message.content : null
    };

    if (Array.isArray(message.tool_calls)) {
      const toolCalls = message.tool_calls
        .filter(call =>
          typeof call?.id === 'string' &&
          call.type === 'function' &&
          typeof call.function?.name === 'string' &&
          typeof call.function?.arguments === 'string'
        )
        .map(call => ({
          id: call.id,
          type: 'function' as const,
          function: {
            name: call.function.name,
            arguments: call.function.arguments
          }
        }));

      if (toolCalls.length > 0) normalized.tool_calls = toolCalls;
    }

    return normalized;
  }

  private rollbackPendingUserTurn(): void {
    if (this.pendingUserTurnSnapshot !== null) {
      this.modelMessages = this.pendingUserTurnSnapshot;
      this.pendingUserTurnSnapshot = null;
    }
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

  private addDisplayDataItem(
    title: string,
    data: unknown,
    dataType: ChatDisplayItem['dataType'] = 'tool'
  ): void {
    this.displaySequence += 1;
    this.displayItems.update(items => [
      ...items,
      { id: this.displaySequence, role: 'assistant', content: title, data, dataType }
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
