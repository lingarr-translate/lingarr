import {
    ILanguage,
    ISettings,
    ISubtitle,
    IExtractionEnqueueResult,
    IExtractionQueueSnapshot,
    ITranslationRequest,
    MediaType,
    IOnboardingRequest,
    ISignupRequest,
    ILoginRequest,
    IApiKeyResponse,
    IUser,
    IUpdateUserRequest,
    IIncludeSummary,
    IPluginManifest,
    IPluginOptionsResponse,
    IPluginStatus,
    IProofreadLineApplyRequest,
    IProofreadLineRequest,
    ICreateTranslationServiceRequest,
    IReorderTranslationServicesRequest,
    ISetTranslationServiceSettingRequest,
    ITranslationServiceInstance,
    IUpdateTranslationServiceRequest
} from '@/ts'

export interface Services {
    auth: IAuthService
    setting: ISettingService
    subtitle: ISubtitleService
    translate: ITranslateService
    translationRequest: ITranslationRequestService
    version: IVersionService
    media: IMediaService
    schedule: IScheduleService
    statistics: IStatisticsService
    logs: ILogsService
    telemetry: ITelemetryService
    requestTemplate: IRequestTemplateService
    plugin: IPluginService
    translationService: ITranslationServiceService
}

export interface IPluginService {
    list(): Promise<IPluginManifest[]>
    getManifest(provider: string): Promise<IPluginManifest>
    getStatus(provider: string): Promise<IPluginStatus>
    getOptions(endpoint: string, serviceId: number): Promise<IPluginOptionsResponse>
}

export interface IAuthService {
    completeOnboarding(request: IOnboardingRequest): Promise<void>
    authenticated(): Promise<void>
    signup(request: ISignupRequest): Promise<void>
    login(request: ILoginRequest): Promise<void>
    logout(): Promise<void>
    generateApiKey(): Promise<IApiKeyResponse>
    hasAnyUsers(): Promise<boolean>
    getUsers(): Promise<IUser[]>
    updateUser(id: number, request: IUpdateUserRequest): Promise<void>
    deleteUser(id: number): Promise<void>
}

export interface IMediaService {
    movies<T>(
        pageNumber: number,
        searchQuery: string,
        sortBy: string,
        ascending: boolean
    ): Promise<T>
    shows<T>(
        pageNumber: number,
        searchQuery: string,
        sortBy: string,
        ascending: boolean
    ): Promise<T>
    include<T>(mediaType: MediaType, id: number, include: boolean): Promise<T>
    includeAll<T>(mediaType: MediaType, include: boolean): Promise<T>
    includeSummary(mediaType: MediaType): Promise<IIncludeSummary>
    threshold<T>(mediaType: MediaType, id: number, hours: string): Promise<T>
}

export interface ISettingService {
    getSetting<T>(key: string): Promise<T>
    getSettings<T>(keys: string[]): Promise<T>
    setSetting(key: string, value: string): Promise<void>
    setSettings(keys: ISettings): Promise<void>
    getEncryptedSettings<T>(keys: string[]): Promise<T>
    setEncryptedSetting(key: string, value: string): Promise<void>
}

export interface ISubtitleService {
    getSeasonSubtitles<T>(seasonId: number): Promise<T>
    extractSubtitles(mediaIds: number[], mediaType: MediaType): Promise<IExtractionEnqueueResult>
    getExtractionQueue(): Promise<IExtractionQueueSnapshot>
    cancelExtraction(mediaType: MediaType, mediaId: number): Promise<void>
}

export interface IVersionService {
    getVersion<T>(): Promise<T>
}

export interface ITranslateService {
    translateSubtitle<T>(
        mediaId: number,
        subtitle: ISubtitle,
        source: string,
        target: ILanguage,
        mediaType: MediaType
    ): Promise<T>
    bulkTranslate<T>(
        mediaIds: number[],
        targetLanguage: string,
        mediaType: MediaType
    ): Promise<T>
    getLanguages<T>(): Promise<T>
    proofreadStatus<T>(): Promise<T>
    proofreadLine<T>(request: IProofreadLineRequest): Promise<T>
}

export interface ITranslationRequestService {
    get<T>(id: number): Promise<T>
    getActiveTranslations<T>(): Promise<T>
    requests<T>(
        pageNumber: number,
        searchQuery: string,
        sortBy: string,
        ascending: boolean
    ): Promise<T>
    cancel<T>(translationRequest: ITranslationRequest): Promise<T>
    remove<T>(translationRequest: ITranslationRequest): Promise<T>
    retry<T>(translationRequest: ITranslationRequest): Promise<T>
    resume<T>(translationRequest: ITranslationRequest): Promise<T>
    proofread<T>(translationRequest: ITranslationRequest): Promise<T>
    applyProofreadLine<T>(request: IProofreadLineApplyRequest): Promise<T>
}

export interface IScheduleService {
    startJob<T>(jobName: string): Promise<T>
    recurringJobs<T>(): Promise<T>
    remove<T>(jobId: string): Promise<T>
    indexShows<T>(): Promise<T>
    indexMovies<T>(): Promise<T>
}

export interface IStatisticsService {
    getStatistics<T>(): Promise<T>
    getDailyStatistics<T>(days?: number): Promise<T>
    resetStatistics(): Promise<void>
}

export interface ILogsService {
    getStream(): EventSource
}

export interface ITelemetryService {
    preview<T>(): Promise<T>
}

export interface IRequestTemplateService {
    getDefaults<T>(): Promise<T>
}

export interface ITranslationServiceService {
    list(): Promise<ITranslationServiceInstance[]>
    create(request: ICreateTranslationServiceRequest): Promise<ITranslationServiceInstance>
    rename(
        id: number,
        request: IUpdateTranslationServiceRequest
    ): Promise<ITranslationServiceInstance>
    remove(id: number): Promise<void>
    reorder(request: IReorderTranslationServicesRequest): Promise<ITranslationServiceInstance[]>
    getSettings(id: number): Promise<Record<string, string>>
    setSetting(id: number, request: ISetTranslationServiceSettingRequest): Promise<void>
    removeSetting(id: number, key: string): Promise<void>
}
