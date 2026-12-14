import type { LocationQuery, LocationQueryRaw } from 'vue-router'
import { VoltageBucket } from '@/api/generated'
import { all, first, knownValue, positiveInteger } from '@/router/queryValues'

// An hour and a day in milliseconds. In UTC every day has 24 hours.
export const HOUR_MS = 60 * 60 * 1000
export const DAY_MS = 24 * HOUR_MS

// How many days the chart shows when the URL gives no range: the last week of readings.
const DEFAULT_DAYS = 7

/** What the voltage chart shows: held in the page's URL, next to the table's state. */
export interface ChartState {
  /** The selected transformers, in the order they were chosen. */
  ids: number[]
  /**
   * A fixed range of UTC days, e.g. '2026-09-23': from the first day up to `to`, which is left out, like `to`
   * of the API. A link with it shows the same days to everyone.
   */
  from?: string
  to?: string
  /** Instead of a fixed range: this many days up to the newest reading, whenever the link is opened. */
  days?: number
  /** Hour or day buckets, if chosen. Without it the chart takes hours when they fit. */
  bucket?: VoltageBucket
}

/** UTC days as times in milliseconds: from the start of the first day up to `to`, which is left out. */
export interface DayRange {
  from: number
  to: number
}

/**
 * The chart state of a URL query. A value the chart does not know gives the default; a fixed range counts only
 * with both days, the first before the second.
 */
export function readChartQuery(query: LocationQuery): ChartState {
  const from = utcDay(first(query.from))
  const to = utcDay(first(query.to))
  const fixed = from !== undefined && to !== undefined && from < to
  return {
    // Each id once: one line each.
    ids: [
      ...new Set(
        all(query.ids)
          .map(positiveInteger)
          .filter((id) => id !== undefined),
      ),
    ],
    from: fixed ? from : undefined,
    to: fixed ? to : undefined,
    days: fixed ? undefined : positiveInteger(first(query.days)),
    bucket: knownValue(VoltageBucket, first(query.bucket)),
  }
}

/** The URL query of a chart state. */
export function toChartQuery(state: ChartState): LocationQueryRaw {
  return {
    ids: state.ids,
    from: state.from,
    to: state.to,
    days: state.days,
    bucket: state.bucket,
  }
}

/** The days the chart shows: the fixed range, or the last days up to the newest reading. */
export function rangeOf(
  state: ChartState,
  lastReadingAt: string | null | undefined,
): DayRange | undefined {
  if (state.from !== undefined && state.to !== undefined)
    return { from: startOf(state.from), to: startOf(state.to) }
  return lastReadingAt ? lastDays(state.days ?? DEFAULT_DAYS, lastReadingAt) : undefined
}

/** The last `days` UTC days, up to the end of the day of the newest reading. */
export function lastDays(days: number, lastReadingAt: string): DayRange {
  const to = dayOf(Date.parse(lastReadingAt)) + DAY_MS
  return { from: to - days * DAY_MS, to }
}

/** Whether an hour chart of the range stays within the API's limit of points per line. */
export function hoursFit(range: DayRange, maxPointsPerLine: number): boolean {
  return (range.to - range.from) / HOUR_MS <= maxPointsPerLine
}

/** The chosen bucket, or hours when they fit. Hours that do not fit become days: the API allows no more. */
export function bucketOf(
  state: ChartState,
  range: DayRange,
  maxPointsPerLine: number,
): VoltageBucket {
  return state.bucket !== VoltageBucket.Day && hoursFit(range, maxPointsPerLine)
    ? VoltageBucket.Hour
    : VoltageBucket.Day
}

/** The UTC day of a time, as the URL writes it: '2026-09-23'. */
export function toDay(time: number): string {
  return new Date(time).toISOString().slice(0, 10)
}

/** The start of a UTC day written like '2026-09-23', in milliseconds. */
export function startOf(day: string): number {
  return Date.parse(`${day}T00:00:00Z`)
}

// The start of the UTC day a time falls on.
function dayOf(time: number): number {
  return Math.floor(time / DAY_MS) * DAY_MS
}

// A UTC day written like '2026-09-23'. Anything else, also a day that does not exist like '2026-02-30', gives
// undefined.
function utcDay(value: string | undefined): string | undefined {
  if (value === undefined || !/^\d{4}-\d{2}-\d{2}$/.test(value)) return undefined
  const time = startOf(value)
  return !Number.isNaN(time) && toDay(time) === value ? value : undefined
}
