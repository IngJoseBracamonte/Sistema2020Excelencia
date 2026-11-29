import { BUILD_INFO } from './build-info';

export const environment = {
  production: true,
  // En Docker, Nginx redirige automáticamente /api al contenedor de la API
  apiUrl: '',
  systemVersion: BUILD_INFO.fullVersion,
  baseSystemVersion: BUILD_INFO.version,
  lastPr: BUILD_INFO.lastPr,
  lastPrTitle: BUILD_INFO.lastPrTitle
};
