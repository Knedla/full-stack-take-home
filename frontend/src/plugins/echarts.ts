import { use, type ComposeOption } from 'echarts/core'
import { LineChart, type LineSeriesOption } from 'echarts/charts'
import {
  GridComponent,
  TooltipComponent,
  type GridComponentOption,
  type TooltipComponentOption,
} from 'echarts/components'
import { CanvasRenderer } from 'echarts/renderers'

// Only the parts of ECharts the voltage chart uses go into the bundle: the line series, the grid with its axes,
// the tooltip and the canvas renderer. All of ECharts would be 367 instead of 170 kB gzip.
// Only the chart component imports this file, so ECharts stays out of the page's main file.
use([LineChart, GridComponent, TooltipComponent, CanvasRenderer])

/** A chart option that may use only the parts registered above. */
export type ChartOption = ComposeOption<
  LineSeriesOption | GridComponentOption | TooltipComponentOption
>
