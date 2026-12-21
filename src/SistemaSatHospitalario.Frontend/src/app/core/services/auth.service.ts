import { Injectable, inject, signal, computed } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { tap, catchError } from 'rxjs/operators';
import { Observable, throwError } from 'rxjs';
import { environment } from '../../../environments/environment';
import { StorageService } from './storage.service';
import { UserRole, RoleGroups, RoleKeywords } from '../models/user-role.enum';

export interface LoginRequest {
  username: string;
  password: string;
}

export interface AuthResponse {
  token: string;
  username: string;
  role: string;
  id: string;
  permissions: string[];
  requirePasswordReset: boolean;
}

@Injectable({
  providedIn: 'root'
})
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly storage = inject(StorageService);
  private readonly apiUrl = `${environment.apiUrl}/api/Auth/login`;

  // Estado reactivo (Signal)
  public currentUser = signal<AuthResponse | null>(this.getUserFromSession());

  // Helper de Permisos
  public isAuthorized(permission: string): boolean {
    if (this.isAdministrador()) return true;
    return this.currentUser()?.permissions?.includes(permission) || false;
  }

  // Helpers de Roles Normalizados (Senior Standardized)
  private hasRole(role: UserRole | string): boolean {
    const currentRole = this.currentUser()?.role;
    return currentRole?.toLowerCase() === role?.toLowerCase();
  }

  private isInGroup(roles: string[]): boolean {
    const currentRole = this.currentUser()?.role || '';
    return roles.some(r => r.toLowerCase() === currentRole.toLowerCase());
  }

  // Helpers de Roles Reactivos (Senior Standardized V17.0)
  public isAdmin = computed(() => this.isInGroup(RoleGroups.Administrative));
  public isAdministrador = this.isAdmin; // Alias para compatibilidad

  public isParticularAssistant = computed(() => 
    this.hasRole(UserRole.AsistenteParticular) || this.isAdmin()
  );

  public isInsuranceAssistant = computed(() => 
    this.hasRole(UserRole.AsistenteSeguro) || this.hasRole(UserRole.AsistenteSeguros) || this.isAdmin()
  );

  public isSupervisor = computed(() => 
    this.hasRole(UserRole.Supervisor) || this.isAdmin()
  );

  public isInventorySupervisor = computed(() => {
    const role = this.currentUser()?.role?.toLowerCase() || '';
    return role.includes('inventario') || role.includes('supervisor') || this.isAdmin();
  });

  public isCajero = computed(() => 
    this.isParticularAssistant() || this.isInsuranceAssistant() || this.isAdmin()
  );
  
  public isMedico = computed(() => 
    this.hasRole(UserRole.Medico) || this.isAdmin()
  );

  /**
   * Senior Imaging Strategy (V16.0):
   * Differentiates between RX and Tomography assistants while sharing the same base infrastructure.
   */
  public isImagingOperator = computed(() => 
    this.isRxAssistant() || this.isTomographyAssistant() || this.isAdmin()
  );

  public isRxAssistant = computed(() => {
    const role = this.currentUser()?.role?.toLowerCase() || '';
    return (role.includes(RoleKeywords.RX) || role.includes(RoleKeywords.Farmacia) || role.includes(RoleKeywords.AsistenteRX)) && !this.isAdmin();
  });

  public isTomographyAssistant = computed(() => {
    const role = this.currentUser()?.role?.toLowerCase() || '';
    return role.includes(RoleKeywords.TomografiaAccented) || role.includes(RoleKeywords.Tomografia) || this.isAdmin();
  });

  public isFarmacia = computed(() => {
    const role = this.currentUser()?.role?.toLowerCase() || '';
    return role === RoleKeywords.Farmacia || this.isAdmin();
  });

  public isHospitalAssistant = computed(() => {
    const role = this.currentUser()?.role?.toLowerCase() || '';
    return role.includes(RoleKeywords.Hospitalario) || this.isAdmin();
  });

  public isEmergencyAssistant = computed(() => {
    const role = this.currentUser()?.role?.toLowerCase() || '';
    return role.includes(RoleKeywords.Emergencia) || this.isAdmin();
  });

  public isLabAssistant = computed(() => {
    const role = this.currentUser()?.role?.toLowerCase() || '';
    return role.includes('laboratorio') || role.includes('bioanalista') || this.isAdmin();
  });

  public canViewMonetaryValues = computed(() => {
    if (this.isAdmin() || this.isSupervisor() || this.isCajero()) {
      return true;
    }
    const role = (this.currentUser()?.role || '').toLowerCase();
    const isNursingRole =
      role.includes('enfermer') ||
      role.includes(RoleKeywords.Hospitalario) ||
      role.includes(RoleKeywords.Emergencia);
    return !isNursingRole;
  });

  // Recupera la sesión persistida (Abstracted via StorageService)
  private getUserFromSession(): AuthResponse | null {
    const data = this.storage.getAuthData();
    if (data.token && data.username && data.role && data.id) {
      return { 
        token: data.token, 
        username: data.username, 
        role: data.role, 
        id: data.id,
        permissions: data.permissions,
        requirePasswordReset: data.requirePasswordReset
      };
    }
    return null;
  }

  login(credentials: LoginRequest): Observable<AuthResponse> {
    return this.http.post<any>(this.apiUrl, credentials).pipe(
      tap(response => {
        const id = response.userId || response.id;
        const permissions = response.permissions || [];
        
        // Almacenar usando el nuevo StorageService
        this.storage.saveAuthData(response.token, response.username, response.role, id, permissions, response.requirePasswordReset);

        const authResp: AuthResponse = {
          token: response.token,
          username: response.username,
          role: response.role,
          id: id,
          permissions: permissions,
          requirePasswordReset: response.requirePasswordReset
        };

        // Actualizar UI reactiva
        this.currentUser.set(authResp);

        if (response.requirePasswordReset) {
          this.router.navigate(['/reset-password']);
        }
      }),
      catchError(err => {
        if (err?.status === 0 || err?.status === 502 || err?.status === 503 || err?.status === 504) {
          return throwError(() => new Error('El servidor está iniciando tras el reinicio. Espere unos segundos e intente nuevamente.'));
        }
        return throwError(() => new Error('Credenciales inválidas o Error en el Servidor'));
      })
    );
  }

  public updateRequirePasswordReset(requireReset: boolean): void {
    const user = this.currentUser();
    if (user) {
      const updatedUser = { ...user, requirePasswordReset: requireReset };
      this.currentUser.set(updatedUser);
      this.storage.saveAuthData(
        updatedUser.token,
        updatedUser.username,
        updatedUser.role,
        updatedUser.id,
        updatedUser.permissions,
        updatedUser.requirePasswordReset
      );
    }
  }

  logout(): void {
    this.storage.clearAuthData();
    this.currentUser.set(null);
    this.router.navigate(['/login']);
  }

  getToken(): string | null {
    return this.currentUser()?.token || null;
  }

  isAuthenticated(): boolean {
    return !!this.getToken();
  }

  requestPasswordReset(username: string): Observable<any> {
    return this.http.post(`${environment.apiUrl}/api/Auth/request-reset`, { username });
  }
}
