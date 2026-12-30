import { Component, inject, signal, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { environment } from '../../../environments/environment';
import { formatTelefonoVenezolano } from '../../core/utils/compromiso-pdf.util';
import { LucideAngularModule, Shield, Download, Calendar, Search, RefreshCcw, ChevronRight, Check, AlertTriangle, X } from 'lucide-angular';

@Component({
  selector: 'app-seguros-dashboard',
  standalone: true,
  imports: [CommonModule, FormsModule, LucideAngularModule],
  template: `
<div class="p-3 sm:p-5 md:p-8 max-w-[1700px] space-y-4 sm:space-y-6 animate-fade-in relative z-10">
    <!-- Header Estilo "Clear" Moderno -->
    <div class="px-0 pb-2 animate-fade-in relative">
        <div class="flex flex-col sm:flex-row items-start sm:items-center justify-between p-4 sm:p-6 bg-white/[0.02] border border-white/5 rounded-2xl sm:rounded-3xl gap-4 transition-all">
            <div class="flex items-center gap-4 sm:gap-6">
                <!-- Icono Estilo Estación Claro -->
                <div class="h-12 w-12 sm:h-14 sm:w-14 bg-emerald-500/5 border border-emerald-500/20 rounded-xl flex items-center justify-center text-emerald-500 shadow-xl shadow-emerald-500/10 shrink-0">
                    <lucide-icon [name]="icons.Shield" class="w-6 h-6 sm:w-7 sm:h-7"></lucide-icon>
                </div>
                <div>
                    <h1 class="text-xl sm:text-2xl font-black text-white/90 tracking-tight uppercase leading-none">Garantías Ingresadas</h1>
                    <p class="text-[8px] font-black text-slate-500 uppercase tracking-[0.2em] mt-1.5 sm:mt-2 italic">Registro e Historial de Garantías Prendarias y Fiadores</p>
                </div>
            </div>
        </div>
    </div>

    <!-- Barra de Filtros Consolidada (Estilo CxC) -->
    <div class="px-0 animate-fade-in-up">
        <div class="flex flex-col md:flex-row items-stretch bg-white/[0.02] border border-white/5 rounded-2xl sm:rounded-[2rem] p-2 gap-2 relative overflow-hidden group">
            <!-- Buscador Minimalista -->
            <div class="relative flex-[1.5] min-w-[250px]">
                <input type="text" [ngModel]="nombreFiltro()" (ngModelChange)="nombreFiltro.set($event)"
                    (keyup.enter)="loadPacientes()" placeholder="Buscar por Nombre o Cédula..."
                    class="w-full pl-20 pr-4 py-3 bg-transparent border-none focus:ring-0 font-bold text-sm tracking-tight text-white placeholder:text-slate-600 uppercase">
                <lucide-icon [name]="icons.Search"
                    class="w-5 h-5 absolute left-4 top-1/2 -translate-y-1/2 text-slate-500 group-focus-within:text-emerald-500 transition-colors"></lucide-icon>
            </div>

            <div class="hidden md:block w-px bg-white/5 my-2"></div>

            <!-- Selectores de Fecha -->
            <div class="flex flex-wrap sm:flex-nowrap items-center gap-3 sm:gap-4 px-3 sm:px-4 py-2 bg-white/5 rounded-xl md:bg-transparent md:rounded-none flex-1 justify-around">
                <div class="flex flex-col relative group">
                    <span class="text-[7px] font-black text-emerald-500 uppercase tracking-widest mb-0.5">Desde</span>
                    <input type="date" [ngModel]="fechaDesde()" (ngModelChange)="fechaDesde.set($event); loadPacientes()"
                        class="absolute inset-0 opacity-0 cursor-pointer z-10">
                    <div class="bg-transparent border-none p-0 text-[10px] font-black text-white uppercase cursor-pointer flex items-center gap-2">
                        {{ fechaDesde() | date:'dd/MM/yyyy' }}
                        <lucide-icon [name]="icons.Calendar" class="w-3 h-3 text-emerald-500 opacity-40"></lucide-icon>
                    </div>
                </div>
                <div class="h-6 w-px bg-white/10 mx-2"></div>
                <div class="flex flex-col relative group">
                    <span class="text-[7px] font-black text-emerald-500 uppercase tracking-widest mb-0.5">Hasta</span>
                    <input type="date" [ngModel]="fechaHasta()" (ngModelChange)="fechaHasta.set($event); loadPacientes()"
                        class="absolute inset-0 opacity-0 cursor-pointer z-10">
                    <div class="bg-transparent border-none p-0 text-[10px] font-black text-white uppercase cursor-pointer flex items-center gap-2">
                        {{ fechaHasta() | date:'dd/MM/yyyy' }}
                        <lucide-icon [name]="icons.Calendar" class="w-3 h-3 text-emerald-500 opacity-40"></lucide-icon>
                    </div>
                </div>
            </div>

            <div class="hidden md:block w-px bg-white/5 my-2"></div>

            <!-- Selector de Estado -->
            <div class="relative flex-1">
                <select [ngModel]="estadoFiltro()" (ngModelChange)="estadoFiltro.set($event); loadPacientes()"
                    class="w-full h-full pl-6 pr-10 bg-transparent border-none text-[10px] font-black uppercase tracking-widest text-white outline-none appearance-none cursor-pointer focus:ring-0">
                    <option value="Todos">TODAS LAS GARANTÍAS</option>
                    <option value="CuentasPorCobrar">CUENTAS POR COBRAR</option>
                    <option value="Pagada">CUENTAS PAGADAS</option>
                </select>
                <lucide-icon [name]="icons.ChevronRight"
                    class="w-3 h-3 absolute right-4 top-1/2 -translate-y-1/2 text-slate-500 rotate-90 pointer-events-none"></lucide-icon>
            </div>

            <button (click)="loadPacientes()"
                class="bg-emerald-500 hover:bg-emerald-600 text-white px-6 sm:px-8 py-3 rounded-xl sm:rounded-2xl font-black text-[10px] uppercase tracking-widest transition-all active:scale-95 shadow-lg shadow-emerald-500/20 text-center flex items-center justify-center">
                <span *ngIf="!isLoading()">FILTRAR</span>
                <lucide-icon *ngIf="isLoading()" [name]="icons.RefreshCcw" class="w-4 h-4 animate-spin mx-auto"></lucide-icon>
            </button>
        </div>
    </div>

    <!-- Barra Consolidadora Flotante / Alerta de Selección Masiva -->
    <div *ngIf="selectedPacientes().length > 0" class="px-0 animate-fade-in">
        <div class="flex flex-col md:flex-row items-center justify-between p-4 sm:p-6 bg-emerald-500/10 border border-emerald-500/20 rounded-2xl sm:rounded-3xl transition-all gap-4">
            <div class="flex items-center gap-4">
                <div class="h-10 w-10 bg-emerald-500/20 border border-emerald-500/30 rounded-xl flex items-center justify-center text-emerald-400 shrink-0">
                    <lucide-icon [name]="icons.Shield" class="w-5 h-5"></lucide-icon>
                </div>
                <div>
                    <h3 class="text-xs font-black text-white uppercase tracking-wider">Acción Consolidada</h3>
                    <p class="text-[9px] text-emerald-400 font-bold uppercase tracking-wide">
                        {{ selectedPacientes().length }} servicios seleccionados. Total Acumulado: 
                        <span class="font-mono text-white text-xs font-black">$ {{ getSelectedTotal() | number:'1.2-2' }}</span>
                    </p>
                </div>
            </div>
            
            <div class="flex items-center gap-3">
                <button (click)="clearSelection()"
                        class="bg-white/5 hover:bg-white/10 text-white/70 border border-white/5 px-4 py-2.5 rounded-xl font-black text-[9px] uppercase tracking-widest transition-all">
                    Limpiar
                </button>
                <button (click)="emitirCompromisoSeleccionados(true)"
                        class="bg-indigo-600 hover:bg-indigo-500 text-white px-4 sm:px-5 py-2.5 rounded-xl font-black text-[9px] uppercase tracking-widest transition-all active:scale-95 shadow-lg shadow-indigo-600/15 flex items-center gap-1.5">
                    Emitir Garantía Única
                    <lucide-icon [name]="icons.Shield" class="w-3.5 h-3.5"></lucide-icon>
                </button>
                <button (click)="emitirCompromisoSeleccionados(false)"
                        class="bg-emerald-600 hover:bg-emerald-500 text-white px-4 sm:px-5 py-2.5 rounded-xl font-black text-[9px] uppercase tracking-widest transition-all active:scale-95 shadow-lg shadow-emerald-600/15 flex items-center gap-1.5">
                    Generar Compromiso Único
                    <lucide-icon [name]="icons.Download" class="w-3.5 h-3.5"></lucide-icon>
                </button>
            </div>
        </div>
    </div>

    <!-- Banner de Error Inline -->
    <div *ngIf="errorMessage()" class="bg-rose-500/10 border border-rose-500/20 p-4 rounded-xl text-rose-400 text-xs font-bold flex items-center justify-between animate-fade-in">
        <div class="flex items-center gap-3">
            <lucide-icon [name]="icons.AlertTriangle" class="w-4 h-4 shrink-0"></lucide-icon>
            <span class="uppercase tracking-wider">{{ errorMessage() }}</span>
        </div>
        <button type="button" (click)="errorMessage.set(null)" aria-label="Cerrar error" class="p-1 hover:bg-rose-500/20 rounded-lg">
            <lucide-icon [name]="icons.X" class="w-3.5 h-3.5"></lucide-icon>
        </button>
    </div>

    <!-- Listado: Vista de Tabla Premium -->
    <div class="bg-white/[0.02] border border-white/5 rounded-2xl sm:rounded-3xl overflow-hidden shadow-2xl animate-fade-in-up">
        <div class="overflow-x-auto min-w-full">
            <table class="w-full text-left border-collapse min-w-[700px] sm:min-w-full">
                <thead>
                    <tr class="border-b border-white/5">
                        <th class="px-4 py-4 w-12 text-center"></th>
                        <th class="px-6 py-4 text-[9px] font-black text-slate-500 uppercase tracking-[0.2em]">Fecha Ingreso</th>
                        <th class="px-6 py-4 text-[9px] font-black text-slate-500 uppercase tracking-[0.2em]">Paciente</th>
                        <th class="px-6 py-4 text-[9px] font-black text-slate-500 uppercase tracking-[0.2em] text-center">Estado Cuenta</th>
                        <th class="px-6 py-4 text-[9px] font-black text-slate-500 uppercase tracking-[0.2em] text-right">Monto ($)</th>
                        <th class="px-6 py-4 text-[9px] font-black text-slate-500 uppercase tracking-[0.2em] text-center">Acción</th>
                    </tr>
                </thead>
                <tbody class="divide-y divide-white/5">
                    <tr *ngFor="let p of pacientes()" 
                        [ngClass]="{'bg-white/[0.06] border-emerald-500/30': isSelected(p)}"
                        class="hover:bg-white/[0.04] transition-all group/row border-l-2 border-transparent">
                        <td class="px-4 py-4 text-center">
                            <input type="checkbox" 
                                   [checked]="isSelected(p)" 
                                   (change)="toggleSelect(p)"
                                   class="rounded border-white/10 bg-black/40 text-emerald-500 focus:ring-0 cursor-pointer w-4 h-4">
                        </td>
                        <td class="px-6 py-4">
                            <div class="flex items-center gap-3">
                                <span class="text-[10px] font-black text-white uppercase tracking-tighter">{{ p.fechaCreacion | date:'dd/MM/yyyy' }}</span>
                            </div>
                        </td>
                        <td class="px-6 py-4">
                            <div class="flex flex-col">
                                <h4 class="text-[11px] font-black text-white uppercase tracking-tight leading-tight group-hover/row:text-emerald-500 transition-colors">
                                    {{ p.pacienteNombre }}
                                </h4>
                                <p class="text-[9px] font-mono text-slate-600 uppercase tracking-widest mt-1">{{ p.pacienteCedula }}</p>
                                <span class="text-[8px] text-slate-500 font-bold uppercase mt-1">{{ p.seguroNombre }}</span>
                                <span *ngIf="p.garantiaDescripcion" class="text-[8px] text-indigo-400 font-black uppercase mt-1">Garantía: {{ p.garantiaDescripcion }}</span>
                                <span *ngIf="p.fechaVencimiento"
                                    [ngClass]="(p.diasVencidos ?? 0) > 0 ? 'text-rose-400' : 'text-sky-300'"
                                    class="text-[8px] font-black uppercase mt-1">
                                    {{ (p.diasVencidos ?? 0) > 0 ? ('VENCIDO: ' + p.diasVencidos + 'd (' + (p.fechaVencimiento | date:'dd/MM/yyyy') + ')') : ('Vence: ' + (p.fechaVencimiento | date:'dd/MM/yyyy') + (p.diasLiquidar ? ' (' + p.diasLiquidar + 'd)' : '')) }}
                                </span>
                                <span *ngIf="p.informacionAdicional" class="text-[8px] text-amber-300 font-bold uppercase mt-1">
                                    Condición: {{ p.informacionAdicional }}
                                </span>
                            </div>
                        </td>
                        <td class="px-6 py-4 text-center">
                            <div class="flex flex-col gap-1 items-center">
                                <span *ngIf="p.estado === 'Cobrada' || p.estado === 'Pagada'" class="inline-flex items-center gap-2 px-3 py-1 bg-emerald-500/10 border border-emerald-500/20 text-emerald-400 rounded-lg text-[8px] font-black uppercase tracking-widest">
                                    PAGADA
                                </span>
                                <span *ngIf="p.estado !== 'Cobrada' && p.estado !== 'Pagada'" class="inline-flex items-center gap-2 px-3 py-1 bg-indigo-500/10 border border-indigo-500/20 text-indigo-400 rounded-lg text-[8px] font-black uppercase tracking-widest">
                                    CUENTAS POR COBRAR
                                </span>
                            </div>

                            <!-- Semáforo de Morosidad (> 30 días) -->
                            <div *ngIf="p.esMoroso" class="mt-2 flex items-center justify-center gap-1.5 animate-pulse">
                                <div class="w-1.5 h-1.5 rounded-full bg-rose-500"></div>
                                <span class="text-[7px] font-black text-rose-500 uppercase tracking-tighter">Moroso (>30d)</span>
                                <lucide-icon [name]="icons.AlertTriangle" class="w-2.5 h-2.5 text-rose-500"></lucide-icon>
                            </div>

                        </td>
                        <td class="px-6 py-4 text-right">
                            <span class="text-sm font-black font-mono tracking-tighter text-emerald-400">$ {{ p.montoTotalBase | number:'1.2-2' }}</span>
                        </td>
                        <td class="px-6 py-4 text-center">
                            <div class="flex items-center justify-center gap-2">
                                <button (click)="openCompromiso(p, true)" 
                                    [class]="p.garantiaGenerada ? 'bg-indigo-500 text-white' : 'bg-indigo-500/10 text-indigo-500 hover:bg-indigo-500 hover:text-white'"
                                    class="inline-flex items-center gap-2 px-4 py-2 border border-indigo-500/20 rounded-xl text-[8px] font-black uppercase tracking-widest transition-all hover:scale-105 active:scale-95 group/btn shadow-lg shadow-indigo-500/5">
                                    {{ p.garantiaGenerada ? 'Re-emitir Garantía' : 'Emitir Garantía' }}
                                    <lucide-icon [name]="icons.Shield" class="w-3 h-3 group-hover/btn:scale-110 transition-transform"></lucide-icon>
                                </button>
                                
                                <button (click)="openCompromiso(p, false)" 
                                    [class]="p.compromisoGenerado ? 'bg-emerald-500 text-white' : 'bg-emerald-500/10 text-emerald-500 hover:bg-emerald-500 hover:text-white'"
                                    class="inline-flex items-center gap-2 px-4 py-2 border border-emerald-500/20 rounded-xl text-[8px] font-black uppercase tracking-widest transition-all hover:scale-105 active:scale-95 group/btn shadow-lg shadow-emerald-500/5">
                                    {{ p.compromisoGenerado ? 'Re-emitir Compromiso' : 'Generar Compromiso' }}
                                    <lucide-icon [name]="icons.Download" class="w-3 h-3 group-hover/btn:translate-y-0.5 transition-transform"></lucide-icon>
                                </button>
                            </div>
                        </td>
                    </tr>
                    <tr *ngIf="pacientes().length === 0">
                        <td colspan="6" class="px-6 py-16 text-center opacity-40">
                            <lucide-icon [name]="icons.Shield" class="w-8 h-8 text-slate-500 mx-auto mb-4"></lucide-icon>
                            <p class="text-[9px] font-black uppercase tracking-[0.3em] text-slate-500">No hay registros bajo este filtro</p>
                        </td>
                    </tr>
                </tbody>
            </table>
        </div>
    </div>

    <!-- Modal Compromiso de Pago (Completamente Responsive) -->
    <div *ngIf="showModal()" class="fixed inset-0 z-[200] flex items-center justify-center p-2 sm:p-4 md:p-6 bg-black/85 backdrop-blur-md">
        <!-- Backdrop clickeable -->
        <div (keydown.enter)="showModal.set(false)" tabindex="0" role="button" aria-label="Cerrar modal"
             class="absolute inset-0 bg-transparent"
             (click)="showModal.set(false)"></div>

        <div class="bg-surface-card border border-white/10 rounded-2xl sm:rounded-3xl md:rounded-[2.5rem] w-full max-w-2xl max-h-[92vh] sm:max-h-[90vh] shadow-2xl relative overflow-hidden animate-scale-in flex flex-col z-10">
            <!-- Glow Decorativo -->
            <div class="absolute -top-24 -right-24 w-48 h-48 bg-indigo-500/10 rounded-full blur-[80px] pointer-events-none"></div>

            <!-- Header Modal Fijo -->
            <div class="p-4 sm:p-6 border-b border-white/5 relative bg-white/[0.02] flex items-center justify-between shrink-0">
                <div class="flex items-center gap-3 min-w-0 pr-2">
                    <div class="h-10 w-10 sm:h-12 sm:w-12 rounded-xl bg-indigo-500/10 border border-indigo-500/20 flex items-center justify-center text-indigo-400 shrink-0">
                        <lucide-icon [name]="icons.Shield" class="w-5 h-5 sm:w-6 sm:h-6"></lucide-icon>
                    </div>
                    <div class="min-w-0">
                        <h2 class="text-base sm:text-xl font-black text-white uppercase tracking-tight leading-tight truncate">
                            {{ isGarantia() ? 'Emitir Garantía de Pago' : 'Generar Compromiso de Pago' }}
                        </h2>
                        <p class="text-[8px] sm:text-[9px] font-black text-indigo-400/80 uppercase tracking-widest mt-0.5 truncate">
                            {{ compromisoData.nombreResponsable ? (compromisoData.nombreResponsable + ' • ' + (compromisoData.cedulaResponsable || 'S/C')) : 'Documentación Legal y Financiera' }}
                        </p>
                    </div>
                </div>
                <button (click)="showModal.set(false)" 
                    aria-label="Cerrar ventana"
                    class="h-9 w-9 sm:h-10 sm:w-10 flex items-center justify-center rounded-xl bg-white/5 hover:bg-rose-500/20 text-slate-400 hover:text-rose-400 transition-all active:scale-90 shrink-0">
                    <lucide-icon [name]="icons.X" class="w-5 h-5"></lucide-icon>
                </button>
            </div>
            
            <!-- Cuerpo Scrollable -->
            <div class="flex-1 overflow-y-auto p-4 sm:p-6 custom-scrollbar space-y-4 min-h-0">
                <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 sm:gap-4">
                    <div class="space-y-1.5">
                        <label class="text-[8px] sm:text-[9px] font-black text-slate-500 uppercase tracking-widest ml-1">Nombre del Responsable / Garante</label>
                        <input aria-label="NombreResponsable" type="text" [(ngModel)]="compromisoData.nombreResponsable" class="w-full bg-black/40 border border-white/5 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    <div class="space-y-1.5">
                        <label class="text-[8px] sm:text-[9px] font-black text-slate-500 uppercase tracking-widest ml-1">Cédula del Responsable</label>
                        <input aria-label="CedulaResponsable" type="text" [(ngModel)]="compromisoData.cedulaResponsable" class="w-full bg-black/40 border border-white/5 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    <div class="space-y-1.5">
                        <label class="text-[8px] sm:text-[9px] font-black text-slate-500 uppercase tracking-widest ml-1">Relación con Paciente</label>
                        <input aria-label="RelacionResponsable" type="text" [(ngModel)]="compromisoData.relacionResponsable" placeholder="Ej: Padre" class="w-full bg-black/40 border border-white/5 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    <div class="space-y-1.5">
                        <label class="text-[8px] sm:text-[9px] font-black text-slate-500 uppercase tracking-widest ml-1">Teléfono Responsable</label>
                        <input aria-label="TelefonoResponsable" type="text" [(ngModel)]="compromisoData.telefonoResponsable" class="w-full bg-black/40 border border-white/5 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    <div class="space-y-1.5 col-span-1 sm:col-span-2">
                        <label class="text-[8px] sm:text-[9px] font-black text-slate-500 uppercase tracking-widest ml-1">Dirección Responsable</label>
                        <input aria-label="DireccionResponsable" type="text" [(ngModel)]="compromisoData.direccionResponsable" class="w-full bg-black/40 border border-white/5 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    
                    <!-- Datos del Fiador (Opcional) -->
                    <div class="col-span-1 sm:col-span-2 pt-3 pb-1 border-t border-white/5">
                        <h3 class="text-xs font-black text-indigo-400 uppercase tracking-widest flex items-center gap-2">
                            <span class="w-1.5 h-1.5 rounded-full bg-indigo-500"></span>
                            Fiador / Garante Personal (Opcional)
                        </h3>
                    </div>
                    <div class="space-y-1.5">
                        <label class="text-[8px] sm:text-[9px] font-black text-slate-500 uppercase tracking-widest ml-1">Nombre del Fiador</label>
                        <input aria-label="NombreFiador" type="text" [(ngModel)]="compromisoData.nombreFiador" placeholder="Ej: Juan Pérez" class="w-full bg-black/40 border border-white/5 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    <div class="space-y-1.5">
                        <label class="text-[8px] sm:text-[9px] font-black text-slate-500 uppercase tracking-widest ml-1">Cédula del Fiador</label>
                        <input aria-label="CedulaFiador" type="text" [(ngModel)]="compromisoData.cedulaFiador" placeholder="Ej: V-12345678" class="w-full bg-black/40 border border-white/5 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    <div class="space-y-1.5">
                        <label class="text-[8px] sm:text-[9px] font-black text-slate-500 uppercase tracking-widest ml-1">Teléfono del Fiador</label>
                        <input aria-label="TelefonoFiador" type="text" [(ngModel)]="compromisoData.telefonoFiador" placeholder="Ej: 0414-1234567" class="w-full bg-black/40 border border-white/5 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    <div class="space-y-1.5">
                        <label class="text-[8px] sm:text-[9px] font-black text-slate-500 uppercase tracking-widest ml-1">Dirección del Fiador</label>
                        <input aria-label="DireccionFiador" type="text" [(ngModel)]="compromisoData.direccionFiador" placeholder="Ej: Urb. Centro, Calle 5" class="w-full bg-black/40 border border-white/5 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    <div class="space-y-1.5">
                        <label class="text-[8px] sm:text-[9px] font-black text-indigo-400 uppercase tracking-widest ml-1">Valor de la Garantía ($)</label>
                        <input aria-label="MontoGarantia" type="number" [(ngModel)]="compromisoData.montoGarantia" placeholder="Ej: 500" class="w-full bg-indigo-500/5 border border-indigo-500/20 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    <div class="space-y-1.5">
                        <label class="text-[8px] sm:text-[9px] font-black text-indigo-400 uppercase tracking-widest ml-1">Descripción del Bien en Garantía</label>
                        <input aria-label="DescripcionGarantia" type="text" [(ngModel)]="compromisoData.descripcionGarantia" placeholder="Ej: Motocicleta marca Suzuki" class="w-full bg-indigo-500/5 border border-indigo-500/20 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    <div class="space-y-1.5">
                        <label class="text-[8px] sm:text-[9px] font-black text-slate-500 uppercase tracking-widest ml-1">Días para Liquidar</label>
                        <input aria-label="DiasLiquidar" type="number" min="1" [(ngModel)]="compromisoData.diasLiquidar" class="w-full bg-black/40 border border-white/5 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    <div class="space-y-1.5">
                        <label class="text-[8px] sm:text-[9px] font-black text-slate-500 uppercase tracking-widest ml-1">Cuotas</label>
                        <input aria-label="Cuotas" type="number" min="1" [(ngModel)]="compromisoData.cuotas" class="w-full bg-black/40 border border-white/5 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-indigo-500 transition-all">
                    </div>
                    <div class="space-y-1.5 col-span-1 sm:col-span-2">
                        <label class="text-[8px] sm:text-[9px] font-black text-amber-400 uppercase tracking-widest ml-1">Comentarios / Condiciones del Compromiso</label>
                        <textarea aria-label="InformacionAdicional" [(ngModel)]="compromisoData.informacionAdicional" rows="2" placeholder="Ej: Pago solo en divisas, 50% divisas y 50% Bs., acuerdo especial..." class="w-full bg-black/40 border border-amber-500/20 p-3 sm:p-3.5 rounded-xl text-white font-bold text-xs outline-none focus:border-amber-400 transition-all resize-none"></textarea>
                    </div>
                </div>
            </div>

            <!-- Footer Fijo de Acciones -->
            <div class="p-3 sm:p-5 border-t border-white/5 bg-slate-950/80 backdrop-blur-md shrink-0 flex flex-col-reverse sm:flex-row justify-end items-stretch sm:items-center gap-2.5 sm:gap-4">
                <button (click)="showModal.set(false)" 
                    class="w-full sm:w-auto px-4 py-2.5 sm:px-6 sm:py-3.5 rounded-xl border border-white/10 text-slate-300 hover:text-white font-black text-[10px] uppercase tracking-widest hover:bg-white/5 transition-all text-center">
                    Cancelar
                </button>
                <button (click)="generarPdf()" 
                    [class]="isGarantia() ? 'bg-indigo-600 hover:bg-indigo-500 shadow-indigo-500/20' : 'bg-emerald-600 hover:bg-emerald-500 shadow-emerald-500/20'" 
                    class="w-full sm:w-auto px-4 py-2.5 sm:px-6 sm:py-3.5 rounded-xl text-white font-black text-[10px] uppercase tracking-widest transition-all flex items-center justify-center shadow-lg active:scale-95 text-center" 
                    [disabled]="isGenerating()">
                    <lucide-icon [name]="icons.Download" class="w-4 h-4 mr-2 shrink-0"></lucide-icon> 
                    <span class="truncate">{{ isGenerating() ? 'Generando...' : (isGarantia() ? 'Descargar Garantía' : 'Descargar Compromiso') }}</span>
                </button>
            </div>
        </div>
    </div>
</div>
  `
})
export class SegurosDashboardComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly apiUrl = `${environment.apiUrl}/api/Seguros`;

  public icons = { Shield, Download, Calendar, Search, RefreshCcw, ChevronRight, Check, AlertTriangle, X };

  public isLoading = signal(false);
  public pacientes = signal<any[]>([]);
  public fechaDesde = signal<string>(new Date().toISOString().split('T')[0]);
  public fechaHasta = signal<string>(new Date().toISOString().split('T')[0]);
  public nombreFiltro = signal<string>('');
  public estadoFiltro = signal<string>('Todos'); // Todos, CuentasPorCobrar, Pagada
  
  public showModal = signal(false);
  public isGarantia = signal(false);
  public isGenerating = signal(false);
  public errorMessage = signal<string | null>(null);
  public compromisoData: any = {};

  // Mass selection signal
  public selectedPacientes = signal<any[]>([]);

  ngOnInit() {
    this.loadPacientes();
  }

  loadPacientes() {
    this.isLoading.set(true);
    let url = `${this.apiUrl}/ingresados?desde=${this.fechaDesde()}&hasta=${this.fechaHasta()}`;
    
    if (this.nombreFiltro()) {
      url += `&nombre=${this.nombreFiltro()}`;
    }
    
    if (this.estadoFiltro()) {
      url += `&estado=${this.estadoFiltro()}`;
    }

    this.http.get<any[]>(url).subscribe({
      next: (data) => {
        this.pacientes.set(data);
        this.isLoading.set(false);
        this.clearSelection();
      },
      error: () => {
        this.isLoading.set(false);
        this.clearSelection();
      }
    });
  }

  public toggleSelect(paciente: any): void {
    this.selectedPacientes.update(list => {
      const index = list.findIndex(p => p.id === paciente.id);
      if (index > -1) {
        return list.filter((_, i) => i !== index);
      } else {
        return [...list, paciente];
      }
    });
  }

  public isSelected(paciente: any): boolean {
    return this.selectedPacientes().some(p => p.id === paciente.id);
  }

  public clearSelection(): void {
    this.selectedPacientes.set([]);
  }

  public getSelectedTotal(): number {
    return this.selectedPacientes().reduce((sum, p) => sum + (p.montoTotalBase || 0), 0);
  }

  openCompromiso(paciente: any, garantia: boolean = false) {
    const dias = paciente.diasLiquidar && paciente.diasLiquidar > 0 ? paciente.diasLiquidar : 21;
    const cuotas = paciente.cuotas && paciente.cuotas > 0 ? paciente.cuotas : 1;
    const today = paciente.fechaCompromiso ? new Date(paciente.fechaCompromiso) : new Date();
    const futureDate = new Date(today);
    futureDate.setDate(futureDate.getDate() + dias);

    this.errorMessage.set(null);
    this.isGarantia.set(garantia);
    this.compromisoData = {
      cuentaPorCobrarId: paciente.id,
      nombreResponsable: paciente.pacienteNombre,
      relacionResponsable: 'Titular',
      cedulaResponsable: paciente.pacienteCedula,
      direccionResponsable: 'No especificada',
      telefonoResponsable: formatTelefonoVenezolano(paciente.codigoCelular, paciente.telefonoContact || paciente.celular || paciente.telefono),
      conceptos: paciente.conceptos || 'Servicios Médicos Hospitalarios',
      nombrePaciente: paciente.pacienteNombre,
      edadPaciente: 0,
      cedulaPaciente: paciente.pacienteCedula,
      telefonoPaciente: formatTelefonoVenezolano(paciente.codigoCelular, paciente.telefonoContact || paciente.celular || paciente.telefono),
      montoTotal: paciente.montoTotalBase,
      montoAbonado: Number(paciente.montoPagadoBase || 0),
      saldoPendiente: Math.max(0, Number(paciente.saldoPendienteBase ?? (paciente.montoTotalBase - (paciente.montoPagadoBase || 0)))),
      esPagoCompletado: Math.max(0, Number(paciente.saldoPendienteBase ?? (paciente.montoTotalBase - (paciente.montoPagadoBase || 0)))) <= 0.005,
      montoGarantia: 0,
      descripcionGarantia: '',
      diasLiquidar: dias,
      cuotas: cuotas,
      informacionAdicional: paciente.informacionAdicional || '',
      fechaCompromiso: today.toISOString().split('T')[0],
      fechaVencimiento: futureDate.toISOString().split('T')[0],
      nombreFiador: '',
      cedulaFiador: '',
      telefonoFiador: '',
      direccionFiador: ''
    };
    this.showModal.set(true);
  }

  public emitirCompromisoSeleccionados(garantia: boolean = false): void {
    const selected = this.selectedPacientes();
    if (selected.length === 0) return;

    // Validar que todos pertenezcan al mismo paciente
    const patientIds = new Set(selected.map(p => p.pacienteId));
    if (patientIds.size > 1) {
      this.errorMessage.set("Todos los servicios seleccionados deben pertenecer al mismo paciente para poder emitir un solo compromiso de pago.");
      return;
    }

    this.errorMessage.set(null);
    const first = selected[0];
    const totalMonto = selected.reduce((sum, p) => sum + (p.montoTotalBase || 0), 0);
    const montoAbonado = selected.reduce((sum, p) => sum + (p.montoPagadoBase || 0), 0);
    const saldoPendiente = Math.max(0, Number((totalMonto - montoAbonado).toFixed(2)));
    const allConceptos = selected.map(p => p.conceptos).filter(Boolean);
    const uniqueConceptos = Array.from(new Set(allConceptos.flatMap(c => c.split(',').map((s: string) => s.trim())))).join(', ');
    const dias = first.diasLiquidar && first.diasLiquidar > 0 ? first.diasLiquidar : 21;
    const cuotas = first.cuotas && first.cuotas > 0 ? first.cuotas : 1;

    const today = new Date();
    const futureDate = new Date();
    futureDate.setDate(futureDate.getDate() + dias);

    this.isGarantia.set(garantia);
    this.compromisoData = {
      cuentaPorCobrarId: first.id, // Fallback principal
      cuentasPorCobrarIds: selected.map(p => p.id), // Lista de todos los IDs
      nombreResponsable: first.pacienteNombre,
      relacionResponsable: 'Titular',
      cedulaResponsable: first.pacienteCedula,
      direccionResponsable: 'No especificada',
      telefonoResponsable: formatTelefonoVenezolano(first.codigoCelular, first.telefonoContact || first.celular || first.telefono),
      conceptos: uniqueConceptos || 'Servicios Médicos Hospitalarios',
      nombrePaciente: first.pacienteNombre,
      edadPaciente: 0,
      cedulaPaciente: first.pacienteCedula,
      telefonoPaciente: formatTelefonoVenezolano(first.codigoCelular, first.telefonoContact || first.celular || first.telefono),
      montoTotal: totalMonto,
      montoAbonado,
      saldoPendiente,
      esPagoCompletado: totalMonto > 0 && saldoPendiente <= 0.005,
      montoGarantia: 0,
      descripcionGarantia: '',
      diasLiquidar: dias,
      cuotas: cuotas,
      informacionAdicional: first.informacionAdicional || '',
      fechaCompromiso: today.toISOString().split('T')[0],
      fechaVencimiento: futureDate.toISOString().split('T')[0],
      nombreFiador: '',
      cedulaFiador: '',
      telefonoFiador: '',
      direccionFiador: ''
    };
    this.showModal.set(true);
  }

  generarPdf() {
    this.errorMessage.set(null);
    this.isGenerating.set(true);
    
    // Update future date based on diasLiquidar
    const dias = Math.max(1, Number(this.compromisoData.diasLiquidar) || 21);
    this.compromisoData.diasLiquidar = dias;
    this.compromisoData.cuotas = Math.max(1, Number(this.compromisoData.cuotas) || 1);
    const futureDate = new Date(this.compromisoData.fechaCompromiso);
    futureDate.setDate(futureDate.getDate() + dias);
    this.compromisoData.fechaVencimiento = futureDate.toISOString().split('T')[0];

    const endpoint = this.isGarantia() ? 'garantia-pago' : 'compromiso-pago';

    this.http.post(`${this.apiUrl}/${endpoint}`, this.compromisoData, { responseType: 'blob' }).subscribe({
      next: (blob) => {
        const url = window.URL.createObjectURL(blob);
        window.open(url, '_blank');
        this.isGenerating.set(false);
        this.showModal.set(false);
        this.clearSelection();
        this.loadPacientes(); // Refresh list to update status if needed
      },
      error: () => {
        this.errorMessage.set('Error al generar el documento PDF.');
        this.isGenerating.set(false);
      }
    });
  }
}
