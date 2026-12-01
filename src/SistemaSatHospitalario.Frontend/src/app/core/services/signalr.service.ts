import { Injectable, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { environment } from '../../../environments/environment';

export interface TicketUpdate {
  orderId: number;
  status: string;
  patientName: string;
  patientCedula?: string;
  servicioNombre: string;
  pacienteId?: number | string;
  tipoServicio: string; // RX o TOMO
  informe?: string;
  requiereInforme?: boolean;
  medicoInterpreteId?: string;
  fechaCreacion?: string;
  esDirecta?: boolean;
  requiereValidacion?: boolean;
  validada?: boolean;
}

export interface ARUpdate {
  arId: string;
  cuentaId: string;
  montoTotal: number;
  montoPagado: number;
  saldoPendiente: number;
  estado: string;
  usuarioId?: string;
  fechaActualizacion?: string;
}

@Injectable({
  providedIn: 'root'
})
export class SignalrService {
  private hubConnection: signalR.HubConnection | undefined;
  private notificationConnection: signalR.HubConnection | undefined;

  // Array Signal Reactivo
  public incomingTickets = signal<TicketUpdate[]>([]);
  public incomingNotifications = signal<any[]>([]);
  public incomingCamaUpdates = signal<any>(null);
  public incomingARUpdates = signal<ARUpdate | null>(null);
  public connectionStatus = signal<string>('Desconectado');

  constructor() { }

  public startConnection = (token: string, role?: string) => {
    // 1. Dashboard Hub
    if (!this.hubConnection || this.hubConnection.state === signalR.HubConnectionState.Disconnected) {
      this.hubConnection = new signalR.HubConnectionBuilder()
        .withUrl(`${environment.apiUrl.replace('/api', '')}/hub/dashboard`, {
          accessTokenFactory: () => token
        })
        .withAutomaticReconnect()
        .build();

      this.hubConnection.start()
        .then(() => {
          this.connectionStatus.set('Conectado');
          this.addTicketUpdatesListener();
        })
        .catch(err => console.error('[SIGNALR DASHBOARD] Error: ' + err));
    }

    // 2. Notification Hub
    if (!this.notificationConnection || this.notificationConnection.state === signalR.HubConnectionState.Disconnected) {
      this.notificationConnection = new signalR.HubConnectionBuilder()
        .withUrl(`${environment.apiUrl.replace('/api', '')}/hub/notifications`, {
          accessTokenFactory: () => token
        })
        .withAutomaticReconnect()
        .build();

      this.notificationConnection.start()
        .then(() => {
          this.addNotificationListener();
          const roleLower = role?.toLowerCase() || '';
          // Join Admin group if role is admin
          if (roleLower.includes('admin')) {
            this.notificationConnection?.invoke('JoinGroup', 'Admin');
          }
          // Join AuditGroup for administrative/verification roles
          if (roleLower.includes('admin') || roleLower.includes('supervisor') || roleLower.includes('seguro')) {
            this.notificationConnection?.invoke('JoinGroup', 'AuditGroup');
          }
          // Todos los que ven el monitor se unen a este grupo
          this.notificationConnection?.invoke('JoinGroup', 'ProcessingOrders');
        })
        .catch(err => console.error('[SIGNALR NOTIFY] Error: ' + err));
    }
  }

  private addTicketUpdatesListener = () => {
    this.hubConnection?.on('ReceiveTicketUpdate', (data: TicketUpdate) => {
      this.incomingTickets.update(tickets => {
        const existing = tickets.find(t => t.orderId === data.orderId);
        const merged = existing ? { ...existing, ...data } : data;
        return [merged, ...tickets.filter(t => t.orderId !== data.orderId)];
      });
    });

    this.hubConnection?.on('ReceiveCamaUpdate', (data: any) => {
      this.incomingCamaUpdates.set(data);
    });

    this.hubConnection?.on('ReceiveARUpdate', (data: ARUpdate) => {
      this.incomingARUpdates.set(data);
    });
  }

  private addNotificationListener = () => {
    this.notificationConnection?.on('ReceiveNotification', (data: any) => {
      this.incomingNotifications.update(nots => [data, ...nots]);
      console.log('[SIGNALR NOTIFY] Nueva Notificación:', data);
    });

    this.notificationConnection?.on('ReceiveARUpdate', (data: ARUpdate) => {
      this.incomingARUpdates.set(data);
    });
  }

  public stopConnection = () => {
    this.hubConnection?.stop();
    this.notificationConnection?.stop();
    this.connectionStatus.set('Desconectado');
  }
}
