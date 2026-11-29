import { BUILD_INFO } from './build-info';

export const environment = {
  production: false,
  apiUrl: '',
  systemVersion: BUILD_INFO.fullVersion,
  baseSystemVersion: BUILD_INFO.version,
  lastPr: BUILD_INFO.lastPr,
  lastPrTitle: BUILD_INFO.lastPrTitle
};