import { ApplicationRef, Injectable, inject, isDevMode } from '@angular/core';
import { SwUpdate, VersionReadyEvent } from '@angular/service-worker';
import { concat, fromEvent, interval, merge, EMPTY } from 'rxjs';
import { filter, first } from 'rxjs/operators';
import { BUILD_INFO } from '../../../environments/build-info';

const STARTUP_RELOAD_WINDOW_MS = 15_000;
const UPDATE_CHECK_INTERVAL_MS = 5 * 60 * 1000;
const RELOAD_GUARD_KEY = 'sat_pwa_last_reloaded_hash';

interface RemoteVersionManifest {
  version?: string;
  lastPr?: string;
  fullVersion?: string;
  buildId?: string;
}

/**
 * Gestiona la actualización automática de la aplicación tanto vía Service Worker (HTTPS)
 * como vía manifiesto HTTP sin caché (/version.json) en red local (http://servidorex y http://192.168.0.2).
 */
@Injectable({
  providedIn: 'root'
})
export class PwaUpdateService {
  private readonly swUpdate = inject(SwUpdate, { optional: true });
  private readonly appRef = inject(ApplicationRef);
  private initialized = false;

  public init(): void {
    if (this.initialized || isDevMode()) {
      return;
    }
    this.initialized = true;

    this.initServiceWorkerUpdates();
    this.initHttpManifestPolling();
  }

  private initServiceWorkerUpdates(): void {
    if (!this.swUpdate?.isEnabled) {
      return;
    }

    this.swUpdate.versionUpdates
      .pipe(filter((evt): evt is VersionReadyEvent => evt.type === 'VERSION_READY'))
      .subscribe(async (evt) => {
        try {
          const activated = await this.swUpdate!.activateUpdate();
          if (!activated) {
            return;
          }

          this.reloadSafelyIfEligible(`sw:${evt.latestVersion.hash}`);
        } catch (err) {
          console.warn('[PWA] No se pudo activar la nueva versión del Service Worker:', err);
        }
      });

    this.swUpdate.unrecoverable.subscribe(() => {
      if (this.canReloadForHash('unrecoverable')) {
        this.markReloadedHash('unrecoverable');
        globalThis.location.reload();
      }
    });
  }

  private initHttpManifestPolling(): void {
    const appIsStable$ = this.appRef.isStable.pipe(first((isStable) => isStable));
    const everyFiveMinutes$ = interval(UPDATE_CHECK_INTERVAL_MS);
    const visibilityVisible$ =
      typeof document !== 'undefined'
        ? fromEvent(document, 'visibilitychange').pipe(filter(() => document.visibilityState === 'visible'))
        : EMPTY;

    merge(concat(appIsStable$, everyFiveMinutes$), visibilityVisible$).subscribe(() => {
      if (this.swUpdate?.isEnabled) {
        this.swUpdate.checkForUpdate().catch((err) => {
          console.debug('[PWA] Verificación de Service Worker omitida:', err);
        });
      }

      void this.checkRemoteManifestVersion();
    });
  }

  public async checkRemoteManifestVersion(): Promise<void> {
    if (typeof globalThis.fetch !== 'function') {
      return;
    }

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

      const hasBuildMismatch = Boolean(remoteBuildId && localBuildId && remoteBuildId !== localBuildId);
      const hasVersionMismatch = Boolean(
        !remoteBuildId &&
          manifest.fullVersion?.trim() &&
          manifest.fullVersion.trim() !== BUILD_INFO.fullVersion.trim()
      );

      if (!hasBuildMismatch && !hasVersionMismatch) {
        return;
      }

      const targetToken = `manifest:${remoteBuildId || manifest.fullVersion}`;
      if (this.swUpdate?.isEnabled) {
        await this.swUpdate.activateUpdate().catch(() => false);
      }

      this.reloadSafelyIfEligible(targetToken);
    } catch {
      // Silencioso ante cortes transitorios de red LAN
    }
  }

  private reloadSafelyIfEligible(versionToken: string): void {
    if (!this.canReloadForHash(versionToken)) {
      return;
    }

    const isInitialBoot = typeof performance !== 'undefined' && performance.now() < STARTUP_RELOAD_WINDOW_MS;
    if (!isInitialBoot && this.isUserTypingInFormField()) {
      return;
    }

    this.markReloadedHash(versionToken);
    globalThis.location.reload();
  }

  private isUserTypingInFormField(): boolean {
    if (typeof document === 'undefined') {
      return false;
    }

    const activeTag = document.activeElement?.tagName?.toUpperCase();
    return activeTag === 'INPUT' || activeTag === 'TEXTAREA' || activeTag === 'SELECT';
  }

  private canReloadForHash(hash: string): boolean {
    try {
      return globalThis.sessionStorage?.getItem(RELOAD_GUARD_KEY) !== hash;
    } catch {
      return false;
    }
  }

  private markReloadedHash(hash: string): void {
    try {
      globalThis.sessionStorage?.setItem(RELOAD_GUARD_KEY, hash);
    } catch {
      // Ignorar si sessionStorage está restringido
    }
  }
}
