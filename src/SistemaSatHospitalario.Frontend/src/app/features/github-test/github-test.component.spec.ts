import { HttpClientTestingModule, HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { GithubTestComponent } from './github-test.component';

const GITHUB_COMMITS_URL = 'https://api.github.com/repos/IngJoseBracamonte/Sistema2020Excelencia/commits';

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

  it('muestra el PR integrado más reciente y el build servido por esta instancia', () => {
    httpMock.expectOne(request => request.url.startsWith('/version.json')).flush({
      version: '4.0.0',
      buildId: '4.0.0-pr166-abcdef012345',
      commitSha: 'abcdef0123456789abcdef0123456789abcdef01',
      branch: 'main',
      builtAt: '2026-12-28T17:44:32.000Z'
    });

    httpMock.expectOne(request => request.url === GITHUB_COMMITS_URL).flush([
      {
        sha: '1234567890abcdef',
        commit: {
          message: 'Merge pull request #166 from IngJoseBracamonte/feature/example\n\nfeat(example): Filtro de stock diferente de cero',
          committer: { date: '2026-12-28T17:44:32Z' }
        }
      },
      {
        sha: 'abcdef1234567890',
        commit: { message: 'docs: update changelog' }
      }
    ]);

    fixture.detectChanges();

    expect(fixture.componentInstance.latestMergedPr()?.number).toBe(166);
    expect(fixture.componentInstance.buildManifest()?.branch).toBe('main');
    expect(fixture.nativeElement.textContent).toContain('PR #166');
    expect(fixture.nativeElement.textContent).toContain('feat(example): Filtro de stock diferente de cero');
    expect(fixture.nativeElement.textContent).toContain('abcdef012345');
  });

  it('refleja fallos parciales sin afirmar que todas las fuentes están sincronizadas', () => {
    httpMock.expectOne(request => request.url.startsWith('/version.json')).flush({
      version: '4.0.0',
      branch: 'feature/test',
      buildId: '4.0.0-test'
    });

    httpMock.expectOne(request => request.url === GITHUB_COMMITS_URL).flush(
      { message: 'API rate limit exceeded' },
      { status: 403, statusText: 'Forbidden' }
    );

    fixture.detectChanges();

    expect(fixture.componentInstance.status()).toBe('partial');
    expect(fixture.nativeElement.textContent).toContain('Actualización parcial');
  });
});
