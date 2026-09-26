import { Injectable, signal, inject } from '@angular/core';
import { Router, NavigationEnd } from '@angular/router';
import { filter } from 'rxjs';

@Injectable({
  providedIn: 'root'
})
export class LayoutService {
  private readonly router = inject(Router);

  // Estado del drawer para Móvil y Tablet (< 1024px)
  public sidebarOpen = signal<boolean>(false);

  // Estado de colapso para Desktop (>= 1024px)
  public sidebarCollapsed = signal<boolean>(false);

  constructor() {
    // Cerrar automáticamente el sidebar en móvil/tablet tras cualquier navegación
    this.router.events.pipe(
      filter(event => event instanceof NavigationEnd)
    ).subscribe(() => {
      this.closeSidebar();
    });
  }

  public toggle(): void {
    if (typeof window !== 'undefined' && window.innerWidth < 1024) {
      this.sidebarOpen.update(val => !val);
    } else {
      this.sidebarCollapsed.update(val => !val);
    }
  }

  public toggleSidebar(): void {
    this.sidebarOpen.update(val => !val);
  }

  public openSidebar(): void {
    this.sidebarOpen.set(true);
  }

  public closeSidebar(): void {
    this.sidebarOpen.set(false);
  }

  public toggleDesktopCollapse(): void {
    this.sidebarCollapsed.update(val => !val);
  }
}
