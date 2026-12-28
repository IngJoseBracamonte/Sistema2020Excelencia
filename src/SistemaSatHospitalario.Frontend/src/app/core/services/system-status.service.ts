import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { HttpBackend, HttpClient } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Observable, catchError, finalize, map, of, switchMap, tap, timeout, timer } from 'rxjs';

const GITHUB_COMMITS_URL = 'https://api.github.com/repos/IngJoseBracamonte/Sistema2020Excelencia/commits';
const REFRESH_INTERVAL_MS = 10 * 60 * 1000;

export interface GitHubCommitResponse {
  sha?: string;
  html_url?: string;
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

/**
 * Extracts the PR represented by a GitHub merge or squash commit.
 * The caller passes commits from the main branch, newest first.
 */
export function parsePullRequestFromCommit(commit: GitHubCommitResponse): LatestMergedPullRequest | null {
  const message = String(commit.commit?.message ?? '').trim();
  if (!message) {
    return null;
  }

  const [subject = '', ...bodyLines] = message.split(/\r?\n/);
  const mergeMatch = /^Merge pull request #(\d+)\b/i.exec(subject.trim());

  let number: number;
  let title: string;

  if (mergeMatch) {
    number = Number(mergeMatch[1]);
    title = bodyLines.map(line => line.trim()).find(Boolean) || subject.trim();
  } else {
    const squashMatch = /\(#(\d+)\)\s*$/.exec(subject.trim());
    if (!squashMatch) {
      return null;
    }

    number = Number(squashMatch[1]);
    title = subject.trim().slice(0, squashMatch.index).trim();
  }

  if (!Number.isFinite(number) || number <= 0) {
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
  // GitHub es un endpoint público externo: se omiten los interceptores del hospital para no enviar JWTs.
  private readonly http = new HttpClient(inject(HttpBackend));
  private readonly destroyRef = inject(DestroyRef);

  private readonly latestPullRequestState = signal<LatestMergedPullRequest | null>(null);
  private readonly loadingState = signal(true);
  private readonly errorState = signal<string | null>(null);
  private readonly checkedAtState = signal<Date | null>(null);

  readonly latestPullRequest = this.latestPullRequestState.asReadonly();
  readonly isLoading = this.loadingState.asReadonly();
  readonly refreshError = this.errorState.asReadonly();
  readonly checkedAt = this.checkedAtState.asReadonly();

  constructor() {
    timer(0, REFRESH_INTERVAL_MS)
      .pipe(
        switchMap(() => this.fetchLatestMergedPullRequest()),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe();
  }

  private fetchLatestMergedPullRequest(): Observable<LatestMergedPullRequest | null> {
    this.loadingState.set(true);

    return this.http.get<GitHubCommitResponse[]>(GITHUB_COMMITS_URL, {
      params: { sha: 'main', per_page: '100' },
      headers: { Accept: 'application/vnd.github+json' }
    }).pipe(
      timeout({ first: 15000 }),
      map(commits => {
        const latest = commits
          .map(commit => parsePullRequestFromCommit(commit))
          .find((pullRequest): pullRequest is LatestMergedPullRequest => pullRequest !== null);

        if (!latest) {
          throw new Error('No se encontró un commit de integración de Pull Request en los últimos 100 commits de main.');
        }

        return latest;
      }),
      tap(pullRequest => {
        this.latestPullRequestState.set(pullRequest);
        this.checkedAtState.set(new Date());
        this.errorState.set(null);
      }),
      catchError(() => {
        this.errorState.set('No se pudo actualizar la información desde GitHub. Se conserva el último dato recibido, si existe.');
        return of(null);
      }),
      finalize(() => this.loadingState.set(false))
    );
  }
}
