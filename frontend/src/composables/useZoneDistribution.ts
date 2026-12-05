import { computed, toValue, type MaybeRefOrGetter } from 'vue'
import { storeToRefs } from 'pinia'
import { useActivityStore } from '../stores/activity'
import { estimateZonesFromHR, HR_ZONE_DEFS } from '../utils/calculations'
import { isoDateOffset } from '../utils/date'
import type { Sport } from '../types/garmin'

export interface ZoneSlice { zone: string; pct: number; hours: number; color: string }

export function useZoneDistribution(windowDays: MaybeRefOrGetter<number> = 30, sport: MaybeRefOrGetter<Sport | 'all'> = 'all') {
  const { activities, settings } = storeToRefs(useActivityStore())
  return computed(() => {
    const cutoff = isoDateOffset(toValue(windowDays))
    const sp = toValue(sport)
    const recent = activities.value.filter(a => a.startTime.slice(0, 10) >= cutoff && (sp === 'all' || a.sport === sp))
    const totals = [0, 0, 0, 0, 0]
    for (const a of recent) {
      estimateZonesFromHR(a.avgHR, a.duration, settings.value.maxHR).forEach(z => { totals[z.zone - 1] += z.seconds / 3600 })
    }
    const total = totals.reduce((s, v) => s + v, 0) || 1
    const slices: ZoneSlice[] = HR_ZONE_DEFS.map((z, i) => ({ zone: z.name, pct: Math.round((totals[i] / total) * 100), hours: +totals[i].toFixed(2), color: z.color }))
    return { slices, isAerobicFocused: slices[0].pct + slices[1].pct >= 60 }
  })
}
