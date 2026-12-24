import { computed } from 'vue'
import { storeToRefs } from 'pinia'
import { useActivityStore } from '../stores/activity'
import type { ActivitySummary, Sport } from '../types/garmin'

const MS_DAY = 86_400_000
const EARTH_KM = 40_075
const MARATHON_KM = 42.195
const EVEREST_M = 8_849

export interface SportTotal { sport: Sport; count: number; seconds: number; km: number; share: number }
export type TimeOfDay = 'morning' | 'afternoon' | 'night'

const dayNumber = (iso: string) => Math.round(Date.UTC(+iso.slice(0, 4), +iso.slice(5, 7) - 1, +iso.slice(8, 10)) / MS_DAY)
const dayIso = (n: number) => new Date(n * MS_DAY).toISOString().slice(0, 10)
const hours = (s: number) => s / 3600
const weekStart = (iso: string) => { const n = dayNumber(iso); return n - ((new Date(n * MS_DAY).getUTCDay() + 6) % 7) }

function totals(list: ActivitySummary[]) {
  return {
    count: list.length,
    seconds: list.reduce((s, a) => s + (a.duration || 0), 0),
    km: list.reduce((s, a) => s + (a.distance || 0), 0),
    elevation: list.reduce((s, a) => s + (a.elevationGain || 0), 0),
    calories: list.reduce((s, a) => s + (a.calories || 0), 0),
  }
}

function groupBySport(list: ActivitySummary[]) {
  const groups: Record<string, ActivitySummary[]> = {}
  for (const a of list) (groups[a.sport] ??= []).push(a)
  return groups
}

/** Everything the yearly Wrapped shows, computed from the activities already in the store. */
export function useWrapped(year: number) {
  const { activities, sleep, weight } = storeToRefs(useActivityStore())

  return computed(() => {
    const y = String(year)
    const mine = activities.value.filter(a => a.startTime.startsWith(y))
    if (!mine.length) return null
    const total = totals(mine)
    const days = [...new Set(mine.map(a => a.startTime.slice(0, 10)))].map(dayNumber).sort((a, b) => a - b)

    const bySport: SportTotal[] = Object.entries(groupBySport(mine))
      .map(([sport, list]) => { const s = totals(list); return { sport: sport as Sport, count: s.count, seconds: s.seconds, km: s.km, share: total.seconds ? s.seconds / total.seconds : 0 } })
      .sort((a, b) => b.seconds - a.seconds)

    const monthSeconds = Array.from({ length: 12 }, () => 0)
    for (const a of mine) monthSeconds[+a.startTime.slice(5, 7) - 1] += a.duration || 0
    const bestMonth = monthSeconds.indexOf(Math.max(...monthSeconds))

    const weekdayCount = Array.from({ length: 7 }, () => 0) // 0 = Monday
    const tod: Record<TimeOfDay, number> = { morning: 0, afternoon: 0, night: 0 }
    for (const a of mine) {
      const d = new Date(+a.startTime.slice(0, 4), +a.startTime.slice(5, 7) - 1, +a.startTime.slice(8, 10))
      weekdayCount[(d.getDay() + 6) % 7]++
      const h = +a.startTime.slice(11, 13)
      tod[h < 12 ? 'morning' : h < 18 ? 'afternoon' : 'night']++
    }
    const favWeekday = weekdayCount.indexOf(Math.max(...weekdayCount))
    const favTime = (Object.entries(tod) as [TimeOfDay, number][]).sort((a, b) => b[1] - a[1])[0]

    let best = { len: 0, start: 0 }, run = { len: 0, start: 0 }
    days.forEach((d, i) => {
      run = i > 0 && d === days[i - 1] + 1 ? { len: run.len + 1, start: run.start } : { len: 1, start: d }
      if (run.len > best.len) best = { ...run }
    })

    const longest = mine.reduce((b, a) => (a.duration > b.duration ? a : b))
    const climb = mine.reduce((b, a) => ((a.elevationGain || 0) > (b.elevationGain || 0) ? a : b))
    const runs = mine.filter(a => a.sport === 'running' && a.distance > 0)
    const rides = mine.filter(a => a.sport === 'cycling' && a.distance > 0)
    const runKm = runs.reduce((s, a) => s + a.distance, 0)
    const runSec = runs.reduce((s, a) => s + a.duration, 0)
    const rideKm = rides.reduce((s, a) => s + a.distance, 0)
    const rideSec = rides.reduce((s, a) => s + a.duration, 0)
    const fastest = runs.filter(a => a.distance >= 5 && a.avgPace).reduce<ActivitySummary | null>((b, a) => (!b || a.avgPace! < b.avgPace! ? a : b), null)

    // Busiest week (Monday to Sunday), by time trained.
    const weeks = new Map<number, { seconds: number; km: number; count: number }>()
    for (const a of mine) {
      const k = weekStart(a.startTime.slice(0, 10))
      const w = weeks.get(k) ?? { seconds: 0, km: 0, count: 0 }
      w.seconds += a.duration || 0; w.km += a.distance || 0; w.count++
      weeks.set(k, w)
    }
    const [bestWeekStart, bestWeek] = [...weeks.entries()].sort((a, b) => b[1].seconds - a[1].seconds)[0]
    const now = new Date()
    const daysElapsed = year === now.getFullYear() ? Math.max(1, Math.round((Date.UTC(year, now.getMonth(), now.getDate()) - Date.UTC(year, 0, 0)) / MS_DAY)) : (year % 4 === 0 ? 366 : 365)
    const weeksElapsed = daysElapsed / 7

    const withHr = mine.filter(a => a.avgHR > 0 && a.duration > 0)
    const hrSeconds = withHr.reduce((s, a) => s + a.duration, 0)
    const maxHrAct = mine.reduce<ActivitySummary | null>((b, a) => (a.maxHR > (b?.maxHR ?? 0) ? a : b), null)
    const vo2 = mine.filter(a => a.vo2max).sort((a, b) => a.startTime.localeCompare(b.startTime))

    const nights = sleep.value.filter(n => n.date.startsWith(y) && n.durationSeconds > 0)
    const scored = nights.filter(n => n.score)
    const bestNight = scored.reduce<(typeof nights)[number] | null>((b, n) => (n.score! > (b?.score ?? 0) ? n : b), null)
    const resting = nights.filter(n => n.restingHR)
    const weights = weight.value.filter(e => e.date.startsWith(y) && e.weightKg > 0).sort((a, b) => a.date.localeCompare(b.date))

    const prev = totals(activities.value.filter(a => a.startTime.startsWith(String(year - 1))))

    return {
      year, ...total, hours: hours(total.seconds), activeDays: days.length,
      daysPct: Math.round((days.length / (year % 4 === 0 ? 366 : 365)) * 100),
      earthPct: (total.km / EARTH_KM) * 100, marathons: total.km / MARATHON_KM, everests: total.elevation / EVEREST_M,
      bySport, topSport: bySport[0], bestMonth, bestMonthHours: hours(monthSeconds[bestMonth]),
      monthHours: monthSeconds.map(hours),
      favWeekday, favTime: favTime[0], favTimePct: Math.round((favTime[1] / mine.length) * 100),
      streak: best.len, streakFrom: dayIso(best.start), streakTo: dayIso(best.start + best.len - 1),
      longest, climb,
      perWeek: { count: mine.length / weeksElapsed, hours: hours(total.seconds) / weeksElapsed },
      bestWeek: { from: dayIso(bestWeekStart), to: dayIso(bestWeekStart + 6), hours: hours(bestWeek.seconds), km: bestWeek.km, count: bestWeek.count },
      tss: mine.reduce((s, a) => s + (a.tss || 0), 0),
      heart: hrSeconds ? { avg: Math.round(withHr.reduce((s, a) => s + a.avgHR * a.duration, 0) / hrSeconds), max: maxHrAct && maxHrAct.maxHR > 0 ? { bpm: Math.round(maxHrAct.maxHR), date: maxHrAct.startTime.slice(0, 10), title: maxHrAct.title } : null } : null,
      vo2max: vo2.length >= 2 ? { first: vo2[0].vo2max!, last: vo2.at(-1)!.vo2max! } : null,
      sleep: nights.length >= 10 ? {
        nights: nights.length, hours: hours(nights.reduce((s, n) => s + n.durationSeconds, 0) / nights.length),
        score: scored.length ? Math.round(scored.reduce((s, n) => s + n.score!, 0) / scored.length) : null,
        restingHR: resting.length ? Math.round(resting.reduce((s, n) => s + n.restingHR!, 0) / resting.length) : null,
        best: bestNight ? { score: bestNight.score!, date: bestNight.date } : null,
      } : null,
      body: weights.length >= 2 ? { first: weights[0].weightKg, last: weights.at(-1)!.weightKg } : null,
      running: runs.length ? { count: runs.length, km: runKm, pace: runKm ? runSec / runKm : null, fastest, longest: runs.reduce((b, a) => (a.distance > b.distance ? a : b)), tenK: runs.filter(a => a.distance >= 10).length } : null,
      cycling: rides.length ? { count: rides.length, km: rideKm, speed: rideSec ? rideKm / hours(rideSec) : null } : null,
      prev: prev.count ? { year: year - 1, km: prev.km, hours: hours(prev.seconds), count: prev.count } : null,
    }
  })
}
