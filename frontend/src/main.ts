import { createApp } from 'vue'
import { VueQueryPlugin } from '@tanstack/vue-query'

import App from './App.vue'
import { client } from './api/generated/client.gen'
import { ApiError, toApiError } from './api/problem'
import vuetify from './plugins/vuetify'
import router from './router'

// How many times TanStack Query sends a failed request again, by default.
const DEFAULT_RETRIES = 3

// A response with an error status rejects with an ApiError, which keeps the status next to the body.
client.interceptors.error.use(toApiError)

createApp(App)
  .use(router)
  .use(vuetify)
  .use(VueQueryPlugin, {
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
  })
  .mount('#app')
