export interface ISubtitle {
    path: string
    language: string
    fileName: string
    format: string
    caption: string
}

export interface IExtractSubtitlesResponse {
    processed: number
    extracted: number
}
