import { BUILD_INFO } from './build-info';

export const environment = {
  production: false,
  apiUrl: 'http://localhost:5000',
  systemVersion: BUILD_INFO.fullVersion,
  baseSystemVersion: BUILD_INFO.version,
  lastPr: BUILD_INFO.lastPr,
  lastPrTitle: BUILD_INFO.lastPrTitle
};
