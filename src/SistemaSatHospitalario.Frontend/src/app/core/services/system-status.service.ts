import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { HttpBackend, HttpClient } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { EMPTY, Observable, catchError, concat, exhaustMap, finalize, forkJoin, interval, of, tap, timeout } from 'rxjs';

const GITHUB_COMMITS_URL = 'https://api.github.com/repos/IngJoseBracamonte/Sistema2020Excelencia/commits';
const REFRESH_INTERVAL_MS = 5 * 60 * 1000;

export interface BuildManifest {
  version: string;
  buildId?: string;
  commitSha?: string;
  branch?: string;
  builtAt?: string;
}

export interface GitHubCommitResponse {
  sha?: string;
  commit?: {
    message?: string;
    committer?: { date?: string };
    author?: { date?: string };
  };
}

export interface LatestMergedPullRequest {
  number: number;
  title: string;
  url: string;
  commitSha: string;
  commitDate: string | null;
}

interface StatusSnapshot {
  build: BuildManifest | null;
  commits: GitHubCommitResponse[] | null;
}

/** Identifica el PR asociado al commit de integración más reciente de main. */
export function parsePullRequestFromCommit(commit: GitHubCommitResponse): LatestMergedPullRequest | null {
  const message = String(commit.commit?.message ?? '').trim();
  if (!message) {
    return null;
  }

  const [subject = '', ...bodyLines] = message.split(/\r?\n/);
  const normalizedSubject = subject.trim();
  const mergeMatch = /^Merge pull request #(\d+)\b/i.exec(normalizedSubject);

  let number: number;
  let title: string;

  if (mergeMatch) {
    number = Number(mergeMatch[1]);
    title = bodyLines.map(line => line.trim()).find(Boolean) || normalizedSubject;
  } else {
    const squashMatch = /\(#(\d+)\)\s*$/.exec(normalizedSubject);
    if (!squashMatch) {
      return null;
    }

    number = Number(squashMatch[1]);
    title = normalizedSubject.slice(0, squashMatch.index).trim();
  }

  if (!Number.isSafeInteger(number) || number <= 0) {
    return null;
  }

  return {
    number,
    title: title || `Pull Request #${number}`,
    url: `https://github.com/IngJoseBracamonte/Sistema2020Excelencia/pull/${number}`,
    commitSha: String(commit.sha ?? '').slice(0, 12),
    commitDate: commit.commit?.committer?.date ?? commit.commit?.author?.date ?? null
  };
}

@Injectable({ providedIn: 'root' })
export class SystemStatusService {
  // Usa HttpBackend para consultar recursos públicos sin propagar el JWT del hospital a GitHub.
  private readonly http = new HttpClient(inject(HttpBackend));
  private readonly destroyRef = inject(DestroyRef);
  private requestInFlight = false;

  private readonly buildManifestState = signal<BuildManifest | null>(null);
  private readonly latestPullRequestState = signal<LatestMergedPullRequest | null>(null);
  private readonly statusState = signal<'loading' | 'updated' | 'partial' | 'error'>('loading');
  private readonly lastCheckedAtState = signal<Date | null>(null);
  private readonly refreshingState = signal(false);
  private readonly errorState = signal<string | null>(null);

  readonly buildManifest = this.buildManifestState.asReadonly();
  readonly latestPullRequest = this.latestPullRequestState.asReadonly();
  readonly status = this.statusState.asReadonly();
  readonly lastCheckedAt = this.lastCheckedAtState.asReadonly();
  readonly isRefreshing = this.refreshingState.asReadonly();
  readonly isLoading = this.refreshingState.asReadonly();
  readonly refreshError = this.errorState.asReadonly();

  constructor() {
    concat(of(0), interval(REFRESH_INTERVAL_MS))
      .pipe(
        exhaustMap(() => this.requestStatus()),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe();
  }

  refreshNow(): void {
    if (this.requestInFlight) {
      return;
    }

    this.requestStatus()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe();
  }

  private requestStatus(): Observable<StatusSnapshot | null> {
    if (this.requestInFlight) {
      return EMPTY;
    }

    this.requestInFlight = true;
    this.refreshingState.set(true);

    const buildRequest = this.http.get<BuildManifest>('/version.json?_=' + Date.now(), {
      headers: { 'Cache-Control': 'no-cache', Pragma: 'no-cache' }
    }).pipe(
      timeout({ first: 15000 }),
      catchError(() => of(null))
    );

    const commitsRequest = this.http.get<GitHubCommitResponse[]>(GITHUB_COMMITS_URL, {
      params: { sha: 'main', per_page: '100' },
      headers: { Accept: 'application/vnd.github+json' }
    }).pipe(
      timeout({ first: 15000 }),
      catchError(() => of(null))
    );

    return forkJoin({ build: buildRequest, commits: commitsRequest }).pipe(
      tap(snapshot => this.applySnapshot(snapshot)),
      finalize(() => {
        this.requestInFlight = false;
        this.refreshingState.set(false);
      })
    );
  }

  private applySnapshot(snapshot: StatusSnapshot): void {
    if (snapshot.build) {
      this.buildManifestState.set(snapshot.build);
    }

    if (snapshot.commits) {
      const latest = snapshot.commits
        .map(commit => parsePullRequestFromCommit(commit))
        .find((pullRequest): pullRequest is LatestMergedPullRequest => pullRequest !== null) ?? null;
      this.latestPullRequestState.set(latest);
    }

    const hasBuild = snapshot.build !== null;
    const hasGitHub = snapshot.commits !== null;
    this.statusState.set(
      hasBuild && hasGitHub ? 'updated' : hasBuild || hasGitHub ? 'partial' : 'error'
    );
    this.errorState.set(
      hasBuild && hasGitHub ? null : 'No se pudo consultar una o más fuentes. Se conserva el último dato recibido, si existe.'
    );
    this.lastCheckedAtState.set(new Date());
  }
}
