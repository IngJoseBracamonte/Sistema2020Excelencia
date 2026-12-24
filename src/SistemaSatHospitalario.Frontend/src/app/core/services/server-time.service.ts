import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { catchError, map, Observable, of } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface ServerTimeResponse {
  date: string;
  dateTime: string;
  timeZoneId: string;
  utcOffset: string;
}

/** Formats a date using local calendar fields without converting it to UTC. */
export function toLocalDateInputValue(value: Date = new Date()): string {
  const year = value.getFullYear();
  const month = String(value.getMonth() + 1).padStart(2, '0');
  const day = String(value.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
}

@Injectable({ providedIn: 'root' })
export class ServerTimeService {
  private readonly http = inject(HttpClient);
  private readonly endpoint = `${environment.apiUrl}/api/system/server-time`;

  /**
   * Gets the operational calendar date from the API. If the API is unavailable,
   * falls back to the browser's local calendar fields (never toISOString/UTC).
   */
  getServerDate(): Observable<string> {
    return this.http.get<ServerTimeResponse>(this.endpoint).pipe(
      map(response => {
        const date = response?.date?.trim();
        return date && /^\d{4}-\d{2}-\d{2}$/.test(date)
          ? date
          : toLocalDateInputValue();
      }),
      catchError(() => of(toLocalDateInputValue()))
    );
  }
}
