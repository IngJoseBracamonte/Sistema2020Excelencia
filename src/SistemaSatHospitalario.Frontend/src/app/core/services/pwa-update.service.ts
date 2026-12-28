import { ApplicationRef, Injectable, inject, isDevMode } from '@angular/core';
import { SwUpdate, VersionReadyEvent } from '@angular/service-worker';
import { EMPTY, concat, fromEvent, interval, merge } from 'rxjs';
import { filter, first } from 'rxjs/operators';
import { BUILD_INFO } from '../../../environments/build-info';

const UPDATE_CHECK_INTERVAL_MS = 5 * 60 * 1000;
const RELOAD_GUARD_TTL_MS = 90 * 1000;
const RELOAD_GUARD_KEY = 'sat_pwa_reload_guard_v2';

interface RemoteVersionManifest {
  version?: string;
  lastPr?: string;
  fullVersion?: string;
  buildId?: string;
}

interface ReloadGuard {
  token: string;
  attemptedAt: number;
}

/**
 * Mantiene la aplicación sincronizada con el build publicado.
 *
 * - En HTTPS/PWA usa VERSION_READY como señal de que Angular ya descargó la versión.
 * - En HTTP local compara version.json, que Nginx sirve sin caché.
 * - Nunca borra cookies, credenciales, localStorage ni bases de datos del navegador.
 */
@Injectable({
  providedIn: 'root'
})
export class PwaUpdateService {
  private readonly swUpdate = inject(SwUpdate, { optional: true });
  private readonly appRef = inject(ApplicationRef);
  private initialized = false;
  private updateCheckInFlight = false;
  private manifestCheckInFlight = false;
  private pendingVersionToken: string | null = null;

  public init(): void {
    if (this.initialized || isDevMode()) {
      return;
    }

    this.initialized = true;
    this.initServiceWorkerUpdates();
    this.initVersionChecks();
  }

  private initServiceWorkerUpdates(): void {
    if (!this.swUpdate?.isEnabled) {
      return;
    }

    this.swUpdate.versionUpdates
      .pipe(filter((event): event is VersionReadyEvent => event.type === 'VERSION_READY'))
      .subscribe((event) => {
        // VERSION_READY significa que la versión nueva está descargada. Una recarga
        // completa deja que el Service Worker cambie de versión de forma coherente.
        // No usar activateUpdate(): puede mezclar chunks antiguos y nuevos.
        this.pendingVersionToken = `sw:${event.latestVersion.hash}`;
        this.tryReloadPendingUpdate();
      });

    this.swUpdate.unrecoverable.subscribe(() => {
      this.pendingVersionToken = 'sw:unrecoverable';
      this.tryReloadPendingUpdate();
    });
  }

  private initVersionChecks(): void {
    const appIsStable$ = this.appRef.isStable.pipe(first((isStable) => isStable));
    const periodicChecks$ = interval(UPDATE_CHECK_INTERVAL_MS);

    const resumeChecks$ =
      typeof document !== 'undefined'
        ? merge(
            fromEvent(document, 'visibilitychange').pipe(
              filter(() => document.visibilityState === 'visible')
            ),
            fromEvent(document, 'focusout').pipe(
              filter(() => !this.isUserInteracting())
            )
          )
        : EMPTY;

    // Primera comprobación al estabilizar Angular, luego cada cinco minutos y al
    // volver a la pestaña o abandonar un campo editable.
    merge(concat(appIsStable$, periodicChecks$), resumeChecks$).subscribe(() => {
      void this.checkForUpdates();
    });
  }

  private async checkForUpdates(): Promise<void> {
    if (this.updateCheckInFlight) {
      return;
    }

    this.updateCheckInFlight = true;

    try {
      if (this.swUpdate?.isEnabled) {
        try {
          await this.swUpdate.checkForUpdate();
        } catch (error) {
          // Puede ocurrir cuando el navegador aún no ha terminado de registrar el SW.
          console.debug('[PWA] Verificación de Service Worker no disponible:', error);
        }
      }

      await this.checkRemoteManifestVersion();
      this.tryReloadPendingUpdate();
    } finally {
      this.updateCheckInFlight = false;
    }
  }

  public async checkRemoteManifestVersion(): Promise<void> {
    if (typeof globalThis.fetch !== 'function' || this.manifestCheckInFlight) {
      return;
    }

    this.manifestCheckInFlight = true;

    try {
      const response = await globalThis.fetch(`/version.json?_t=${Date.now()}`, {
        method: 'GET',
        cache: 'no-store',
        headers: {
          'Cache-Control': 'no-cache, no-store, must-revalidate',
          Pragma: 'no-cache'
        }
      });

      if (!response.ok) {
        return;
      }

      const manifest = (await response.json()) as RemoteVersionManifest;
      const remoteBuildId = manifest.buildId?.trim();
      const localBuildId = BUILD_INFO.buildId?.trim();
      const remoteFullVersion = manifest.fullVersion?.trim();

      const hasVersionMismatch = remoteBuildId
        ? remoteBuildId !== localBuildId
        : Boolean(remoteFullVersion && remoteFullVersion !== BUILD_INFO.fullVersion.trim());

      if (!hasVersionMismatch) {
        if (this.pendingVersionToken?.startsWith('manifest:')) {
          this.pendingVersionToken = null;
        }
        this.clearManifestReloadGuard();
        return;
      }

      this.pendingVersionToken = `manifest:${remoteBuildId || remoteFullVersion}`;
      this.tryReloadPendingUpdate();
    } catch {
      // Silencioso ante cortes transitorios de red LAN.
    } finally {
      this.manifestCheckInFlight = false;
    }
  }

  private tryReloadPendingUpdate(): void {
    const versionToken = this.pendingVersionToken;
    if (!versionToken || this.isUserInteracting() || !this.canReloadForToken(versionToken)) {
      return;
    }

    this.markReloadAttempt(versionToken);
    console.info('[PWA] Nueva versión disponible; recargando la aplicación.');
    globalThis.location.reload();
  }

  private isUserInteracting(): boolean {
    if (typeof document === 'undefined') {
      return false;
    }

    // No interrumpir una edición activa ni recargar una pestaña en segundo plano.
    return (
      document.visibilityState !== 'visible' ||
      Boolean(document.activeElement?.matches('input, textarea, select, [contenteditable="true"]'))
    );
  }

  private canReloadForToken(token: string): boolean {
    let rawGuard: string | null;

    try {
      rawGuard = globalThis.sessionStorage?.getItem(RELOAD_GUARD_KEY) ?? null;
    } catch {
      // Si el almacenamiento está bloqueado, es más seguro no iniciar una posible
      // secuencia infinita de recargas.
      return false;
    }

    if (!rawGuard) {
      return true;
    }

    let guard: ReloadGuard;
    try {
      guard = JSON.parse(rawGuard) as ReloadGuard;
    } catch {
      // Compatibilidad con el valor usado por la versión anterior del servicio.
      return true;
    }

    if (guard.token !== token || typeof guard.attemptedAt !== 'number') {
      return true;
    }

    // Si la recarga no consiguió actualizar el cliente (por ejemplo, una réplica
    // todavía antigua), permitir un nuevo intento después del periodo de enfriamiento.
    return Date.now() - guard.attemptedAt >= RELOAD_GUARD_TTL_MS;
  }

  private markReloadAttempt(token: string): void {
    try {
      const guard: ReloadGuard = { token, attemptedAt: Date.now() };
      globalThis.sessionStorage?.setItem(RELOAD_GUARD_KEY, JSON.stringify(guard));
    } catch {
      // No interrumpir la aplicación si el navegador restringe sessionStorage.
    }
  }

  private clearManifestReloadGuard(): void {
    try {
      const rawGuard = globalThis.sessionStorage?.getItem(RELOAD_GUARD_KEY);
      if (!rawGuard) {
        return;
      }

      const guard = JSON.parse(rawGuard) as ReloadGuard;
      if (guard.token?.startsWith('manifest:')) {
        globalThis.sessionStorage?.removeItem(RELOAD_GUARD_KEY);
      }
    } catch {
      // Ignorar almacenamiento restringido o un guard antiguo.
    }
  }
}
