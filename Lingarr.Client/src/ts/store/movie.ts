import { IFilter, IIncludeSummary, IMovie, IPagedResult } from '@/ts'

export interface IUseMovieStore {
    movies: IPagedResult<IMovie>
    filter: IFilter
    selectedIds: number[]
    includeSummary: IIncludeSummary
}
