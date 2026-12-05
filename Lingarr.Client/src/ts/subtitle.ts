import type { MediaType } from './media'

export interface ISubtitle {
    path: string
    language: string
    fileName: string
    format: string
    caption: string
}

export const EXTRACTION_STATE = {
    QUEUED: 'Queued',
    RUNNING: 'Running',
    FINISHED: 'Finished'
} as const
export type ExtractionState = (typeof EXTRACTION_STATE)[keyof typeof EXTRACTION_STATE]

export const EXTRACTION_OUTCOME = {
    EXTRACTED: 'Extracted',
    NOTHING_NEW: 'NothingNew',
    ONLY_IMAGE_SUBTITLES: 'OnlyImageSubtitles',
    NO_EMBEDDED_SUBTITLES: 'NoEmbeddedSubtitles',
    NO_VIDEO_FILE: 'NoVideoFile',
    CANCELLED: 'Cancelled',
    FAILED: 'Failed'
} as const
export type ExtractionOutcome = (typeof EXTRACTION_OUTCOME)[keyof typeof EXTRACTION_OUTCOME]

export interface IExtractionQueueItem {
    mediaType: MediaType
    mediaId: number
    title: string
    state: ExtractionState
    outcome: ExtractionOutcome | null
    extractedCount: number
    error: string | null
    cancelRequested: boolean
    jobId: string | null
    queuedAt: string
    startedAt: string | null
    finishedAt: string | null
    version: number
}

export interface IExtractionQueueSnapshot {
    version: number
    items: IExtractionQueueItem[]
}

export interface IExtractionEnqueueResult {
    queued: number
    alreadyQueued: number
}
