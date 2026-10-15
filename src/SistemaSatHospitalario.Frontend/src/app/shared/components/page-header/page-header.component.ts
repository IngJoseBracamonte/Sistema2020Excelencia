import { Component, Input } from '@angular/core';
import { CommonModule } from '@angular/common';

@Component({
  selector: 'app-page-header',
  standalone: true,
  imports: [CommonModule],
  template: `
    <header class="flex flex-col md:flex-row md:items-center justify-between bg-surface-card backdrop-blur-3xl p-4 md:p-5 rounded-[2rem] border border-white/5 relative overflow-hidden shadow-2xl gap-4">
      <div class="absolute top-0 right-0 w-64 h-64 bg-primary/5 rounded-full -z-10 blur-3xl"></div>
      <div class="flex items-center space-x-4 sm:space-x-6 min-w-0">
        <div [ngClass]="iconBgClass" class="h-10 w-10 sm:h-12 sm:w-12 rounded-xl border flex items-center justify-center shadow-lg shrink-0">
          <ng-content select="[header-icon]"></ng-content>
        </div>
        <div class="min-w-0">
          <h1 class="text-xl sm:text-2xl font-black text-white tracking-tighter uppercase truncate">{{ title }}</h1>
          <p *ngIf="subtitle" class="text-[9px] font-black text-slate-500 uppercase tracking-widest mt-0.5 italic truncate">{{ subtitle }}</p>
        </div>
      </div>
      <div class="flex flex-wrap items-center gap-3">
        <ng-content select="[header-actions]"></ng-content>
      </div>
    </header>
  `
})
export class PageHeaderComponent {
  @Input({ required: true }) title: string = '';
  @Input() subtitle?: string;
  @Input() iconBgClass: string = 'bg-primary/10 text-primary border-primary/20 shadow-primary/5';
}
