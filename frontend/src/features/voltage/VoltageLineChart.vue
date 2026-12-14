<script setup lang="ts">
import { computed } from 'vue'
import VChart from 'vue-echarts'
import { VoltageBucket, type VoltageChart } from '@/api/generated'
// Registers the parts of ECharts the chart uses. Only this component imports it, so they come with this
// component's file.
import '@/plugins/echarts'
import type { ChartOption } from '@/plugins/echarts'
import { DAY_MS, HOUR_MS } from './chartQuery'
import { lineData } from './lineData'

const props = defineProps<{
  /** The chart from the API; undefined while the first one loads. */
  chart?: VoltageChart
  /** The color of each transformer's line. */
  colors: Map<number, string>
}>()

const option = computed<ChartOption>(() => {
  const chart = props.chart
  if (!chart) return {}
  const step = chart.bucket === VoltageBucket.Day ? DAY_MS : HOUR_MS
  return {
    // The API's buckets are UTC hours and days, so the axis and the tooltip show UTC: everyone who opens the
    // link sees the same times.
    useUTC: true,
    grid: { left: 64, right: 24, top: 32, bottom: 32 },
    // ECharts' own tooltip escapes the names, which come from the imported file.
    tooltip: { trigger: 'axis', valueFormatter: formatVoltage },
    // The whole range asked for, also where the lines have no readings. The pointer's label is also the
    // tooltip's heading.
    xAxis: {
      type: 'time',
      min: Date.parse(chart.from),
      max: Date.parse(chart.to) - step,
      axisPointer: { label: { formatter: ({ value }) => bucketName(Number(value), chart.bucket) } },
    },
    // Not from 0: the voltages lie close together, around 34 kV.
    yAxis: { type: 'value', scale: true, name: 'V' },
    series: chart.series.map((line) => ({
      type: 'line',
      name: line.name ?? `#${line.transformerId}`,
      color: props.colors.get(line.transformerId),
      // No dots on the line; only a point without neighbors gets one (see lineData).
      symbol: 'none',
      symbolSize: 8,
      lineStyle: { width: 2 },
      data: lineData(line.points, step),
    })),
  }
})

// The bucket under the pointer: '2026-09-27 06:00 UTC', or 'Average of 2026-09-27' for a day. ECharts' own
// heading shows the start of the bucket to the second, '2026-09-27 00:00:00' also for a day.
function bucketName(time: number, bucket: VoltageBucket): string {
  const iso = new Date(time).toISOString()
  return bucket === VoltageBucket.Day
    ? `Average of ${iso.slice(0, 10)}`
    : `${iso.slice(0, 10)} ${iso.slice(11, 16)} UTC`
}

// A gap in the line has no value.
function formatVoltage(value: unknown): string {
  return typeof value === 'number' ? `${Math.round(value).toLocaleString()} V` : '–'
}
</script>

<template>
  <VChart :option="option" autoresize class="voltage-line-chart" />
</template>

<style scoped>
.voltage-line-chart {
  height: 100%;
}
</style>
