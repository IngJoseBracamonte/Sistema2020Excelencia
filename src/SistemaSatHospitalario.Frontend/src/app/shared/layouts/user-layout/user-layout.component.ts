import { Component, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterOutlet } from '@angular/router';
import { SidebarComponent } from '../../components/sidebar/sidebar.component';
import { NotificationCenterComponent } from '../../components/notification-center/notification-center.component';
import { ChatAssistantComponent } from '../../components/chat-assistant/chat-assistant.component';
import { LayoutService } from '../../../core/services/layout.service';
import { AuthService } from '../../../core/services/auth.service';
import { LucideAngularModule, Menu, X, LogOut } from 'lucide-angular';

@Component({
    selector: 'app-user-layout',
    standalone: true,
    imports: [CommonModule, RouterOutlet, SidebarComponent, NotificationCenterComponent, ChatAssistantComponent, LucideAngularModule],

    template: `
    <div class="flex h-screen bg-surface overflow-hidden">
      <!-- Desktop Sidebar (>= 1024px: siempre en flujo con transición de colapso) -->
      <aside class="hidden lg:block flex-shrink-0 transition-all duration-300 ease-in-out z-30"
             [class.w-64]="!layoutService.sidebarCollapsed()"
             [class.w-0]="layoutService.sidebarCollapsed()"
             [class.overflow-hidden]="layoutService.sidebarCollapsed()">
        <app-sidebar class="block w-64"></app-sidebar>
      </aside>

      <!-- Mobile/Tablet Off-Canvas Drawer Backdrop (< 1024px) -->
      @if (layoutService.sidebarOpen()) {
        <div class="fixed inset-0 bg-black/70 backdrop-blur-sm z-40 lg:hidden transition-opacity duration-300"
             (click)="layoutService.closeSidebar()"></div>
      }

      <!-- Mobile/Tablet Off-Canvas Drawer (< 1024px) -->
      <aside class="fixed inset-y-0 left-0 z-50 w-72 max-w-[85vw] bg-surface-card border-r border-glass-border shadow-2xl lg:hidden transform transition-transform duration-300 ease-in-out"
             [class.-translate-x-full]="!layoutService.sidebarOpen()"
             [class.translate-x-0]="layoutService.sidebarOpen()">
        <div class="relative h-full flex flex-col">
          <!-- Botón cerrar drawer en móvil/tablet -->
          <button (click)="layoutService.closeSidebar()"
                  class="absolute top-4 right-4 z-50 p-2 rounded-xl bg-white/5 hover:bg-white/10 text-slate-400 hover:text-white transition-colors cursor-pointer"
                  aria-label="Cerrar Menú">
            <lucide-icon [name]="icons.X" class="w-5 h-5"></lucide-icon>
          </button>
          <app-sidebar class="block w-full h-full overflow-hidden"></app-sidebar>
        </div>
      </aside>

      <!-- Main Content Area -->
      <main class="flex-1 flex flex-col min-w-0 overflow-hidden relative">
        <!-- Top Bar / Header -->
        <header class="h-14 sm:h-16 flex items-center justify-between px-3 sm:px-6 md:px-8 bg-surface/50 backdrop-blur-md border-b border-white/5 relative z-30">
          <div class="flex items-center gap-3">
            <!-- Botón para esconder/mostrar Sidebar (Móvil, Tablet y Desktop) -->
            <button (click)="layoutService.toggle()"
                    class="p-2 sm:p-2.5 rounded-xl bg-white/5 hover:bg-white/10 text-white border border-white/10 transition-all active:scale-95 flex items-center justify-center cursor-pointer shadow-sm hover:border-primary/40"
                    [attr.aria-label]="layoutService.sidebarOpen() ? 'Cerrar Menú' : 'Abrir Menú'"
                    title="Alternar Menú Lateral">
              <lucide-icon [name]="icons.Menu" class="w-5 h-5"></lucide-icon>
            </button>

            <!-- Botón Cerrar Sesión siempre accesible arriba a la izquierda (Tablet, Móvil y Desktop) -->
            <button type="button"
                    (click)="authService.logout()"
                    class="px-3 py-2 sm:py-2.5 rounded-xl bg-rose-500/10 hover:bg-rose-500/20 text-rose-400 hover:text-rose-300 border border-rose-500/25 transition-all active:scale-95 flex items-center gap-2 cursor-pointer shadow-sm"
                    aria-label="Cerrar Sesión"
                    title="Cerrar Sesión">
              <lucide-icon [name]="icons.LogOut" class="w-4 h-4 shrink-0"></lucide-icon>
              <span class="text-[10px] font-black uppercase tracking-wider">Cerrar Sesión</span>
            </button>

            <!-- Logotipo / Título rápido para pantallas móviles -->
            <span class="text-sm font-black text-white tracking-tight uppercase lg:hidden">
              SAT <span class="text-primary-glow">Hosp</span>
            </span>
          </div>
          
          <div class="flex items-center gap-3 sm:gap-6">
            <app-notification-center></app-notification-center>
            
            <!-- Perfil de usuario simplificado -->
            <div class="h-8 w-8 rounded-full bg-indigo-500/20 border border-indigo-500/30 flex items-center justify-center">
              <span class="text-[10px] font-black text-indigo-400">JB</span>
            </div>
          </div>
        </header>
        
        <!-- Vista de contenido con scroll -->
        <div class="flex-1 overflow-y-auto pt-2 sm:pt-4 px-2 sm:px-4 md:px-6 pb-6 relative">
          <div class="max-w-7xl mx-auto animate-fade-in-up">
            <router-outlet></router-outlet>
          </div>
        </div>

        <!-- Pattern decorativo sutil en el fondo -->
        <div class="absolute top-0 right-0 p-32 opacity-[0.03] pointer-events-none -z-10">
           <svg width="400" height="400" viewBox="0 0 100 100">
             <circle cx="50" cy="50" r="40" stroke="currentColor" stroke-width="0.5" fill="none" class="text-blue-500" />
           </svg>
        </div>
      </main>
      <app-chat-assistant></app-chat-assistant>
    </div>
  `,
    styles: [`
    @keyframes slideIn {
      from { transform: translateX(-20px); opacity: 0; }
      to { transform: translateX(0); opacity: 1; }
    }
    @keyframes fadeInUp {
      from { opacity: 0; }
      to { opacity: 1; }
    }
    .animate-slide-in {
      animation: slideIn 0.5s ease-out forwards;
    }
    .animate-fade-in-up {
      animation: fadeInUp 0.5s ease-out 0.2s forwards;
      opacity: 0;
    }
  `]
})
export class UserLayoutComponent {
  readonly layoutService = inject(LayoutService);
  readonly authService = inject(AuthService);
  icons = {
    Menu,
    X,
    LogOut
  };
}
