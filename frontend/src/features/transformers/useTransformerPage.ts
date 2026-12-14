import { computed, toValue, type MaybeRefOrGetter } from 'vue'
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/vue-query'
import { getTransformers } from '@/api/generated'
import { filtersOf, viewOf, type TableFilters, type TableState } from './tableQuery'

// Where the query cache keeps the total of one filter set.
const totalKey = (filters: TableFilters) => ['transformers', 'total', filters] as const

/**
 * One page of the transformer table, read again when the state changes. The previous page stays
 * on screen until the next one arrives, and a request the table no longer needs is cancelled.
 */
export function useTransformerPage(state: MaybeRefOrGetter<TableState>) {
  const queryClient = useQueryClient()

  return useQuery({
    queryKey: computed(() => {
      const current = toValue(state)
      return ['transformers', 'page', filtersOf(current), viewOf(current)] as const
    }),
    queryFn: async ({ queryKey: [, , filters, view], signal }) => {
      // Counting reads every matching row, so the total is asked once per filter set:
      // paging and sorting keep it.
      const knownTotal = queryClient.getQueryData<number>(totalKey(filters))
      const { data } = await getTransformers({
        query: { ...filters, ...view, includeTotal: knownTotal === undefined },
        signal,
        throwOnError: true,
      })
      if (data.total !== null) queryClient.setQueryData(totalKey(filters), data.total)
      return { ...data, total: data.total ?? knownTotal }
    },
    placeholderData: keepPreviousData,
  })
}
