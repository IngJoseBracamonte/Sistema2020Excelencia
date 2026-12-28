import { CommonModule } from '@angular/common';
import { Component, inject } from '@angular/core';
import { LucideAngularModule, Github } from 'lucide-angular';
import { SystemStatusService } from '../../core/services/system-status.service';

@Component({
  selector: 'app-github-test',
  standalone: true,
  imports: [CommonModule, LucideAngularModule],
  providers: [
    { provide: LucideAngularModule, useValue: LucideAngularModule.pick({ Github }) }
  ],
  templateUrl: './github-test.component.html'
})
export class GithubTestComponent {
  readonly systemStatus = inject(SystemStatusService);

  // Alias de señales para conservar un template simple y legible.
  readonly buildManifest = this.systemStatus.buildManifest;
  readonly latestMergedPr = this.systemStatus.latestPullRequest;
  readonly status = this.systemStatus.status;
  readonly lastCheckedAt = this.systemStatus.lastCheckedAt;
  readonly isRefreshing = this.systemStatus.isRefreshing;

  refreshNow(): void {
    this.systemStatus.refreshNow();
  }
}
