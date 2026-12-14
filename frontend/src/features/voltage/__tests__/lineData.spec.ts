import { expect, it } from 'vitest'
import type { VoltagePoint } from '@/api/generated'
import { HOUR_MS } from '../chartQuery'
import { lineData } from '../lineData'

// An hour of the API's hour chart: one reading, so the average, minimum and maximum are that reading.
function hour(time: string, avg: number): VoltagePoint {
  return { time, avg, min: avg, max: avg, count: 1 }
}

it('breaks the line where an hour has no reading', () => {
  const points = [
    hour('2026-09-27T05:00:00Z', 34000),
    hour('2026-09-27T06:00:00Z', 34100),
    // No reading at 07:00.
    hour('2026-09-27T08:00:00Z', 34200),
    // None at 09:00.
    hour('2026-09-27T10:00:00Z', 34300),
    hour('2026-09-27T11:00:00Z', 34400),
  ]
  expect(lineData(points, HOUR_MS)).toEqual([
    [Date.parse('2026-09-27T05:00:00Z'), 34000],
    [Date.parse('2026-09-27T06:00:00Z'), 34100],
    // The missing hour ends the line, so 06:00 is not joined to 08:00.
    [Date.parse('2026-09-27T07:00:00Z'), null],
    // 08:00 has no neighbor on either side, so it is drawn as a dot.
    { value: [Date.parse('2026-09-27T08:00:00Z'), 34200], symbol: 'circle' },
    [Date.parse('2026-09-27T09:00:00Z'), null],
    [Date.parse('2026-09-27T10:00:00Z'), 34300],
    [Date.parse('2026-09-27T11:00:00Z'), 34400],
  ])
})
