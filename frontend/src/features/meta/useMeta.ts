import { useQuery } from '@tanstack/vue-query'
import { getMeta } from '@/api/generated'

/** GET /api/meta: the regions for the region filter and the request limits. Callers share one request. */
export function useMeta() {
  return useQuery({
    queryKey: ['meta'],
    queryFn: async ({ signal }) => (await getMeta({ signal, throwOnError: true })).data,
  })
}
