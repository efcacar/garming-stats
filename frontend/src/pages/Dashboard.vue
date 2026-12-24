<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { storeToRefs } from 'pinia'
import type { EChartsOption } from 'echarts'
import { useActivityStore } from '../stores/activity'
import { api } from '../api/http'
import { t } from '../i18n'
import { formatDuration, formatPace, sportIcon, sportColor } from '../utils/formatters'
import { daysAgo } from '../utils/date'
import { isWrappedSeason, wrappedYear } from '../utils/wrappedSeason'
import type { ScheduledWorkout } from '../types/garmin'
import { useFitnessHistory } from '../composables/useFitnessHistory'
import { useTrainingStreak } from '../composables/useTrainingStreak'
import { useZoneDistribution } from '../composables/useZoneDistribution'
import RadialProgress from '../components/RadialProgress.vue'
import FormBadge from '../components/FormBadge.vue'
import WeeklySummary from '../components/WeeklySummary.vue'
import EmptyState from '../components/EmptyState.vue'
import Chart from '../components/Chart.vue'
import { cssColor, tooltipStyle } from '../charts/echarts'

const store = useActivityStore()
const { activities, stats, sleep, loading, error } = storeToRefs(store)
const todayWorkouts = ref<ScheduledWorkout[]>([])
const workoutsLoading = ref(false)
const workoutsError = ref(false)
const { current: fitness, sparkPoints } = useFitnessHistory()
const streak = useTrainingStreak()
const zone = useZoneDistribution(30)

const tsb = computed(() => fitness.value?.tsb ?? 0)
const ctl = computed(() => fitness.value?.ctl ?? 0)
const atl = computed(() => fitness.value?.atl ?? 0)
const tsbColor = computed(() => (tsb.value > 10 ? '#22c55e' : tsb.value > -5 ? 'var(--color-primary)' : tsb.value > -15 ? '#eab308' : tsb.value > -25 ? '#f97316' : '#ef4444'))
const vo2 = computed(() => stats.value?.currentVo2max ?? stats.value?.vo2maxHistory?.at(-1)?.value ?? null)
const today = () => {
  const date = new Date()
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`
}
const pendingTodayWorkouts = computed(() => {
  const completedIds = new Set(activities.value
    .filter(activity => activity.startTime.slice(0, 10) === today())
    .map(activity => activity.workoutId)
    .filter((id): id is number => id != null))
  return todayWorkouts.value.filter(workout => workout.workoutId == null || !completedIds.has(workout.workoutId))
})
const showTodayWorkouts = computed(() => workoutsLoading.value || workoutsError.value || pendingTodayWorkouts.value.length > 0)

async function loadTodayWorkouts() {
  workoutsLoading.value = true
  workoutsError.value = false
  try {
    todayWorkouts.value = await api.get<ScheduledWorkout[]>(`/api/workouts/today?date=${today()}`)
  } catch {
    workoutsError.value = true
  } finally {
    workoutsLoading.value = false
  }
}

onMounted(loadTodayWorkouts)

const lastSleep = computed(() => (sleep.value.length ? sleep.value[sleep.value.length - 1] : null))
const hrs = (s: number) => `${Math.floor(s / 3600)}h ${String(Math.floor((s % 3600) / 60)).padStart(2, '0')}m`
const sleepScoreColor = computed(() => {
  const s = lastSleep.value?.score
  return !s ? '#64748b' : s >= 80 ? '#22c55e' : s >= 60 ? '#3b82f6' : s >= 40 ? '#eab308' : '#ef4444'
})
const pct = (v: number) => (lastSleep.value && lastSleep.value.durationSeconds > 0 ? (v / lastSleep.value.durationSeconds) * 100 : 0)

const sparkOption = computed<EChartsOption>(() => {
  const primary = cssColor()
  const fill = (c: string) => ({ color: { type: 'linear' as const, x: 0, y: 0, x2: 0, y2: 1, colorStops: [{ offset: 0.05, color: c + '4d' }, { offset: 0.95, color: c + '00' }] } })
  return {
    animation: false,
    grid: { top: 0, right: 0, bottom: 0, left: 0 },
    tooltip: { trigger: 'axis', ...tooltipStyle },
    xAxis: { type: 'category', show: false, data: sparkPoints.value.map(p => p.date), boundaryGap: false },
    yAxis: { type: 'value', show: false, scale: true },
    series: [
      { name: 'Fitness', type: 'line', smooth: true, showSymbol: false, data: sparkPoints.value.map(p => p.ctl), lineStyle: { width: 2, color: primary }, itemStyle: { color: primary }, areaStyle: fill(primary) },
      { name: t('dash.fatigue'), type: 'line', smooth: true, showSymbol: false, data: sparkPoints.value.map(p => p.atl), lineStyle: { width: 1.5, color: '#f97316', type: [3, 2] as unknown as 'dashed' }, itemStyle: { color: '#f97316' }, areaStyle: fill('#f97316') },
    ],
  }
})

const radarOption = computed<EChartsOption>(() => {
  const primary = cssColor()
  return {
    animation: false,
    tooltip: { ...tooltipStyle },
    radar: {
      radius: '65%', center: ['50%', '52%'], splitNumber: 4,
      indicator: zone.value.slices.map(z => ({ name: z.zone, max: Math.max(10, ...zone.value.slices.map(s => s.pct)) })),
      axisName: { color: '#64748b', fontSize: 10 }, axisLine: { lineStyle: { color: '#334155' } }, splitLine: { lineStyle: { color: '#334155' } }, splitArea: { show: false },
    },
    series: [{ type: 'radar', symbol: 'none', lineStyle: { width: 1.5, color: primary }, itemStyle: { color: primary }, areaStyle: { color: primary, opacity: 0.2 },
      data: [{ value: zone.value.slices.map(z => z.pct), name: t('dash.timePct') }] }],
  }
})
</script>

<template>
  <div v-if="loading" class="flex-1 flex items-center justify-center"><div class="text-slate-400 animate-pulse text-sm">{{ t('common.loading') }}</div></div>
  <EmptyState v-else-if="error || (activities.length === 0 && !workoutsLoading && !workoutsError && pendingTodayWorkouts.length === 0)" />

  <div v-else class="flex-1 overflow-y-auto bg-slate-950">
    <router-link
      v-if="isWrappedSeason() && activities.some(a => a.startTime.startsWith(String(wrappedYear())))" to="/wrapped"
      class="flex items-center justify-between gap-4 px-6 py-3 text-white hover:brightness-110 transition"
      style="background: linear-gradient(90deg, #4c1d95, #be185d)"
    >
      <span class="min-w-0">
        <span class="block text-sm font-bold">{{ t('wr.banner.title', { year: wrappedYear() }) }}</span>
        <span class="block text-xs opacity-80 truncate">{{ t('wr.banner.sub') }}</span>
      </span>
      <span class="shrink-0 rounded-full bg-white/20 px-3 py-1.5 text-xs font-semibold">{{ t('wr.banner.cta') }} →</span>
    </router-link>
    <div class="hero-bg relative overflow-hidden px-6 pt-7 pb-6">
      <div class="absolute top-0 left-1/4 w-96 h-48 rounded-full opacity-10 blur-3xl pointer-events-none" :style="{ background: tsbColor }" />

      <div class="flex items-start justify-between mb-6">
        <div>
          <div class="text-xs text-slate-500 uppercase tracking-widest mb-1">{{ t('dash.formState') }}</div>
          <div class="flex items-center gap-3">
            <span class="text-4xl font-black" :style="{ color: tsbColor, textShadow: `0 0 30px ${tsbColor}66` }">{{ tsb > 0 ? '+' : '' }}{{ Math.round(tsb) }}</span>
            <div>
              <FormBadge :tsb="tsb" />
              <div class="text-xs text-slate-500 mt-1.5">{{ t('dash.formEq') }}</div>
            </div>
          </div>
        </div>
        <div v-if="vo2" class="text-right">
          <div class="text-xs text-slate-500 uppercase tracking-wider mb-1">VO2max</div>
          <div class="text-3xl font-black text-purple-400" style="text-shadow: 0 0 20px #a855f766">{{ vo2.toFixed(1) }}</div>
          <div class="text-xs text-slate-500">ml/kg/min</div>
        </div>
      </div>

      <div class="flex flex-wrap items-center gap-6 mb-6">
        <div class="flex items-center gap-3">
          <RadialProgress :value="ctl" :max="100" color="#3b82f6" :size="72" :stroke="6"><span class="text-base font-bold text-primary/80">{{ Math.round(ctl) }}</span></RadialProgress>
          <div><div class="text-xs text-slate-500 uppercase tracking-wider">{{ t('dash.fitness') }}</div><div class="text-xs text-slate-400">{{ t('dash.ctl') }}</div></div>
        </div>
        <div class="flex items-center gap-3">
          <RadialProgress :value="atl" :max="100" color="#f97316" :size="72" :stroke="6"><span class="text-base font-bold text-orange-300">{{ Math.round(atl) }}</span></RadialProgress>
          <div><div class="text-xs text-slate-500 uppercase tracking-wider">{{ t('dash.fatigue') }}</div><div class="text-xs text-slate-400">{{ t('dash.atl') }}</div></div>
        </div>
        <div class="flex items-center gap-3 ml-auto">
          <div v-if="streak > 1" class="flex items-center gap-2 px-3 py-1.5 rounded-xl border" style="border-color: #f59e0b40; background: #f59e0b10">
            <span class="text-lg">🔥</span>
            <div><div class="text-sm font-bold text-amber-400">{{ t('dash.streakDays', { n: streak }) }}</div><div class="text-xs text-slate-500">{{ t('dash.streak') }}</div></div>
          </div>
        </div>
      </div>

      <Chart :option="sparkOption" :height="80" />
      <div class="flex gap-4 mt-1">
        <span class="flex items-center gap-1.5 text-xs text-slate-500"><span class="w-3 h-0.5 rounded inline-block" style="background: #3b82f6" />{{ t('dash.fitnessCtl') }}</span>
        <span class="flex items-center gap-1.5 text-xs text-slate-500"><span class="w-3 h-0.5 rounded inline-block" style="background: #f97316" />{{ t('dash.fatigueAtl') }}</span>
      </div>
    </div>

    <div class="px-6 py-5 space-y-5">
      <WeeklySummary />

      <div class="grid grid-cols-1 gap-4" :class="showTodayWorkouts ? 'sm:grid-cols-3' : 'sm:grid-cols-2'">
        <div class="min-w-0 bg-slate-800/50 border border-slate-700/40 rounded-xl p-5">
          <router-link v-if="lastSleep" to="/sleep" class="block h-full group">
            <div class="flex flex-wrap items-center justify-between gap-2 mb-4">
              <div class="flex items-center gap-2">
                <span class="text-base">🌙</span>
                <div><div class="text-xs font-medium text-slate-300">{{ t('dash.lastNight') }}</div><div class="text-xs text-slate-600">{{ lastSleep.date }}</div></div>
              </div>
              <span class="text-xs text-slate-600 group-hover:text-primary transition-colors">{{ t('dash.seeHistory') }}</span>
            </div>
            <div class="flex flex-wrap items-center gap-4 mb-4">
              <div v-if="lastSleep.score != null" class="relative shrink-0">
                <svg width="56" height="56" viewBox="0 0 56 56">
                  <circle cx="28" cy="28" r="23" fill="none" stroke="#1e293b" stroke-width="5" />
                  <circle cx="28" cy="28" r="23" fill="none" :stroke="sleepScoreColor" stroke-width="5" :stroke-dasharray="`${(lastSleep.score / 100) * 144.5} 144.5`" stroke-linecap="round" transform="rotate(-90 28 28)" style="transition: stroke-dasharray 0.6s ease" />
                </svg>
                <div class="absolute inset-0 flex items-center justify-center"><span class="text-sm font-bold" :style="{ color: sleepScoreColor }">{{ lastSleep.score }}</span></div>
              </div>
              <div><div class="text-xl font-bold text-slate-100">{{ hrs(lastSleep.durationSeconds) }}</div><div class="text-xs text-slate-500">{{ t('dash.totalDuration') }}</div></div>
            </div>
            <div class="flex h-1.5 rounded-full overflow-hidden gap-px mb-3">
              <div :style="{ width: `${pct(lastSleep.deepSeconds)}%`, background: '#6366f1' }" />
              <div :style="{ width: `${pct(lastSleep.remSeconds)}%`, background: '#a855f7' }" />
              <div :style="{ width: `${pct(lastSleep.lightSeconds)}%`, background: '#475569' }" />
              <div :style="{ width: `${pct(lastSleep.awakeSeconds)}%`, background: '#ef444430' }" />
            </div>
            <div class="flex flex-wrap gap-3">
              <div class="flex-1 bg-slate-900/50 rounded-lg px-2 py-1.5 text-center"><div class="text-xs font-semibold text-indigo-400">{{ hrs(lastSleep.deepSeconds) }}</div><div class="text-xs text-slate-600">{{ t('dash.deep') }}</div></div>
              <div class="flex-1 bg-slate-900/50 rounded-lg px-2 py-1.5 text-center"><div class="text-xs font-semibold text-purple-400">{{ hrs(lastSleep.remSeconds) }}</div><div class="text-xs text-slate-600">REM</div></div>
              <div class="flex-1 bg-slate-900/50 rounded-lg px-2 py-1.5 text-center"><div class="text-xs font-semibold text-slate-400">{{ hrs(lastSleep.lightSeconds) }}</div><div class="text-xs text-slate-600">{{ t('dash.light') }}</div></div>
              <div v-if="lastSleep.avgHRV != null" class="flex-1 bg-slate-900/50 rounded-lg px-2 py-1.5 text-center"><div class="text-xs font-semibold text-cyan-400">{{ Math.round(lastSleep.avgHRV) }}</div><div class="text-xs text-slate-600">HRV</div></div>
              <div v-if="lastSleep.restingHR != null" class="flex-1 bg-slate-900/50 rounded-lg px-2 py-1.5 text-center"><div class="text-xs font-semibold text-rose-400">{{ lastSleep.restingHR }}</div><div class="text-xs text-slate-600">{{ t('dash.restHr') }}</div></div>
            </div>
          </router-link>
          <div v-else class="text-xs text-slate-500 uppercase tracking-wider">{{ t('dash.sleep') }}</div>
        </div>

        <section v-if="showTodayWorkouts" class="min-w-0 rounded-xl border border-primary/20 bg-primary/5 p-4">
          <div class="flex items-center justify-between mb-2">
            <div class="text-xs text-slate-400 uppercase tracking-widest">{{ t('dash.todayWorkout') }}</div>
            <button v-if="workoutsError" class="text-xs text-primary hover:text-primary/80" @click="loadTodayWorkouts">{{ t('common.retry') }}</button>
          </div>
          <div v-if="workoutsLoading" class="text-sm text-slate-500">{{ t('common.loading') }}</div>
          <div v-else-if="workoutsError" class="text-sm text-rose-300">{{ t('dash.workoutError') }}</div>
          <div v-else class="space-y-2">
            <div v-for="(workout, index) in pendingTodayWorkouts" :key="workout.scheduledWorkoutId ?? `${workout.workoutId}-${index}`" class="flex items-center justify-between gap-3">
              <div class="min-w-0">
                <div class="text-sm font-semibold text-slate-100 truncate">{{ workout.name }}</div>
                <div v-if="workout.sport" class="text-xs text-slate-500">{{ workout.sport }}</div>
              </div>
              <div v-if="workout.durationSeconds" class="shrink-0 text-xs text-slate-400">{{ formatDuration(workout.durationSeconds) }}</div>
            </div>
          </div>
        </section>

        <div class="min-w-0 bg-slate-800/50 border border-slate-700/40 rounded-xl p-5">
          <div class="text-xs text-slate-500 uppercase tracking-wider mb-1">{{ t('dash.zones30') }}</div>
          <div class="text-xs mb-2" :style="{ color: zone.isAerobicFocused ? '#22c55e' : '#eab308' }">{{ zone.isAerobicFocused ? t('dash.goodBase') : t('dash.moreZ12') }}</div>
          <Chart :option="radarOption" :height="180" />
          <div class="flex flex-wrap gap-x-3 gap-y-1 mt-1">
            <span v-for="z in zone.slices" :key="z.zone" class="text-xs" :style="{ color: z.color }">{{ z.zone }} {{ z.pct }}%</span>
          </div>
        </div>
      </div>

      <section>
        <div class="flex items-center justify-between mb-3">
          <div class="text-xs text-slate-500 uppercase tracking-widest">{{ t('dash.latest') }}</div>
          <router-link to="/activities" class="text-xs text-primary hover:text-primary/80">{{ t('dash.seeAll') }}</router-link>
        </div>
        <div class="space-y-2">
          <router-link
            v-for="a in activities.slice(0, 6)" :key="a.id" :to="`/activity/${a.id}`"
            class="flex items-center gap-4 px-4 py-3 rounded-xl border border-slate-700/40 bg-slate-800/30 hover:bg-slate-800/70 hover:border-slate-600/50 transition-all group"
          >
            <div class="w-2 h-2 rounded-full shrink-0" :style="{ background: sportColor(a.sport), boxShadow: `0 0 6px ${sportColor(a.sport)}88` }" />
            <div class="min-w-0 flex-1">
              <div class="text-sm font-medium text-slate-200 truncate group-hover:text-white">{{ a.title }}</div>
              <div class="text-xs text-slate-500">{{ daysAgo(a.startTime) === 0 ? t('rel.today') : daysAgo(a.startTime) === 1 ? t('rel.yesterday') : t('rel.daysShort', { n: daysAgo(a.startTime) }) }} · {{ sportIcon(a.sport) }}</div>
            </div>
            <div class="flex items-center gap-5 shrink-0 text-right">
              <div v-if="a.distance > 0">
                <div class="text-sm font-bold text-slate-200">{{ a.distance.toFixed(1) }}<span class="text-xs text-slate-500 ml-0.5">km</span></div>
                <div v-if="a.avgPace" class="text-xs text-slate-500">{{ formatPace(a.avgPace) }}</div>
                <div v-else-if="a.avgSpeed" class="text-xs text-slate-500">{{ a.avgSpeed.toFixed(1) }} km/h</div>
              </div>
              <div>
                <div class="text-sm font-bold text-slate-200">{{ formatDuration(a.duration) }}</div>
                <div v-if="a.avgHR > 0" class="text-xs text-slate-500">{{ a.avgHR }} bpm</div>
              </div>
              <div v-if="a.tss != null" class="w-10 text-right">
                <div class="text-sm font-bold" :style="{ color: sportColor(a.sport) }">{{ Math.round(a.tss) }}</div>
                <div class="text-xs text-slate-600">TSS</div>
              </div>
              <div class="text-slate-600 group-hover:text-slate-400 text-xs">→</div>
            </div>
          </router-link>
        </div>
      </section>
      <div class="h-2" />
    </div>
  </div>
</template>
