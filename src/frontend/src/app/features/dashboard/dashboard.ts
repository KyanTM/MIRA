import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, of, startWith, Subject, switchMap, tap } from 'rxjs';
import { FormsModule } from '@angular/forms';

import { ErrorState } from '../../shared/ui/error-state/error-state';
import { PageHeader } from '../../shared/ui/page-header/page-header';
import { AttentionList } from './attention-list/attention-list';
import { DashboardSummary } from './dashboard-summary/dashboard-summary';
import { DashboardService } from './dashboard.service';
import { DashboardResponse } from './models';
import { RecentItems } from './recent-items/recent-items';

@Component({
  selector: 'app-dashboard',
  imports: [
    FormsModule,
    RouterLink,
    PageHeader,
    ErrorState,
    DashboardSummary,
    AttentionList,
    RecentItems,
  ],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.css',
})
export class Dashboard {
  private readonly dashboardService = inject(DashboardService);
  private readonly reload = new Subject<void>();
  readonly period = signal<7 | 30 | 90 | 'past'>(30);

  readonly dashboard = signal<DashboardResponse | null>(null);
  readonly isLoading = signal(true);
  readonly loadError = signal<string | null>(null);
  readonly isEmptyArchive = computed(() => {
    const data = this.dashboard();
    return data !== null && Object.values(data.counts).every((count) => count === 0);
  });

  constructor() {
    this.reload
      .pipe(
        startWith(undefined),
        tap(() => {
          this.isLoading.set(true);
          this.loadError.set(null);
        }),
        switchMap(() => {
          const period = this.period();
          return this.dashboardService
            .getDashboard(
              period === 'past' ? 30 : period,
              5,
              period === 'past' ? 'Past' : 'Upcoming',
            )
            .pipe(
              catchError(() => {
                this.loadError.set('Controleer je verbinding en probeer het opnieuw.');
                return of(null);
              }),
            );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((data) => {
        if (data) this.dashboard.set(data);
        this.isLoading.set(false);
      });
  }

  loadDashboard(): void {
    this.reload.next();
  }
}
