import { AxiosError, AxiosResponse, AxiosStatic } from 'axios'
import { ISubtitleService, MediaType } from '@/ts'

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

    extractSubtitles<T>(mediaIds: number[], mediaType: MediaType): Promise<T> {
        return new Promise((resolve, reject) => {
            http.post(`${resource}/extract`, { mediaIds, mediaType })
                .then((response: AxiosResponse<T>) => {
                    resolve(response.data)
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
