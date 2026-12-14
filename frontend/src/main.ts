import { createApp } from 'vue'
import { VueQueryPlugin } from '@tanstack/vue-query'

import App from './App.vue'
import { client } from './api/generated/client.gen'
import { toApiError } from './api/problem'
import vueQueryOptions from './plugins/vueQuery'
import vuetify from './plugins/vuetify'
import router from './router'

// A response with an error status rejects with an ApiError, which keeps the status next to the body.
client.interceptors.error.use(toApiError)

createApp(App).use(router).use(vuetify).use(VueQueryPlugin, vueQueryOptions).mount('#app')
