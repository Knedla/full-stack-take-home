import type { LocationQueryValue } from 'vue-router'

/** A query parameter as vue-router gives it: once, repeated, or not there. */
export type QueryValue = LocationQueryValue | LocationQueryValue[] | undefined

/** The value if the generated enum object has it, e.g. 'Name' of TransformerSort; else undefined. */
export function knownValue<T extends string>(
  values: Record<string, T>,
  value: string | undefined,
): T | undefined {
  return Object.values(values).find((known) => known === value)
}

/** A parameter the URL gives once. When it repeats, the first value counts. */
export function first(value: QueryValue): string | undefined {
  return (Array.isArray(value) ? value[0] : value) ?? undefined
}

/** A parameter the URL may repeat, e.g. ?health=Poor&health=Critical. Empty values are left out. */
export function all(value: QueryValue): string[] {
  return (Array.isArray(value) ? value : [value]).filter((item): item is string => !!item)
}

/** A whole number from 1, written in digits: '2', but not '0', '2.5' or '1e3'. */
export function positiveInteger(value: string | undefined): number | undefined {
  return value !== undefined && /^[1-9]\d*$/.test(value) ? Number(value) : undefined
}
