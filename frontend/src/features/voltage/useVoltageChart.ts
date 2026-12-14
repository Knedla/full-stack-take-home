import { computed, toValue, type MaybeRefOrGetter } from 'vue'
import { keepPreviousData, useQuery } from '@tanstack/vue-query'
import { getVoltage, type GetVoltageData } from '@/api/generated'

/** The query of GET /api/voltage. */
export type VoltageQuery = GetVoltageData['query']

/**
 * The chart from GET /api/voltage, read again when the query changes. Nothing is asked while there is no
 * query, the last chart stays on screen until the next one arrives, and a request the chart no longer needs
 * is cancelled.
 */
export function useVoltageChart(query: MaybeRefOrGetter<VoltageQuery | undefined>) {
  return useQuery({
    queryKey: computed(() => ['voltage', toValue(query)] as const),
    queryFn: async ({ queryKey: [, current], signal }) => {
      // `enabled` runs the query only when there is one.
      if (!current) throw new Error('The chart has no query.')
      return (await getVoltage({ query: current, signal, throwOnError: true })).data
    },
    enabled: computed(() => toValue(query) !== undefined),
    placeholderData: keepPreviousData,
  })
}
