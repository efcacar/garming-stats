import { computed } from 'vue'
import { storeToRefs } from 'pinia'
import { useActivityStore } from '../stores/activity'
import { estimateTSS } from '../utils/calculations'
import { startOfWeek } from '../utils/date'
import type { ActivitySummary, UserSettings } from '../types/garmin'

export interface WeekTotals {
  count: number
  distance: number // km
  duration: number // seconds
  tss: number
  elevation: number // m
  calories: number
  averageHR: number
}

function sumWeek(acts: ActivitySummary[], settings: UserSettings): WeekTotals {
  const withHR = acts.filter(a => a.avgHR > 0)
  const hrDuration = withHR.reduce((s, a) => s + a.duration, 0)
  return {
    count: acts.length,
    distance: acts.reduce((s, a) => s + a.distance, 0),
    duration: acts.reduce((s, a) => s + a.duration, 0),
    tss: acts.reduce((s, a) => s + estimateTSS(a, settings), 0),
    elevation: acts.reduce((s, a) => s + (a.elevationGain ?? 0), 0),
    calories: acts.reduce((s, a) => s + (a.calories ?? 0), 0),
    averageHR: hrDuration > 0 ? withHR.reduce((s, a) => s + a.avgHR * a.duration, 0) / hrDuration : 0,
  }
}

export function useWeekComparison() {
  const { activities, settings } = storeToRefs(useActivityStore())
  const thisWeek = computed(() => {
    const mon = startOfWeek()
    return activities.value.filter(a => new Date(a.startTime) >= mon)
  })
  const lastWeek = computed(() => {
    const mon = startOfWeek(1)
    const sameTimeLastWeek = new Date()
    sameTimeLastWeek.setDate(sameTimeLastWeek.getDate() - 7)
    return activities.value.filter(a => {
      const t = new Date(a.startTime)
      return t >= mon && t <= sameTimeLastWeek
    })
  })
  const current = computed(() => sumWeek(thisWeek.value, settings.value))
  const previous = computed(() => sumWeek(lastWeek.value, settings.value))
  return { thisWeek, lastWeek, current, previous }
}
