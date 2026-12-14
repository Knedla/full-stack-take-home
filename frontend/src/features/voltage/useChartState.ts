import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useMeta } from '@/features/meta/useMeta'
import { LINE_COLORS } from './lineColors'
import {
  bucketOf,
  rangeOf,
  readChartQuery,
  toChartQuery,
  toDay,
  type ChartState,
} from './chartQuery'

/**
 * The chart's state in the URL, which the chart and the table's checkboxes share: the selected transformers,
 * the days and the bucket the chart shows, and update(), which puts a change into the URL.
 */
export function useChartState() {
  const route = useRoute()
  const router = useRouter()
  const { data: meta } = useMeta()

  const state = computed(() => readChartQuery(route.query))

  // One color per line, so no more lines than colors, even where the API allows more. 0 until the limits
  // are known.
  const maxLines = computed(() =>
    meta.value ? Math.min(meta.value.limits.maxTransformers, LINE_COLORS.length) : 0,
  )

  // A link typed by hand may hold more ids: the chart takes the first ones.
  const ids = computed(() => state.value.ids.slice(0, maxLines.value))

  const range = computed(() => rangeOf(state.value, meta.value?.lastReadingAt))

  const bucket = computed(() =>
    range.value && meta.value
      ? bucketOf(state.value, range.value, meta.value.limits.maxPointsPerLine)
      : undefined,
  )

  // Puts a change into the URL and keeps its other parameters, the table's too.
  function update(change: Partial<ChartState>) {
    const next: ChartState = { ...state.value, ...change }
    // A link with more ids than the chart shows keeps only the shown ones. Until the limit is known, all stay.
    if (maxLines.value > 0) next.ids = next.ids.slice(0, maxLines.value)
    // Without a range in the URL the chart shows the last days with readings. The first change writes those
    // days into the URL, so a copied link keeps showing them.
    if (next.days === undefined && next.from === undefined && range.value) {
      next.from = toDay(range.value.from)
      next.to = toDay(range.value.to)
    }
    router.push({ query: { ...route.query, ...toChartQuery(next) } })
  }

  return { state, ids, maxLines, range, bucket, update }
}
