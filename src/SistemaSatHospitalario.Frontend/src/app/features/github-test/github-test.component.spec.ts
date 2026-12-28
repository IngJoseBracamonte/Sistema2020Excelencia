import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { GithubTestComponent } from './github-test.component';

describe('GithubTestComponent', () => {
  let fixture: ComponentFixture<GithubTestComponent>;
  let httpMock: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [GithubTestComponent, HttpClientTestingModule]
    }).compileComponents();

    httpMock = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(GithubTestComponent);
    fixture.detectChanges();
  });

  afterEach(() => {
    fixture.destroy();
    httpMock.verify();
  });

  it('muestra el PR más reciente integrado en main y el commit desplegado', () => {
    const buildRequest = httpMock.expectOne(request => request.url === '/version.json');
    buildRequest.flush({
      version: '4.0.0',
      buildId: '4.0.0-pr166-abcdef012345',
      commitSha: 'abcdef0123456789abcdef0123456789abcdef01',
      branch: 'main',
      builtAt: '2026-12-28T17:44:32.000Z'
    });

    const pullRequestRequest = httpMock.expectOne(request =>
      request.url.startsWith('https://api.github.com/repos/IngJoseBracamonte/Sistema2020Excelencia/pulls')
    );
    pullRequestRequest.flush([
      {
        number: 165,
        title: 'PR anterior',
        html_url: 'https://github.com/IngJoseBracamonte/Sistema2020Excelencia/pull/165',
        merged_at: '2026-12-26T23:00:00Z',
        base: { ref: 'main' }
      },
      {
        number: 166,
        title: 'Filtro de stock diferente de cero',
        html_url: 'https://github.com/IngJoseBracamonte/Sistema2020Excelencia/pull/166',
        merged_at: '2026-12-28T17:44:33Z',
        base: { ref: 'main' }
      },
      {
        number: 167,
        title: 'PR todavía abierto',
        html_url: 'https://github.com/IngJoseBracamonte/Sistema2020Excelencia/pull/167',
        merged_at: null,
        base: { ref: 'main' }
      }
    ]);

    fixture.detectChanges();

    expect(fixture.componentInstance.latestMergedPr()?.number).toBe(166);
    expect(fixture.componentInstance.buildManifest()?.branch).toBe('main');
    expect(fixture.nativeElement.textContent).toContain('PR #166');
    expect(fixture.nativeElement.textContent).toContain('Filtro de stock diferente de cero');
    expect(fixture.nativeElement.textContent).toContain('abcdef012345');
    expect(fixture.nativeElement.textContent).not.toContain('PR #167');
  });

  it('permite que la pantalla refleje fallos parciales sin afirmar que todo está sincronizado', () => {
    httpMock.expectOne(request => request.url === '/version.json').flush({
      version: '4.0.0',
      branch: 'feature/test',
      buildId: '4.0.0-test'
    });

    httpMock.expectOne(request =>
      request.url.startsWith('https://api.github.com/repos/IngJoseBracamonte/Sistema2020Excelencia/pulls')
    ).flush({ message: 'API rate limit exceeded' }, { status: 403, statusText: 'Forbidden' });

    fixture.detectChanges();

    expect(fixture.componentInstance.status()).toBe('partial');
    expect(fixture.nativeElement.textContent).toContain('Actualización parcial');
  });
});
