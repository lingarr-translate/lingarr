import { IFilter, IIncludeSummary, IPagedResult, IShow } from '@/ts'

export interface IUseShowStore {
    shows: IPagedResult<IShow>
    filter: IFilter
    selectedIds: number[]
    includeSummary: IIncludeSummary
}
