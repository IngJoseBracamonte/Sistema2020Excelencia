/**
 * Utilidad universal para descarga y apertura de archivos blob / PDF / Excel.
 * Reutilizada en Cajas, Dashboard, Facturación, Expediente y Receivables.
 */

export function triggerFileDownload(blob: Blob, filename: string): void {
  const url = window.URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  a.click();
  window.URL.revokeObjectURL(url);
}

export function openBlobInNewTab(blob: Blob): void {
  const url = window.URL.createObjectURL(blob);
  window.open(url, '_blank');
}
