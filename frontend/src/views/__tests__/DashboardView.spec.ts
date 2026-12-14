import { afterAll, afterEach, beforeAll, expect, it, vi } from 'vitest'
import { enableAutoUnmount, mount } from '@vue/test-utils'
import { http, HttpResponse } from 'msw'
import { setupServer } from 'msw/node'
import { VueQueryPlugin } from '@tanstack/vue-query'
import ResizeObserver from 'resize-observer-polyfill'
import { createMemoryHistory, createRouter } from 'vue-router'
import { client } from '@/api/generated/client.gen'
import { toApiError } from '@/api/problem'
import vueQueryOptions from '@/plugins/vueQuery'
import vuetify from '@/plugins/vuetify'
import DashboardView from '../DashboardView.vue'

// jsdom has no ResizeObserver, which Vuetify's components use (Vuetify docs, Unit testing).
globalThis.ResizeObserver = ResizeObserver
// Nor a canvas, which ECharts draws on: the chart stays empty here. lineData.spec.ts tests the points of a line.
vi.mock('vue-echarts', () => ({ default: { render: () => null } }))

// The API, with small answers of the API's shape.
const server = setupServer(
  http.get('*/api/meta', () =>
    HttpResponse.json({
      regions: ['York'],
      firstReadingAt: '2026-08-01T00:00:00Z',
      lastReadingAt: '2026-09-29T23:00:00Z',
      limits: { maxPageSize: 100, defaultPageSize: 25, maxTransformers: 10, maxPointsPerLine: 1500 },
    }),
  ),
  http.get('*/api/transformers', () =>
    HttpResponse.json({ items: [], page: 1, pageSize: 25, total: 0 }),
  ),
  http.get('*/api/voltage', () =>
    HttpResponse.json({
      bucket: 'Day',
      from: '2026-09-23T00:00:00Z',
      to: '2026-09-30T00:00:00Z',
      series: [],
    }),
  ),
)

// Every request the page sends, with its query decoded: '/api/transformers?search=oak&...'.
const requests: string[] = []
server.events.on('request:start', ({ request }) => {
  const url = new URL(request.url)
  requests.push(decodeURIComponent(url.pathname + url.search))
})

beforeAll(() => {
  server.listen({ onUnhandledFrame: 'error' })
  // In the browser the page calls /api on its own address; in Node the address has to be written out.
  client.setConfig({ baseUrl: window.location.origin })
  // As in main.ts.
  client.interceptors.error.use(toApiError)
})
afterEach(() => {
  server.resetHandlers()
  requests.length = 0
})
afterAll(() => server.close())
// Each test opens a page of its own; the page of the last test is closed with its requests.
enableAutoUnmount(afterEach)

// The page as it opens from a link.
async function open(link: string) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/', component: DashboardView }],
  })
  await router.push(link)
  return mount(DashboardView, {
    global: { plugins: [router, vuetify, [VueQueryPlugin, vueQueryOptions]] },
  })
}

it('asks the API for the view a link holds', async () => {
  await open(
    '/?search=oak&region=York&health=Poor&sort=Health&direction=Desc&page=2&pageSize=50' +
      '&ids=7&ids=3&from=2026-09-23&to=2026-09-30&bucket=Day',
  )
  await vi.waitFor(() => expect(requests).toHaveLength(3))
  expect(requests.toSorted()).toEqual([
    '/api/meta',
    '/api/transformers?search=oak&region=York&health=Poor&sort=Health&direction=Desc&page=2&pageSize=50&includeTotal=true',
    // The link's days are UTC days, and `to` is left out, as in the API.
    '/api/voltage?ids=7&ids=3&from=2026-09-23T00:00:00.000Z&to=2026-09-30T00:00:00.000Z&bucket=Day',
  ])
})

it('shows the message of a 400 at once, after one request', async () => {
  server.use(
    http.get('*/api/transformers', () =>
      HttpResponse.json(
        {
          title: 'One or more validation errors occurred.',
          status: 400,
          errors: { pageSize: ['Must be from 1 to 100.'] },
        },
        { status: 400 },
      ),
    ),
  )
  const page = await open('/?pageSize=500')
  await vi.waitFor(() => expect(page.text()).toContain('pageSize: Must be from 1 to 100.'))
  expect(requests.filter((request) => request.startsWith('/api/transformers'))).toEqual([
    '/api/transformers?sort=Name&direction=Asc&page=1&pageSize=500&includeTotal=true',
  ])
})
