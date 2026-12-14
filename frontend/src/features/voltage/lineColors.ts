import { ref, watch } from 'vue'

/**
 * The colors of the lines, in this order. These eight stay apart, also for color-blind readers: each lies in
 * the same band of lightness, none reads as gray, and neighbors differ enough under simulated protanopia and
 * deuteranopia. The palettes of nine and ten colors that were tried failed these checks, so the chart has at
 * most eight lines.
 */
export const LINE_COLORS = [
  '#257de0',
  '#f47230',
  '#00b894',
  '#f2a600',
  '#ee7fac',
  '#008a17',
  '#6a4ce2',
  '#ec4647',
] as const

/**
 * A color for each selected transformer. A transformer keeps its color while it stays selected, and a newly
 * selected one takes the first free color. A link opens with the colors in the order of its ids.
 */
export function useLineColors(ids: () => number[]) {
  const colors = ref(new Map<number, string>())
  watch(
    ids,
    (selected) => {
      const kept = new Map([...colors.value].filter(([id]) => selected.includes(id)))
      const used = new Set(kept.values())
      const free = LINE_COLORS.filter((color) => !used.has(color))
      for (const id of selected) if (!kept.has(id)) kept.set(id, free.shift() ?? LINE_COLORS[0])
      colors.value = kept
    },
    { immediate: true },
  )
  return colors
}
