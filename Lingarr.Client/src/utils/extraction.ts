import { EXTRACTION_OUTCOME, EXTRACTION_STATE, IExtractionQueueItem } from '@/ts'

/** A short description of where an extraction is, or how it ended. */
export const extractionLabel = (item: IExtractionQueueItem): string => {
    if (item.state === EXTRACTION_STATE.QUEUED) return 'Queued'
    if (item.state === EXTRACTION_STATE.RUNNING) {
        return item.cancelRequested ? 'Cancelling…' : 'Extracting…'
    }
    switch (item.outcome) {
        case EXTRACTION_OUTCOME.EXTRACTED:
            return `Extracted (${item.extractedCount})`
        case EXTRACTION_OUTCOME.NOTHING_NEW:
            return 'Already extracted'
        case EXTRACTION_OUTCOME.ONLY_IMAGE_SUBTITLES:
            return 'Only image subtitles'
        case EXTRACTION_OUTCOME.NO_EMBEDDED_SUBTITLES:
            return 'No embedded subtitles'
        case EXTRACTION_OUTCOME.NO_VIDEO_FILE:
            return 'No video file'
        case EXTRACTION_OUTCOME.CANCELLED:
            return 'Cancelled'
        default:
            return 'Failed'
    }
}

/** A longer explanation for the tooltip. */
export const extractionDescription = (item: IExtractionQueueItem): string => {
    switch (item.outcome) {
        case EXTRACTION_OUTCOME.NOTHING_NEW:
            return 'The text subtitles are already extracted, or their language is unknown'
        case EXTRACTION_OUTCOME.ONLY_IMAGE_SUBTITLES:
            return 'The video only has image subtitles (PGS or VobSub), which cannot be extracted as text'
        case EXTRACTION_OUTCOME.FAILED:
            return item.error ?? 'Extraction failed, see the logs'
        default:
            return item.state === EXTRACTION_STATE.FINISHED
                ? 'Click to extract again'
                : 'Cancel it from Settings, Tasks'
    }
}

export const isExtractionActive = (item: IExtractionQueueItem | undefined): boolean =>
    !!item && item.state !== EXTRACTION_STATE.FINISHED
