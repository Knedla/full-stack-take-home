import type { VueQueryPluginOptions } from '@tanstack/vue-query'
import { ApiError } from '@/api/problem'

// How many times TanStack Query sends a failed request again, by default.
const DEFAULT_RETRIES = 3

/** TanStack Query's options for the whole app; main.ts and the tests use them. */
const vueQueryOptions: VueQueryPluginOptions = {
  queryClientConfig: {
    defaultOptions: {
      queries: {
        // A 4xx answer stays the same when the request is sent again, so its message shows at once.
        // Other failures (5xx, no connection) keep the default retries.
        retry: (failureCount, error) =>
          !(error instanceof ApiError && error.status >= 400 && error.status < 500) &&
          failureCount < DEFAULT_RETRIES,
      },
    },
  },
}

export default vueQueryOptions
