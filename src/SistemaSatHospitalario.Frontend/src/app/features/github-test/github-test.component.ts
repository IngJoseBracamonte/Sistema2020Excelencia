import { HttpClient } from '@angular/common/http';
import { CommonModule } from '@angular/common';
import { Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { LucideAngularModule, Github } from 'lucide-angular';
import { EMPTY, catchError, exhaustMap, finalize, forkJoin, interval, of, startWith } from 'rxjs';

interface BuildManifest {
  version: string;
  buildId?: string;
  commitSha?: string;
  branch?: string;
  builtAt?: string;
}

interface GitHubPullRequest {
  number: number;
  title: string;
  html_url: string;
  merged_at: string | null;
  base?: { ref?: string };
}

interface StatusSnapshot {
  build: BuildManifest | null;
  pullRequests: GitHubPullRequest[] | null;
}

const GITHUB_MERGED_PRS_URL =
  'https://api.github.com/repos/IngJoseBracamonte/Sistema2020Excelencia/pulls' +
  '?state=closed&base=main&sort=updated&direction=desc&per_page=50';

@Component({
  selector: 'app-github-test',
  standalone: true,
  imports: [CommonModule, LucideAngularModule],
  providers: [
    { provide: LucideAngularModule, useValue: LucideAngularModule.pick({ Github }) }
  ],
  templateUrl: './github-test.component.html'
})
export class GithubTestComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly destroyRef = inject(DestroyRef);
  private readonly refreshIntervalMs = 5 * 60 * 1000;
  private requestInFlight = false;

  readonly buildManifest = signal<BuildManifest | null>(null);
  readonly latestMergedPr = signal<GitHubPullRequest | null>(null);
  readonly status = signal<'loading' | 'updated' | 'partial' | 'error'>('loading');
  readonly lastCheckedAt = signal<Date | null>(null);
  readonly isRefreshing = signal(false);

  ngOnInit(): void {
    interval(this.refreshIntervalMs)
      .pipe(
        startWith(0),
        exhaustMap(() => this.requestStatus()),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe(snapshot => this.applySnapshot(snapshot));
  }

  refreshNow(): void {
    if (this.requestInFlight) {
      return;
    }

    this.requestStatus()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(snapshot => this.applySnapshot(snapshot));
  }

  private requestStatus() {
    if (this.requestInFlight) {
      return EMPTY;
    }

    this.requestInFlight = true;
    this.isRefreshing.set(true);

    const buildRequest = this.http.get<BuildManifest>('/version.json?_=' + Date.now(), {
      headers: {
        'Cache-Control': 'no-cache',
        Pragma: 'no-cache'
      }
    }).pipe(catchError(() => of(null)));

    const pullRequestsRequest = this.http.get<GitHubPullRequest[]>(
      GITHUB_MERGED_PRS_URL + '&_=' + Date.now(),
      { headers: { Accept: 'application/vnd.github+json' } }
    ).pipe(catchError(() => of(null)));

    return forkJoin({
      build: buildRequest,
      pullRequests: pullRequestsRequest
    }).pipe(
      finalize(() => {
        this.requestInFlight = false;
        this.isRefreshing.set(false);
      })
    );
  }

  private applySnapshot(snapshot: StatusSnapshot): void {
    if (snapshot.build) {
      this.buildManifest.set(snapshot.build);
    }

    if (snapshot.pullRequests) {
      const latest = snapshot.pullRequests
        .filter(pr => Boolean(pr.merged_at) && (!pr.base?.ref || pr.base.ref === 'main'))
        .sort((a, b) => Date.parse(b.merged_at!) - Date.parse(a.merged_at!))[0] ?? null;
      this.latestMergedPr.set(latest);
    }

    const hasBuild = snapshot.build !== null;
    const hasGitHub = snapshot.pullRequests !== null;
    this.status.set(
      hasBuild && hasGitHub ? 'updated' : hasBuild || hasGitHub ? 'partial' : 'error'
    );
    this.lastCheckedAt.set(new Date());
  }
}
