import { acceptHMRUpdate, defineStore } from 'pinia'
import { IFilter, IMovie, IPagedResult, IUseMovieStore, MediaType } from '@/ts'
import services from '@/services'

export const useMovieStore = defineStore('movie', {
    state: (): IUseMovieStore => ({
        movies: {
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
        getFilter: (state: IUseMovieStore): IFilter => state.filter,
        isPageSelected(): boolean {
            return (
                this.movies.items.length > 0 &&
                this.movies.items.every((item) => this.selectedIds.includes(item.id))
            )
        },
        get(): IPagedResult<IMovie> {
            this.movies.items = this.movies.items?.map((item) => {
                return {
                    ...item,
                    subtitles: item.subtitles
                        ?.slice()
                        .sort((a, b) => a.language.localeCompare(b.language))
                }
            })
            return this.movies
        }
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
            this.movies = await services.media.movies(
                this.filter.pageNumber,
                this.filter.searchQuery,
                this.filter.sortBy,
                this.filter.isAscending
            )
            await this.fetchIncludeSummary()
        },
        async fetchIncludeSummary() {
            this.includeSummary = await services.media.includeSummary('Movie')
        },
        async include(type: MediaType, id: number, include: boolean) {
            await services.media.include(type, id, include)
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
            const pageIds = this.movies.items.map((item) => item.id)
            if (this.isPageSelected) {
                this.selectedIds = this.selectedIds.filter((id) => !pageIds.includes(id))
            } else {
                this.selectedIds = [...new Set([...this.selectedIds, ...pageIds])]
            }
        },
        async selectAllMatching() {
            this.selectedIds = await services.media.movieIds(this.filter.searchQuery)
        },
        toggleSelect(movie: IMovie) {
            this.selectedIds = this.selectedIds.includes(movie.id)
                ? this.selectedIds.filter((id) => id !== movie.id)
                : [...this.selectedIds, movie.id]
        }
    }
})

if (import.meta.hot) {
    import.meta.hot.accept(acceptHMRUpdate(useMovieStore, import.meta.hot))
}
