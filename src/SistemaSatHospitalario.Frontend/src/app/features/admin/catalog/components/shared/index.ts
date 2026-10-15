import { CatalogHonorariosSectionComponent } from './catalog-honorarios-section.component';
import { CatalogBomSectionComponent } from './catalog-bom-section.component';
import { CatalogSugerenciasSidebarComponent } from './catalog-sugerencias-sidebar.component';

export * from './catalog-honorarios-section.component';
export * from './catalog-bom-section.component';
export * from './catalog-sugerencias-sidebar.component';

export const CATALOG_SHARED_SECTIONS = [
  CatalogHonorariosSectionComponent,
  CatalogBomSectionComponent,
  CatalogSugerenciasSidebarComponent
] as const;
