import type { LocationQuery, LocationQueryRaw } from 'vue-router'
import { Health, SortDirection, TransformerSort } from '@/api/generated'
import { all, first, knownValue, positiveInteger } from '@/router/queryValues'

/** What the transformer table shows: the query of GET /api/transformers, held in the page's URL. */
export interface TableState {
  search?: string
  region: string[]
  health: Health[]
  sort: TransformerSort
  direction: SortDirection
  page: number
  /** Rows per page; without it the API takes its default. */
  pageSize?: number
}

export type TableFilters = Pick<TableState, 'search' | 'region' | 'health'>

// What the table shows when the URL leaves these out. The table always sends them to the API.
const defaults: Pick<TableState, 'sort' | 'direction' | 'page'> = {
  sort: TransformerSort.Name,
  direction: SortDirection.Asc,
  page: 1,
}

/** The table state of a URL query. A value the table does not know, e.g. sort=foo, gives the default. */
export function readTableQuery(query: LocationQuery): TableState {
  return {
    search: first(query.search) || undefined,
    region: all(query.region),
    health: all(query.health)
      .map((value) => knownValue(Health, value))
      .filter((value) => value !== undefined),
    sort: knownValue(TransformerSort, first(query.sort)) ?? defaults.sort,
    direction: knownValue(SortDirection, first(query.direction)) ?? defaults.direction,
    page: positiveInteger(first(query.page)) ?? defaults.page,
    pageSize: positiveInteger(first(query.pageSize)),
  }
}

/** The URL query of a table state: the API's parameter names, without the defaults. */
export function toTableQuery(state: TableState): LocationQueryRaw {
  return {
    search: state.search,
    region: state.region,
    health: state.health,
    sort: state.sort === defaults.sort ? undefined : state.sort,
    direction: state.direction === defaults.direction ? undefined : state.direction,
    page: state.page === defaults.page ? undefined : state.page,
    pageSize: state.pageSize,
  }
}

/** The part of the state that decides which rows match, and with it the total. */
export function filtersOf({ search, region, health }: TableState): TableFilters {
  return { search, region, health }
}

/** The part of the state that decides which of the matching rows are shown, and in what order. */
export function viewOf({ sort, direction, page, pageSize }: TableState) {
  return { sort, direction, page, pageSize }
}
