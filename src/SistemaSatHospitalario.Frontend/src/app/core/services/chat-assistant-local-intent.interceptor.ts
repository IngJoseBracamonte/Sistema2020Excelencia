export type ChatAssistantLocalStepper =
  | 'patientBilling'
  | 'productDay'
  | 'invoiceItems'
  | 'doctorConsultations';

export interface ChatAssistantLocalIntent {
  stepper: ChatAssistantLocalStepper | null;
  patientDocument: string | null;
  invoiceNumber: string | null;
  containsSensitiveIdentifier: boolean;
}

/**
 * Preflight del compositor: clasifica consultas e identifica documentos antes de
 * que ChatAssistantApiService.send() pueda contactar a Groq o Cloudflare.
 * No es un HttpInterceptor; coordina el flujo local del chat.
 */
export class ChatAssistantLocalIntentInterceptor {
  intercept(text: string): ChatAssistantLocalIntent {
    const normalized = this.normalize(text);
    const patientDocument = this.extractPatientDocument(text);
    const invoiceNumber = this.extractInvoiceNumber(text);
    let stepper: ChatAssistantLocalStepper | null = null;

    if (
      /(factur|estancia|alta medica|cedula).*(paciente|cedula)|(paciente|cedula).*(factur|estancia|alta medica)/.test(normalized) ||
      (patientDocument !== null && /(factur|estancia|alta medica|paciente)/.test(normalized))
    ) {
      stepper = 'patientBilling';
    } else if (
      /(producto|insumo).*(dia|fecha|movimiento|kardex|entrada|salida)|(dia|fecha|movimiento|kardex).*(producto|insumo)/.test(normalized)
    ) {
      stepper = 'productDay';
    } else if (
      /(item|items|detalle).*(factura|recibo)|(factura|recibo).*(item|items|detalle)/.test(normalized) ||
      (/\b(factura|recibo)\b/.test(normalized) && invoiceNumber !== null)
    ) {
      stepper = 'invoiceItems';
    } else if (
      /(consulta|cita|honorario).*(medico|doctor)|(medico|doctor).*(consulta|cita|honorario)/.test(normalized)
    ) {
      stepper = 'doctorConsultations';
    }

    return {
      stepper,
      patientDocument,
      invoiceNumber,
      containsSensitiveIdentifier: this.containsSensitiveIdentifier(text)
    };
  }

  private normalize(text: string): string {
    return text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
  }

  private extractPatientDocument(text: string): string | null {
    const labelled = text.match(/(?:cedula|documento)\s*(?:n(?:ro|umero)?\.?\s*)?(?:[vejgp]\s*[-.]?\s*)?(\d{5,12})/i);
    if (labelled?.[1]) return labelled[1];

    const prefixed = text.match(/\b[vejgp]\s*[-.]?\s*(\d{5,12})\b/i);
    return prefixed?.[1] ?? null;
  }

  private extractInvoiceNumber(text: string): string | null {
    const match = text.match(/\b(?:factura|recibo)\s*(?:n(?:ro|umero)?\.?|#)?\s*[:\-]?\s*([a-z]{1,8}[-/]?\d{3,}[a-z0-9/\-]*|\d{4,})\b/i);
    return match?.[1]?.trim() ?? null;
  }

  private containsSensitiveIdentifier(text: string): boolean {
    return /(?:\b[vejgp]\s*[-.]?\s*\d{5,12}\b|\b\d{5,12}\b|\b[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}\b|(?:\+?58[\s().-]*|0)(?:4\d{2}|2\d{2})[\s().-]*\d{3}[\s().-]*\d{4})/i.test(text);
  }
}
