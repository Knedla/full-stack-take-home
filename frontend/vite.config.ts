import { fileURLToPath, URL } from 'node:url'

import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import vueDevTools from 'vite-plugin-vue-devtools'
import vuetify from 'vite-plugin-vuetify'

// https://vite.dev/config/
export default defineConfig({
  plugins: [
    vue(),
    vueDevTools(),
    // Imports the Vuetify components the templates use, and only those.
    vuetify({ autoImport: true }),
  ],
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
    },
  },
  server: {
    // The page calls the API at /api on its own address. The dev server passes those requests on to the API that
    // docker compose runs on port 8080.
    proxy: {
      '/api': 'http://localhost:8080',
    },
    // Vite running in WSL does not get file events for a project on a Windows drive (/mnt/d), so edits made
    // from Windows would not reach the dev server. Polling finds them.
    watch: {
      usePolling: true,
    },
  },
})
