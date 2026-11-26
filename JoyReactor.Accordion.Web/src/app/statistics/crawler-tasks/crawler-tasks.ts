import { ChangeDetectorRef, Component, inject, OnInit, ChangeDetectionStrategy } from '@angular/core';
import { CrawlerTaskInfo } from '../crawler-task-info/crawler-task-info';
import { CrawlerTaskResponse } from '../../../services/crawler-task-service/crawler-task-response';
import { CrawlerTaskService } from '../../../services/crawler-task-service/crawler-task-service';

@Component({
  selector: 'app-crawler-tasks',
  imports: [CrawlerTaskInfo],
  templateUrl: './crawler-tasks.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './crawler-tasks.scss',
})
export class CrawlerTasks implements OnInit {
  private changeDetector = inject(ChangeDetectorRef);
  private crawlerTaskService = inject(CrawlerTaskService);
  crawlerTasks: CrawlerTaskResponse[] | null = null;

  ngOnInit(): void {
    this.crawlerTaskService.get()
      .subscribe(tasks => {
        this.crawlerTasks = tasks.sort((a, b) => a.tag.numberId - b.tag.numberId);
        this.changeDetector.markForCheck();
      });
  }
}