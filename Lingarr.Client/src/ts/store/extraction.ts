import { IExtractionQueueItem } from '@/ts'

export interface IUseExtractionStore {
    items: Record<string, IExtractionQueueItem>
    initialized: boolean
}
