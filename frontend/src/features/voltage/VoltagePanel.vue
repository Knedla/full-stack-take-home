<script setup lang="ts">
import { computed, defineAsyncComponent } from 'vue'
import { VoltageBucket } from '@/api/generated'
import { errorMessages } from '@/api/problem'
import { useMeta } from '@/features/meta/useMeta'
import { DAY_MS, hoursFit, lastDays, toDay } from './chartQuery'
import { useChartState } from './useChartState'
import { useLineColors } from './lineColors'
import { useVoltageChart } from './useVoltageChart'

// ECharts is about as big as the rest of the page, so the chart has a file of its own. The browser downloads
// it once a transformer is selected, together with the first chart, and the table does not wait for it.
const VoltageLineChart = defineAsyncComponent(() => import('./VoltageLineChart.vue'))

// Ranges for one click: the last 1, 7, 30 or 90 days up to the newest reading.
const PRESET_DAYS = [1, 7, 30, 90]

const {
  data: meta,
  error: metaError,
  isFetching: metaFetching,
  refetch: refetchMeta,
} = useMeta()
const { state, ids, maxLines, range, bucket, update } = useChartState()
const colors = useLineColors(() => ids.value)

const query = computed(() =>
  ids.value.length > 0 && range.value && bucket.value
    ? {
        ids: ids.value,
        from: new Date(range.value.from).toISOString(),
        to: new Date(range.value.to).toISOString(),
        bucket: bucket.value,
      }
    : undefined,
)
const { data: chart, error, isFetching, isPlaceholderData, refetch } = useVoltageChart(query)

const loading = computed(() => isFetching.value || (!meta.value && metaFetching.value))

// Whether the chart shows the last days up to the newest reading, whenever the link is opened.
const following = computed(() => state.value.days !== undefined)

// The days of the first and the newest reading.
const readings = computed(() => {
  const first = meta.value?.firstReadingAt
  const last = meta.value?.lastReadingAt
  return first && last
    ? { first: toDay(Date.parse(first)), last: toDay(Date.parse(last)) }
    : undefined
})

// The preset whose days the chart shows, if any.
const activePreset = computed(() => {
  const current = range.value
  const last = meta.value?.lastReadingAt
  if (!current || !last) return undefined
  return PRESET_DAYS.find((days) => {
    const preset = lastDays(days, last)
    return preset.from === current.from && preset.to === current.to
  })
})

function choosePreset(days: number) {
  const last = meta.value?.lastReadingAt
  if (!last) return
  if (following.value) {
    update({ days })
  } else {
    const preset = lastDays(days, last)
    update({ from: toDay(preset.from), to: toDay(preset.to) })
  }
}

// The date picker works with local dates. The chart's days are the UTC days with the same dates.
const firstDay = computed(() =>
  meta.value?.firstReadingAt ? localDate(Date.parse(meta.value.firstReadingAt)) : undefined,
)
const lastDay = computed(() =>
  meta.value?.lastReadingAt ? localDate(Date.parse(meta.value.lastReadingAt)) : undefined,
)
const pickedDays = computed(() => {
  const current = range.value
  if (!current) return []
  const first = localDate(current.from)
  return current.to - current.from === DAY_MS ? [first] : [first, localDate(current.to - DAY_MS)]
})

// Picked days are a fixed range, so the chart stops following new readings.
function pickDays(value: unknown) {
  const dates = (Array.isArray(value) ? value : [value]).filter(
    (date): date is Date => date instanceof Date,
  )
  const first = dates[0]
  const last = dates.at(-1)
  if (!first || !last) return
  update({ from: toDay(utcDate(first)), to: toDay(utcDate(last) + DAY_MS), days: undefined })
}

function localDate(time: number): Date {
  const date = new Date(time)
  return new Date(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate())
}

function utcDate(date: Date): number {
  return Date.UTC(date.getFullYear(), date.getMonth(), date.getDate())
}

// On, the link keeps the number of days and moves with the newest reading. Off, it keeps the days shown now.
function follow(on: boolean | null) {
  const current = range.value
  if (!current) return
  update(
    on
      ? { days: Math.round((current.to - current.from) / DAY_MS), from: undefined, to: undefined }
      : { days: undefined, from: toDay(current.from), to: toDay(current.to) },
  )
}

// Hours only while the range has no more of them than a line may have points.
const hoursAllowed = computed(
  () => !!range.value && !!meta.value && hoursFit(range.value, meta.value.limits.maxPointsPerLine),
)
function chooseBucket(value: unknown) {
  if (value === VoltageBucket.Hour || value === VoltageBucket.Day) update({ bucket: value })
}

// The names come with the chart. The API sends no series for an id that matches no transformer.
function chipName(id: number): string {
  const line = chart.value?.series.find((series) => series.transformerId === id)
  if (line) return line.name ?? `#${id}`
  return chart.value && !isPlaceholderData.value ? `#${id} (not found)` : `#${id}`
}

function deselect(id: number) {
  update({ ids: ids.value.filter((selected) => selected !== id) })
}

const noReadings = computed(
  () =>
    !!chart.value &&
    !isPlaceholderData.value &&
    chart.value.series.every((line) => line.points.length === 0),
)
</script>

<template>
  <v-card variant="outlined">
    <v-card-text>
      <div class="d-flex flex-wrap align-center ga-4">
        <v-btn-toggle
          :model-value="activePreset"
          :disabled="!readings"
          density="compact"
          variant="outlined"
          divided
        >
          <v-btn v-for="days in PRESET_DAYS" :key="days" :value="days" @click="choosePreset(days)">
            {{ days === 1 ? '1 day' : `${days} days` }}
          </v-btn>
        </v-btn-toggle>
        <v-date-input
          :model-value="pickedDays"
          :min="firstDay"
          :max="lastDay"
          :hide-actions="false"
          :disabled="!readings"
          multiple="range"
          label="Days (UTC)"
          density="compact"
          hide-details
          max-width="20rem"
          @update:model-value="pickDays"
        />
        <v-checkbox
          :model-value="following"
          :disabled="!range"
          label="Follow new readings"
          density="compact"
          hide-details
          @update:model-value="follow"
        />
        <v-btn-toggle
          :model-value="bucket"
          :disabled="!range"
          density="compact"
          variant="outlined"
          divided
          @update:model-value="chooseBucket"
        >
          <v-btn :value="VoltageBucket.Hour" :disabled="!hoursAllowed">Hour</v-btn>
          <v-btn :value="VoltageBucket.Day">Day</v-btn>
        </v-btn-toggle>
      </div>
      <p v-if="readings" class="text-caption text-medium-emphasis mt-2">
        Days and times are UTC. Readings from {{ readings.first }} to {{ readings.last }}.
      </p>

      <!-- The legend: a chip per line, which also takes the transformer off the chart. -->
      <div v-if="ids.length > 0" class="d-flex flex-wrap align-center ga-2 mt-3">
        <v-chip v-for="id in ids" :key="id" closable size="small" @click:close="deselect(id)">
          <template #prepend>
            <span class="line-key" :style="{ backgroundColor: colors.get(id) }" />
          </template>
          {{ chipName(id) }}
        </v-chip>
        <v-btn variant="text" size="small" @click="update({ ids: [] })">Clear</v-btn>
        <!-- The table's other checkboxes are off now: this says why. -->
        <span v-if="ids.length >= maxLines" class="text-caption text-medium-emphasis">
          At most {{ maxLines }} lines: remove one to add another.
        </span>
      </div>

      <!-- An error stands where the chart would be, so the frame keeps its size. -->
      <div class="chart-area mt-4">
        <v-progress-linear :active="loading" indeterminate absolute />
        <div v-if="metaError && !meta" class="chart-message">
          <v-alert
            type="error"
            variant="tonal"
            class="text-start"
            max-width="40rem"
            title="The days with readings could not be loaded."
          >
            <div v-for="message in errorMessages(metaError)" :key="message">{{ message }}</div>
            <template #append>
              <v-btn variant="text" @click="refetchMeta()">Try again</v-btn>
            </template>
          </v-alert>
        </div>
        <div v-else-if="meta?.lastReadingAt === null" class="chart-message">
          No readings have been imported yet.
        </div>
        <div v-else-if="meta && ids.length === 0" class="chart-message">
          Select up to {{ maxLines }} transformers in the table below to compare their voltage.
        </div>
        <div v-else-if="error" class="chart-message">
          <v-alert
            type="error"
            variant="tonal"
            class="text-start"
            max-width="40rem"
            title="The chart could not be loaded."
          >
            <div v-for="message in errorMessages(error)" :key="message">{{ message }}</div>
            <template #append>
              <v-btn variant="text" @click="refetch()">Try again</v-btn>
            </template>
          </v-alert>
        </div>
        <template v-else-if="ids.length > 0">
          <!-- While the next chart loads, the last one stays, dimmed. -->
          <VoltageLineChart
            :chart="chart"
            :colors="colors"
            :class="{ dimmed: isPlaceholderData }"
          />
          <div v-if="noReadings" class="chart-message">
            The selected transformers have no readings in these days.
          </div>
        </template>
      </div>
    </v-card-text>
  </v-card>
</template>

<style scoped>
/* The same height in every state, so the page does not jump when the chart arrives. */
.chart-area {
  position: relative;
  height: 400px;
}

.chart-message {
  position: absolute;
  inset: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  text-align: center;
}

.dimmed {
  opacity: 0.5;
}

.line-key {
  display: inline-block;
  width: 14px;
  height: 3px;
  border-radius: 2px;
  margin-right: 6px;
}
</style>
