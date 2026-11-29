import { BUILD_INFO } from './build-info';

export const environment = {
  production: true,
  // Para Render, esta será la URL base del servicio.
  // Reemplazar "sat-hospitalario-api" por el nombre real de la aplicación en Render si es diferente.
  apiUrl: 'https://sat-hospitalario-api.onrender.com',
  systemVersion: BUILD_INFO.fullVersion,
  baseSystemVersion: BUILD_INFO.version,
  lastPr: BUILD_INFO.lastPr,
  lastPrTitle: BUILD_INFO.lastPrTitle
};
