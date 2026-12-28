import { Component, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { LucideAngularModule, Github } from 'lucide-angular';
import { BUILD_INFO } from '../../../environments/build-info';
import { SystemStatusService } from '../../core/services/system-status.service';

@Component({
  selector: 'app-github-test',
  standalone: true,
  imports: [CommonModule, LucideAngularModule],
  providers: [
    { provide: LucideAngularModule, useValue: LucideAngularModule.pick({ Github }) }
  ],
  template: `
    <div class="min-h-screen bg-slate-950 p-8 flex items-center justify-center">
      <div class="max-w-2xl w-full bg-slate-900/50 backdrop-blur-xl border border-blue-500/30 rounded-[40px] p-12 text-center shadow-2xl shadow-blue-500/10">
        <div class="mb-8 flex justify-center">
          <div class="p-6 bg-blue-500/20 rounded-full border border-blue-500/30">
            <i-lucide name="github" class="w-16 h-16 text-blue-400"></i-lucide>
          </div>
        </div>

        <h1 class="text-3xl font-black text-white mb-4 tracking-tight leading-tight">
          ESTADO DE PUBLICACIÓN
        </h1>
        <p class="text-sm text-blue-200/70 font-medium mb-8 leading-relaxed">
          La información del repositorio se consulta directamente en GitHub. El identificador de compilación corresponde al frontend que está servido en esta sesión; no se confunde con el último cambio de la rama principal.
        </p>

        <div class="mb-8 py-4 px-6 bg-slate-950/60 rounded-2xl border border-white/10 text-left">
          <div class="text-[11px] font-black uppercase tracking-widest text-slate-400 mb-2">
            Frontend actualmente servido
          </div>
          <div class="text-lg font-mono text-white font-bold">
            v{{ baseSystemVersion }}
          </div>
          <div class="text-xs text-slate-400 mt-1">
            Build ID: <span class="font-mono text-blue-200">{{ buildId }}</span>
          </div>
        </div>

        <div class="mb-8 py-5 px-6 bg-slate-950/60 rounded-2xl border border-blue-500/20 text-left">
          <div class="text-[11px] font-black uppercase tracking-widest text-blue-400 mb-2">
            Último Pull Request integrado en main
          </div>

          <ng-container *ngIf="systemStatus.latestPullRequest() as pr; else noPullRequest">
            <a [href]="pr.url" target="_blank" rel="noopener noreferrer"
              class="text-lg font-mono text-white font-bold hover:text-blue-300 underline underline-offset-4">
              PR #{{ pr.number }}
            </a>
            <p class="text-sm text-blue-100/80 mt-2 leading-relaxed">{{ pr.title }}</p>
            <div class="mt-4 grid grid-cols-1 sm:grid-cols-2 gap-3 text-xs text-slate-400">
              <div>
                <span class="block uppercase tracking-wider text-[9px] text-slate-500">Commit de integración</span>
                <span class="font-mono text-blue-200">{{ pr.commitSha }}</span>
              </div>
              <div>
                <span class="block uppercase tracking-wider text-[9px] text-slate-500">Fecha del commit</span>
                <span>{{ pr.commitDate ? (pr.commitDate | date:'dd/MM/yyyy HH:mm:ss') : 'No disponible' }}</span>
              </div>
            </div>
          </ng-container>

          <ng-template #noPullRequest>
            <p *ngIf="systemStatus.isLoading()" class="text-sm text-slate-300">
              Consultando los últimos cambios de main en GitHub...
            </p>
            <p *ngIf="!systemStatus.isLoading()" class="text-sm text-amber-300">
              Aún no hay información del último Pull Request integrado.
            </p>
          </ng-template>

          <p *ngIf="systemStatus.refreshError()" class="text-xs text-amber-300 mt-4">
            {{ systemStatus.refreshError() }}
          </p>
        </div>

        <div class="flex flex-col items-center gap-2 py-4 px-6 bg-blue-500/10 rounded-2xl border border-blue-500/20 w-fit mx-auto">
          <div class="flex items-center gap-3">
            <div class="w-2 h-2 rounded-full"
              [ngClass]="systemStatus.latestPullRequest() ? 'bg-green-500 animate-pulse' : 'bg-amber-400'"></div>
            <span class="text-xs font-black uppercase tracking-widest"
              [ngClass]="systemStatus.latestPullRequest() ? 'text-green-400' : 'text-amber-300'">
              {{ systemStatus.latestPullRequest() ? 'Consulta GitHub activa' : 'Estado de GitHub no confirmado' }}
            </span>
          </div>
          <span *ngIf="systemStatus.checkedAt() as checkedAt" class="text-[10px] text-slate-400">
            Última consulta: {{ checkedAt | date:'dd/MM/yyyy HH:mm:ss' }}
          </span>
          <span class="text-[10px] text-slate-500">Actualización automática cada 10 minutos mientras la aplicación está abierta.</span>
        </div>
      </div>
    </div>
  `
})
export class GithubTestComponent {
  readonly systemStatus = inject(SystemStatusService);
  readonly baseSystemVersion = BUILD_INFO.version;
  readonly buildId = BUILD_INFO.buildId.substring(BUILD_INFO.buildId.lastIndexOf('-') + 1);
}
