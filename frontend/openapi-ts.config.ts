import { defineConfig } from '@hey-api/openapi-ts'

// Generates the API client from openapi.json, which the Api's Debug build writes: the types of the
// requests and responses, one function per endpoint and the fetch code they share.
// `npm run dev` and `npm run build` run it first.
export default defineConfig({
  input: './openapi.json',
  output: 'src/api/generated',
  plugins: [
    // Enums also as objects, e.g. Health.Critical, so the code can list the values the API accepts.
    { name: '@hey-api/typescript', enums: { mode: 'javascript', case: 'preserve' } },
    '@hey-api/sdk',
    '@hey-api/client-fetch',
  ],
})
