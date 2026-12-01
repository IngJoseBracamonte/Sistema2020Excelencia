import { ApplicationRef, Injectable, inject } from '@angular/core';
import { SwUpdate, VersionReadyEvent } from '@angular/service-worker';
import { concat, interval } from 'rxjs';
import { filter, first } from 'rxjs/operators';

const STARTUP_RELOAD_WINDOW_MS = 15_000;
const UPDATE_CHECK_INTERVAL_MS = 5 * 60 * 1000;
const RELOAD_GUARD_KEY = 'sat_pwa_last_reloaded_hash';

/**
 * Gestiona la actualización automática del Service Worker (Angular PWA)
 * cuando Watchtower despliega una nueva imagen del contenedor frontend.
 */
@Injectable({
  providedIn: 'root'
})
export class PwaUpdateService {
  private readonly swUpdate = inject(SwUpdate, { optional: true });
  private readonly appRef = inject(ApplicationRef);

  public init(): void {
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

          const targetHash = evt.latestVersion.hash;
          const isInitialBoot = typeof performance !== 'undefined' && performance.now() < STARTUP_RELOAD_WINDOW_MS;

          if (isInitialBoot && this.canReloadForHash(targetHash)) {
            this.markReloadedHash(targetHash);
            globalThis.location.reload();
          }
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

    const appIsStable$ = this.appRef.isStable.pipe(first((isStable) => isStable));
    const everyFiveMinutes$ = interval(UPDATE_CHECK_INTERVAL_MS);

    concat(appIsStable$, everyFiveMinutes$).subscribe(() => {
      this.swUpdate!.checkForUpdate().catch((err) => {
        console.debug('[PWA] Verificación de actualización omitida:', err);
      });
    });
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
