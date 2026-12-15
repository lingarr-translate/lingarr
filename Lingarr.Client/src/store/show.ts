import { acceptHMRUpdate, defineStore } from 'pinia'
import services from '@/services'
import { IFilter, IUseShowStore, IPagedResult, IShow, MEDIA_TYPE, MediaType } from '@/ts'

export const useShowStore = defineStore('show', {
    state: (): IUseShowStore => ({
        shows: {
            totalCount: 0,
            pageSize: 0,
            pageNumber: 0,
            items: []
        },
        filter: {
            searchQuery: '',
            sortBy: 'Title',
            isAscending: true,
            pageNumber: 1
        },
        selectedIds: [],
        includeSummary: { included: 0, total: 0 }
    }),
    getters: {
        getFilter: (state: IUseShowStore): IFilter => state.filter,
        isPageSelected(): boolean {
            return (
                this.shows.items.length > 0 &&
                this.shows.items.every((item) => this.selectedIds.includes(item.id))
            )
        },
        get: (state: IUseShowStore): IPagedResult<IShow> => state.shows
    },
    actions: {
        async setFilter(filterVal: IFilter) {
            if (filterVal.searchQuery !== this.filter.searchQuery) {
                this.clearSelection()
            }
            this.filter =
                filterVal.searchQuery !== this.filter.searchQuery
                    ? { ...filterVal, pageNumber: 1 }
                    : filterVal
            await this.fetch()
        },
        async fetch() {
            this.shows = await services.media.shows(
                this.filter.pageNumber,
                this.filter.searchQuery,
                this.filter.sortBy,
                this.filter.isAscending
            )
            await this.fetchIncludeSummary()
        },
        async fetchIncludeSummary() {
            this.includeSummary = await services.media.includeSummary('Show')
        },
        async include(type: MediaType, id: number, include: boolean) {
            await services.media.include(type, id, include)
            if (type === MEDIA_TYPE.SHOW) {
                const show = this.shows.items.find((s) => s.id === id)
                if (show) {
                    show.includeInTranslation = include
                    show.seasons?.forEach((season) => {
                        season.includeInTranslation = include
                        season.episodes?.forEach((episode) => {
                            episode.includeInTranslation = include
                        })
                    })
                }
            } else if (type === MEDIA_TYPE.SEASON) {
                for (const show of this.shows.items) {
                    const season = show.seasons?.find((s) => s.id === id)
                    if (season) {
                        season.includeInTranslation = include
                        season.episodes?.forEach((episode) => {
                            episode.includeInTranslation = include
                        })
                        break
                    }
                }
            }
            await this.fetchIncludeSummary()
        },
        async includeAll(type: MediaType, include: boolean) {
            await services.media.includeAll(type, include)
            await this.fetch()
        },
        async updateThreshold(type: MediaType, id: number, hours: string) {
            await services.media.threshold(type, id, hours)
        },
        clearSelection() {
            this.selectedIds = []
        },
        toggleSelectAll() {
            const pageIds = this.shows.items.map((item) => item.id)
            if (this.isPageSelected) {
                this.selectedIds = this.selectedIds.filter((id) => !pageIds.includes(id))
            } else {
                this.selectedIds = [...new Set([...this.selectedIds, ...pageIds])]
            }
        },
        async selectAllMatching() {
            this.selectedIds = await services.media.showIds(this.filter.searchQuery)
        },
        toggleSelect(show: IShow) {
            this.selectedIds = this.selectedIds.includes(show.id)
                ? this.selectedIds.filter((id) => id !== show.id)
                : [...this.selectedIds, show.id]
        }
    }
})

if (import.meta.hot) {
    import.meta.hot.accept(acceptHMRUpdate(useShowStore, import.meta.hot))
}
