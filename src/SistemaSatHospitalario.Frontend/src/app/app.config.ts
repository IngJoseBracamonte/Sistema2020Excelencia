import { ApplicationConfig, provideZoneChangeDetection, isDevMode, ErrorHandler, importProvidersFrom, LOCALE_ID } from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { registerLocaleData } from '@angular/common';
import localeEs from '@angular/common/locales/es';
import localeEsVe from '@angular/common/locales/es-VE';

import { routes } from './app.routes';
import { provideServiceWorker } from '@angular/service-worker';
import { jwtInterceptor } from './core/interceptors/jwt.interceptor';
import { idempotencyInterceptor } from './core/interceptors/idempotency.interceptor';
import { loggingInterceptor } from './core/interceptors/logging.interceptor';
import { TelemetryService } from './core/services/telemetry.service';
import { GlobalErrorHandler } from './core/errors/global-error-handler';
import { 
  LucideAngularModule, 
  Stethoscope, Activity, DollarSign, Star, Plus, User, Search, Package, Calendar, SearchX,
  LayoutDashboard, Files, Box, ClipboardList, Settings, Users, LogOut, FileText, Bookmark, ChevronDown, ChevronRight, ShieldCheck, BarChart3, Github,
  Edit3, Trash2, Check, X, RefreshCcw, RefreshCw, Save, FlaskConical, Zap,
  Repeat, DoorOpen, BadgeDollarSign, Bed, CheckCircle2, AlertCircle, Clock, ArrowRight, History, Truck, ArrowLeftRight, Layers, Shield, Filter, Eye, Syringe, AlertTriangle, RotateCcw,
  CalendarDays, CalendarX, CalendarClock, CheckCheck, CheckSquare, HeartPulse, Play, Undo2, UserPlus, Crown, ClipboardCheck, Boxes, LayoutList,
  PlusCircle, CirclePlus, Key, ShieldAlert,
  ArrowRightLeft, ListPlus, CalendarCheck, CircleX, XCircle, Loader2, LoaderCircle, Loader,
  Printer, FileSpreadsheet, Download
} from 'lucide-angular';

registerLocaleData(localeEs);
registerLocaleData(localeEsVe);

export const appConfig: ApplicationConfig = {
  providers: [
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideRouter(routes),
    provideHttpClient(withInterceptors([jwtInterceptor, idempotencyInterceptor, loggingInterceptor])),
    provideServiceWorker('ngsw-worker.js', {
      enabled: !isDevMode(),
      registrationStrategy: 'registerWhenStable:30000'
    }),
    TelemetryService,
    { provide: ErrorHandler, useClass: GlobalErrorHandler },
    { provide: LOCALE_ID, useValue: 'es-VE' },
    importProvidersFrom(LucideAngularModule.pick({
      Stethoscope, Activity, DollarSign, Star, Plus, User, Search, Package, Calendar, SearchX,
      LayoutDashboard, Files, Box, ClipboardList, Settings, Users, LogOut, FileText, Bookmark, ChevronDown, ChevronRight, ShieldCheck, BarChart3, Github,
      Edit3, Trash2, Check, X, RefreshCcw, RefreshCw, Save, FlaskConical, Zap,
      Repeat, DoorOpen, BadgeDollarSign, Bed, CheckCircle2, AlertCircle, Clock, ArrowRight, History, Truck, ArrowLeftRight, Layers, Shield, Filter, Eye, Syringe, AlertTriangle, RotateCcw,
      CalendarDays, CalendarX, CalendarClock, CheckCheck, CheckSquare, HeartPulse, Play, Undo2, UserPlus, Crown, ClipboardCheck, Boxes, LayoutList,
      PlusCircle, CirclePlus, Key, ShieldAlert,
      ArrowRightLeft, ListPlus, CalendarCheck, CircleX, XCircle, Loader2, LoaderCircle, Loader,
      Printer, FileSpreadsheet, Download
    }))
  ]
};
