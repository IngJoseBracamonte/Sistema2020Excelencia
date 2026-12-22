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

  draft = '';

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

  async sendMessage(): Promise<void> {
    const content = this.draft.trim();
    if (!content || this.loading() || this.pendingAction()) return;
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

  private getErrorMessage(error: unknown): string {
    const candidate = error as { error?: { message?: string }; message?: string };
    return candidate?.error?.message ||
      candidate?.message ||
      'No se pudo completar la solicitud. Verifica tu conexión e inténtalo nuevamente.';
  }
}
