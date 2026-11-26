import { Component, inject, Input, OnChanges, SimpleChanges, ChangeDetectionStrategy } from '@angular/core';
import { SearchMediaHistoryRecord } from '../../../services/search-media-history-service/search-media-history-record';
import { SearchMediaResponse } from '../../../services/search-media-service/search-media-response';
import { DatePipe } from '@angular/common';
import { SearchMediaHistoryService } from '../../../services/search-media-history-service/search-media-history-service';

@Component({
  selector: 'app-search-media-history-info',
  imports: [DatePipe],
  templateUrl: './search-media-history-info.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './search-media-history-info.scss',
})
export class SearchMediaHistoryInfo implements OnChanges {
  @Input({ required: true }) historyRecord!: SearchMediaHistoryRecord;
  historyRecordExtended!: SearchMediaHistoryRecordExtended;

  private searchMediaHistoryService = inject(SearchMediaHistoryService);

  ngOnChanges(changes: SimpleChanges): void {
    if (!this.historyRecord)
      return;

    if (this.historyRecord.fileName) {
      const isVideo = this.historyRecord.fileName.endsWith('webm') || this.historyRecord.fileName.endsWith('mp4');

      this.historyRecordExtended = {
        ...this.historyRecord,
        isJoyReactor: false,
        previewUrl: null,
        isPreviewVideo: isVideo,
        isVideo: isVideo,
        filePreviewUrl: this.searchMediaHistoryService.getFilePreviewUrl(this.historyRecord),
      };
    } else if (this.historyRecord.url) {
      const url = new URL(this.historyRecord.url);
      const isVideo = url.pathname.endsWith('webm') || url.pathname.endsWith('mp4');
      const isJoyReactor = url.hostname.endsWith('joyreactor.cc') || url.hostname.endsWith('joyreactor.com');

      let previewUrl = this.historyRecord.url;

      if (isVideo && isJoyReactor) {
        if (url.pathname.includes('/picture-'))
          previewUrl = previewUrl.replace('/picture-', '/static/picture-');
        else if (url.pathname.includes('/webm/') && url.pathname.endsWith('.webm'))
          previewUrl = previewUrl.replace('/webm/', '/static/').replace('.webm', '.jpeg');
        else if (url.pathname.includes('/mp4/') && url.pathname.endsWith('.mp4'))
          previewUrl = previewUrl.replace('/mp4/', '/static/').replace('.mp4', '.jpeg');
      }

      this.historyRecordExtended = {
        ...this.historyRecord,
        isJoyReactor: isJoyReactor,
        previewUrl: previewUrl,
        isPreviewVideo: isVideo && !isJoyReactor,
        isVideo: isVideo,
        filePreviewUrl: null,
      };
    }

    this.historyRecordExtended.results = this.historyRecordExtended.results.sort((a, b) => a.postId! - b.postId!);
  }

  getPostUrl(result: SearchMediaResponse): string {
    return `https://${result.hostName}/post/${result.postId}`;
  }

  getResultImageUrl(result: SearchMediaResponse): string {
    if (this.historyRecord.fileName) {
      const extension = this.historyRecord.fileName.split('.').pop()!;
      return `https://img10.${result.hostName}/pics/post/picture-${result.postAttributeId}.${extension}`;
    } else if (this.historyRecord.url) {
      const url = new URL(this.historyRecord.url);
      const extension = url.pathname.split('.').pop()!;

      if (this.historyRecordExtended.isVideo)
        return `https://img10.${result.hostName}/pics/post/static/picture-${result.postAttributeId}.${extension}`;
      else
        return `https://img10.${result.hostName}/pics/post/picture-${result.postAttributeId}.${extension}`;
    }

    return '';
  }
}

export interface SearchMediaHistoryRecordExtended extends SearchMediaHistoryRecord {
  isJoyReactor: boolean,
  previewUrl: string | null,
  isPreviewVideo: boolean,
  isVideo: boolean,
  filePreviewUrl: string | null,
}