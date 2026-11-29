import { useMemo } from 'react'
import { useActivityStore } from '../stores/activityStore'
import { estimateTSS } from '../utils/calculations'
import { startOfWeek } from '../utils/date'
import type { ActivitySummary } from '../types/garmin'

export interface WeekTotals {
  count: number
  distance: number   // km
  duration: number   // seconds
  tss: number
  elevation: number  // m
  calories: number
  averageHR: number
}

export interface WeekComparisonData {
  thisWeek: ActivitySummary[]
  lastWeek: ActivitySummary[]
  current: WeekTotals
  previous: WeekTotals
}

function sumWeek(acts: ActivitySummary[], settings: ReturnType<typeof useActivityStore.getState>['settings']): WeekTotals {
  const withHR = acts.filter(a => a.avgHR > 0)
  const hrDuration = withHR.reduce((s, a) => s + a.duration, 0)
  return {
    count: acts.length,
    distance: acts.reduce((s, a) => s + a.distance, 0),
    duration: acts.reduce((s, a) => s + a.duration, 0),
    tss: acts.reduce((s, a) => s + estimateTSS(a, settings), 0),
    elevation: acts.reduce((s, a) => s + (a.elevationGain ?? 0), 0),
    calories: acts.reduce((s, a) => s + (a.calories ?? 0), 0),
    averageHR: hrDuration > 0
      ? withHR.reduce((s, a) => s + a.avgHR * a.duration, 0) / hrDuration
      : 0,
  }
}

export function useWeekComparison(): WeekComparisonData {
  const activities = useActivityStore(s => s.activities)
  const settings = useActivityStore(s => s.settings)

  const thisWeek = useMemo(() => {
    const mon = startOfWeek()
    return activities.filter(a => new Date(a.startTime) >= mon)
  }, [activities])

  const lastWeek = useMemo(() => {
    const mon = startOfWeek(1)
    const sameTimeLastWeek = new Date()
    sameTimeLastWeek.setDate(sameTimeLastWeek.getDate() - 7)
    return activities.filter(a => {
      const t = new Date(a.startTime)
      return t >= mon && t <= sameTimeLastWeek
    })
  }, [activities])

  const current = useMemo(() => sumWeek(thisWeek, settings), [thisWeek, settings])
  const previous = useMemo(() => sumWeek(lastWeek, settings), [lastWeek, settings])

  return { thisWeek, lastWeek, current, previous }
}
