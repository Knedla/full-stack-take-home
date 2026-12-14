import { fileURLToPath } from 'node:url'
import { mergeConfig, defineConfig } from 'vitest/config'
import viteConfig from './vite.config.ts'

// The test setup of create-vue: the app's Vite config, with a browser page simulated by jsdom.
export default mergeConfig(
  viteConfig,
  defineConfig({
    test: {
      environment: 'jsdom',
      root: fileURLToPath(new URL('./', import.meta.url)),
      // Vuetify's components import their own CSS, so Vitest has to process Vuetify instead of handing it to
      // Node (Vuetify docs, Unit testing).
      server: { deps: { inline: ['vuetify'] } },
    },
  }),
)
