import { computed, toValue, type MaybeRefOrGetter } from 'vue'
import { storeToRefs } from 'pinia'
import { useActivityStore } from '../stores/activity'
import { aggregateByWeek } from '../utils/calculations'

export interface WeekLoadPoint {
  week: string
  tss: number
  rampPct: number
  riskLevel: 'ok' | 'warn' | 'high'
}

export function useWeeklyLoad(windowWeeks: MaybeRefOrGetter<number> = 16) {
  const { activities, settings } = storeToRefs(useActivityStore())
  return computed<WeekLoadPoint[]>(() => {
    const weeks = aggregateByWeek(activities.value, settings.value).slice(-toValue(windowWeeks))
    return weeks.map((w, i) => {
      const prevTSS = weeks[i - 1]?.totalTSS ?? w.totalTSS
      const rampPct = prevTSS > 0 ? ((w.totalTSS - prevTSS) / prevTSS) * 100 : 0
      const riskLevel = rampPct > 15 ? 'high' : rampPct > 8 ? 'warn' : 'ok'
      return { week: w.weekStart.slice(5), tss: Math.round(w.totalTSS), rampPct: +rampPct.toFixed(0), riskLevel }
    })
  })
}
