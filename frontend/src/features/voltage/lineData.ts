import type { LineSeriesOption } from 'echarts/charts'
import type { VoltagePoint } from '@/api/generated'

type LineData = NonNullable<LineSeriesOption['data']>

/**
 * A line's points for the chart: [start of the bucket in milliseconds, average voltage].
 *
 * The API leaves out a bucket without readings. After a point whose next bucket is missing comes a null, so
 * the line breaks there instead of joining its two sides. A point with no neighbor on either side would draw
 * no line at all, so it gets a dot.
 */
export function lineData(points: VoltagePoint[], stepMs: number): LineData {
  const times = points.map((point) => Date.parse(point.time))
  const data: LineData = []
  points.forEach((point, index) => {
    const time = Date.parse(point.time)
    const previous = times[index - 1]
    const next = times[index + 1]
    const joinsPrevious = previous !== undefined && time - previous === stepMs
    const joinsNext = next !== undefined && next - time === stepMs
    const value: [number, number] = [time, point.avg]
    data.push(joinsPrevious || joinsNext ? value : { value, symbol: 'circle' })
    if (next !== undefined && !joinsNext) data.push([time + stepMs, null])
  })
  return data
}
