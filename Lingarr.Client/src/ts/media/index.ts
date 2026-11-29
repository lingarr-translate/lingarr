import { ISubtitle } from '@/ts'

interface IBaseEntity {
    id: number
    createdAt: Date
    updatedAt: Date
}

export interface IShow extends IBaseEntity {
    sonarrId: number
    title: string
    path: string
    dateAdded?: Date | null
    images: IImage[]
    seasons: ISeason[]
    includeInTranslation: boolean
    translationAgeThreshold: string
}

export interface IMovie extends IBaseEntity {
    radarrId: number
    title: string
    fileName: string
    path: string
    dateAdded?: Date | null
    images: IImage[]
    subtitles?: ISubtitle[]
    includeInTranslation: boolean
    translationAgeThreshold: string
}

export interface ITranslationRequest {
    id: number
    jobId: string
    title: string
    sourceLanguage: string
    targetLanguage: string
    subtitleToTranslate?: string
    translatedSubtitle?: string
    mediaType: MediaType
    status: TranslationStatus
    progress: number
    completedAt?: string | null
    errorMessage?: string | null
    stackTrace?: string | null
    createdAt?: string
    proofreadChangedLines?: number
    proofreadCheckedLines?: number
}

export interface ITranslationRequestDetail extends ITranslationRequest {
    events: ITranslationRequestEvent[]
    lines: ISubtitleLineComparison[]
}

export interface ITranslationRequestEvent {
    id: number
    status: TranslationStatus
    message?: string | null
    createdAt: string
}

export interface ISubtitleLineComparison {
    position: number
    source: string
    target: string
    service?: string | null
    proofreadChanged?: boolean
}

export interface ILineTranslated {
    id: number
    position: number
    source: string
    target: string
    service?: string | null
}

export interface ILineProofread {
    id: number
    position: number
    source: string
    target: string
    service?: string | null
    proofreadChanged: boolean
}

export interface IProofreadStatus {
    supported: boolean
    service?: string
}

export interface IProofreadLineRequest {
    sourceLine: string
    translatedLine: string
    sourceLanguage: string
    targetLanguage: string
}

export interface IProofreadLineApplyRequest {
    id: number
    position: number
    target: string
    origin: ProofreadLineOrigin
}

export const PROOFREAD_LINE_ORIGIN = {
    PROOFREAD: 'Proofread',
    MANUAL: 'Manual'
} as const

export type ProofreadLineOrigin = (typeof PROOFREAD_LINE_ORIGIN)[keyof typeof PROOFREAD_LINE_ORIGIN]

export interface IActiveTranslation {
    mediaId: number | null
    mediaType: MediaType
    status: TranslationStatus
}

export interface IRequestProgress {
    id: number
    jobId: string
    status: TranslationStatus
    progress: number
    completed: boolean
    completedAt?: string | null
    errorMessage?: string | null
    stackTrace?: string | null
    proofreadChangedLines: number | null
    proofreadCheckedLines: number | null
}

export interface IImage {
    id: number
    type: string
    path: string
    showId?: number | null
    show?: IShow | null
    movieId?: number | null
    movie?: IMovie | null
}

export interface ISeason extends IBaseEntity {
    seasonNumber: number
    path: string
    episodes: IEpisode[]
    showId: number
    show: IShow
    includeInTranslation: boolean
}

export interface IEpisode extends IBaseEntity {
    sonarrId: number
    episodeNumber: number
    title: string
    fileName?: string | null
    path?: string | null
    seasonId: number
    season: ISeason
    includeInTranslation: boolean
}

export interface IPagedResult<T> {
    items: T[]
    totalCount: number
    pageNumber: number
    pageSize: number
}

export interface IIncludeSummary {
    included: number
    total: number
}

export const MEDIA_TYPE = {
    MOVIE: 'Movie',
    SHOW: 'Show',
    SEASON: 'Season',
    EPISODE: 'Episode'
} as const

export type MediaType = (typeof MEDIA_TYPE)[keyof typeof MEDIA_TYPE]

export const TRANSLATION_STATUS = {
    PENDING: 'Pending',
    INPROGRESS: 'InProgress',
    COMPLETED: 'Completed',
    FAILED: 'Failed',
    CANCELLED: 'Cancelled',
    INTERRUPTED: 'Interrupted'
} as const

export type TranslationStatus = (typeof TRANSLATION_STATUS)[keyof typeof TRANSLATION_STATUS]

export enum TRANSLATION_ACTIONS {
    CANCEL,
    REMOVE,
    RETRY,
    RESUME,
    PROOFREAD
}
