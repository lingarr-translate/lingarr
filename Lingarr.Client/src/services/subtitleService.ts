import { AxiosError, AxiosResponse, AxiosStatic } from 'axios'
import { IExtractionEnqueueResult, IExtractionQueueSnapshot, ISubtitleService, MediaType } from '@/ts'

const service = (http: AxiosStatic, resource = '/api/subtitle'): ISubtitleService => ({
    getSeasonSubtitles<T>(seasonId: number): Promise<T> {
        return new Promise((resolve, reject) => {
            http.post(
                `${resource}/season`,
                {
                    seasonId: seasonId
                },
                {
                    headers: {
                        'Cache-Control': 'no-cache, no-store, must-revalidate',
                        Pragma: 'no-cache',
                        Expires: '0'
                    }
                }
            )
                .then((response: AxiosResponse<T>) => {
                    resolve(response.data)
                })
                .catch((error: AxiosError) => {
                    reject(error.response)
                })
        })
    },

    extractSubtitles(mediaIds: number[], mediaType: MediaType): Promise<IExtractionEnqueueResult> {
        return new Promise((resolve, reject) => {
            http.post(`${resource}/extract`, { mediaIds, mediaType })
                .then((response: AxiosResponse<IExtractionEnqueueResult>) => {
                    resolve(response.data)
                })
                .catch((error: AxiosError) => {
                    reject(error.response)
                })
        })
    },

    getExtractionQueue(): Promise<IExtractionQueueSnapshot> {
        return new Promise((resolve, reject) => {
            http.get(`${resource}/extract/queue`, {
                headers: { 'Cache-Control': 'no-cache, no-store, must-revalidate' }
            })
                .then((response: AxiosResponse<IExtractionQueueSnapshot>) => {
                    resolve(response.data)
                })
                .catch((error: AxiosError) => {
                    reject(error.response)
                })
        })
    },

    cancelExtraction(mediaType: MediaType, mediaId: number): Promise<void> {
        return new Promise((resolve, reject) => {
            http.delete(`${resource}/extract/${mediaType}/${mediaId}`)
                .then(() => {
                    resolve()
                })
                .catch((error: AxiosError) => {
                    reject(error.response)
                })
        })
    }
})

export const subtitleService = (axios: AxiosStatic): ISubtitleService => {
    return service(axios)
}
