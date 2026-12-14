<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useDebounceFn } from '@vueuse/core'
import { mdiMagnify } from '@mdi/js'
import type { DataTableHeader, DataTableSortItem } from 'vuetify'
import { Health, SortDirection, TransformerSort, type TransformerRow } from '@/api/generated'
import { errorMessages } from '@/api/problem'
import { useMeta } from '@/features/meta/useMeta'
import { useChartState } from '@/features/voltage/useChartState'
import { knownValue } from '@/router/queryValues'
import { readTableQuery, toTableQuery, type TableState } from './tableQuery'
import { useTransformerPage } from './useTransformerPage'

// How long the search waits after the last key before the table asks the API.
const SEARCH_DELAY_MS = 300
// Rows per page to choose from; sizes above the API's limit are left out.
const PAGE_SIZES = [10, 25, 50, 100]

const route = useRoute()
const router = useRouter()

// The URL holds the state of the table: a link opens the same view, and Back returns to the last one.
const state = computed(() => readTableQuery(route.query))

// Puts a change into the URL and keeps its other parameters. Any change but the page goes to page 1.
function update(change: Partial<TableState>, { replace = false } = {}) {
  const query = { ...route.query, ...toTableQuery({ ...state.value, page: 1, ...change }) }
  router.push({ query, replace })
}

const { data, error, isFetching, refetch } = useTransformerPage(state)
const { data: meta, isError: metaFailed } = useMeta()

// The checkboxes choose the chart's transformers, which the URL holds with the chart's other settings.
// Selected rows stay selected on other pages.
const { ids: chartIds, maxLines, update: updateChart } = useChartState()
// Once the chart has all its lines, only selected rows can change.
function selectable(row: TransformerRow) {
  return chartIds.value.includes(row.id) || chartIds.value.length < maxLines.value
}

// The URL takes the text of the search box when typing pauses. It replaces the history entry, so
// Back does not step through every letter.
const searchText = ref(state.value.search ?? '')
const searchTyped = useDebounceFn(
  (text: string | null) => update({ search: text || undefined }, { replace: true }),
  SEARCH_DELAY_MS,
)
// Back, Forward and "Clear filters" change the search in the URL: the box follows.
watch(
  () => state.value.search,
  (search) => (searchText.value = search ?? ''),
)

const hasFilters = computed(
  () => !!state.value.search || state.value.region.length > 0 || state.value.health.length > 0,
)
function clearFilters() {
  update({ search: undefined, region: [], health: [] })
}

// A sortable column's key is the API's sort value.
const headers: DataTableHeader<TransformerRow>[] = [
  { title: 'ID', key: 'id', sortable: false },
  { title: 'Name', key: TransformerSort.Name, value: 'name' },
  { title: 'Region', key: TransformerSort.Region, value: 'region' },
  { title: 'Health', key: TransformerSort.Health, value: 'health' },
]
const sortBy = computed<DataTableSortItem[]>(() => [
  { key: state.value.sort, order: state.value.direction === SortDirection.Desc ? 'desc' : 'asc' },
])
function sortChanged([column]: DataTableSortItem[]) {
  const sort = knownValue(TransformerSort, column?.key)
  const direction = column?.order === 'desc' ? SortDirection.Desc : SortDirection.Asc
  if (sort) update({ sort, direction })
}

// From worst to best, the order of the API.
const healthValues = Object.values(Health)
const healthColors: Record<Health, string> = {
  Critical: '#b71c1c',
  Poor: '#bf360c',
  Fair: '#827717',
  Good: '#33691e',
  Excellent: '#1b5e20',
}

const pageSizes = computed(() => {
  const max = meta.value?.limits.maxPageSize
  return max === undefined ? PAGE_SIZES : PAGE_SIZES.filter((size) => size <= max)
})
function pageSizeChanged(size: number) {
  // The API's default size stays out of the URL.
  update({ pageSize: size === meta.value?.limits.defaultPageSize ? undefined : size })
}
const pageCount = computed(() =>
  data.value ? Math.max(1, Math.ceil((data.value.total ?? 0) / data.value.pageSize)) : 1,
)
// The rows on this page, e.g. "26–50 of 1,204".
const shownRows = computed(() => {
  const page = data.value
  if (!page || page.items.length === 0) return ''
  const first = (page.page - 1) * page.pageSize + 1
  const last = first + page.items.length - 1
  return `${first.toLocaleString()}–${last.toLocaleString()} of ${page.total?.toLocaleString()}`
})
</script>

<template>
  <v-row density="compact">
    <v-col cols="12" md="4">
      <v-text-field
        v-model="searchText"
        label="Search by name"
        :prepend-inner-icon="mdiMagnify"
        clearable
        hide-details
        @update:model-value="searchTyped"
      />
    </v-col>
    <v-col cols="12" md="4">
      <v-autocomplete
        :model-value="state.region"
        :items="meta?.regions ?? []"
        :error-messages="metaFailed ? 'The regions could not be loaded.' : undefined"
        label="Region"
        multiple
        chips
        closable-chips
        clearable
        hide-details="auto"
        @update:model-value="(region: string[]) => update({ region })"
      />
    </v-col>
    <v-col cols="12" md="4">
      <v-select
        :model-value="state.health"
        :items="healthValues"
        label="Health"
        multiple
        chips
        closable-chips
        clearable
        hide-details
        @update:model-value="(health: Health[]) => update({ health })"
      />
    </v-col>
  </v-row>

  <v-alert
    v-if="error"
    type="error"
    variant="tonal"
    class="mt-4"
    title="The transformers could not be loaded."
  >
    <div v-for="message in errorMessages(error)" :key="message">{{ message }}</div>
    <template #append>
      <v-btn variant="text" @click="refetch()">Try again</v-btn>
    </template>
  </v-alert>

  <v-data-table-server
    class="mt-4"
    :headers="headers"
    :items="data?.items ?? []"
    :items-length="data?.total ?? 0"
    :loading="isFetching"
    loading-text="Loading transformers…"
    :sort-by="sortBy"
    must-sort
    item-value="id"
    show-select
    :model-value="chartIds"
    :item-selectable="selectable"
    @update:sort-by="sortChanged"
    @update:model-value="(ids: number[]) => updateChart({ ids })"
  >
    <!-- No "select all": a page has more rows than the chart has lines. -->
    <template #header.data-table-select />
    <!-- The table's own checkbox selects a run of rows on Shift+click, which may pass the limit, and when
         a click selects nothing it stays checked anyway. This one shows only the chart's selection, and a
         click toggles one row. -->
    <template #item.data-table-select="{ internalItem, isSelected, toggleSelect }">
      <v-checkbox-btn
        :model-value="isSelected(internalItem)"
        :disabled="!internalItem.selectable"
        aria-label="Show on the chart"
        @update:model-value="toggleSelect(internalItem)"
      />
    </template>

    <template #item.Health="{ item }">
      <v-chip v-if="item.health" :color="healthColors[item.health]" size="small">
        {{ item.health }}
      </v-chip>
    </template>

    <template #no-data>
      <div class="py-4">
        <template v-if="error">No rows to show.</template>
        <template v-else-if="(data?.total ?? 0) > 0">
          Page {{ state.page }} is past the last page.
          <v-btn variant="text" @click="update({ page: 1 })">Go to page 1</v-btn>
        </template>
        <template v-else-if="hasFilters">
          No transformers match the search and filters.
          <v-btn variant="text" @click="clearFilters">Clear filters</v-btn>
        </template>
        <template v-else>There are no transformers yet.</template>
      </div>
    </template>

    <!-- The table's own footer would change the page and the sort as two navigations, so paging
         is done here. -->
    <template #bottom>
      <v-divider />
      <div class="d-flex flex-wrap align-center justify-end ga-4 pa-2">
        <v-select
          :model-value="state.pageSize ?? data?.pageSize"
          :items="pageSizes"
          label="Rows per page"
          density="compact"
          hide-details
          max-width="10rem"
          @update:model-value="pageSizeChanged"
        />
        <span class="text-body-2">{{ shownRows }}</span>
        <v-pagination
          :model-value="state.page"
          :length="pageCount"
          :total-visible="5"
          density="compact"
          @update:model-value="(page: number) => update({ page })"
        />
      </div>
    </template>
  </v-data-table-server>
</template>
