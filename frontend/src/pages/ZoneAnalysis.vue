<script setup lang="ts">
import { computed, ref } from 'vue'
import { storeToRefs } from 'pinia'
import type { EChartsOption } from 'echarts'
import { useActivityStore } from '../stores/activity'
import type { Sport } from '../types/garmin'
import { estimateZonesFromHR, HR_ZONE_DEFS, getZoneBPM } from '../utils/calculations'
import { formatDuration } from '../utils/formatters'
import Chart from '../components/Chart.vue'
import { baseGrid, categoryAxis, tooltipStyle, valueAxis } from '../charts/echarts'

const SPORT_LABELS: Record<string, string> = {
  running: '🏃 Running', cycling: '🚴 Ciclismo', swimming: '🏊 Natación', walking: '🚶 Caminar', strength: '💪 Fuerza', padel: '🎾 Pádel', other: '⚡ Otro',
}
const { activities, settings } = storeToRefs(useActivityStore())
const selected = ref<Set<Sport>>(new Set())

function toggle(s: Sport | 'all') {
  if (s === 'all') selected.value = new Set()
  else {
    const next = new Set(selected.value)
    if (next.has(s)) next.delete(s)
    else next.add(s)
    selected.value = next
  }
}
const isActive = (s: Sport | 'all') => (s === 'all' ? selected.value.size === 0 : selected.value.has(s))

const sportOptions = computed(() => {
  const sports = ([...new Set(activities.value.map(a => a.sport))] as Sport[]).sort((a, b) =>
    (SPORT_LABELS[a] ?? a).replace(/^\S+\s/, '').localeCompare((SPORT_LABELS[b] ?? b).replace(/^\S+\s/, ''), 'es'))
  return ['all' as const, ...sports]
})
const filtered = computed(() => activities.value.filter(a => selected.value.size === 0 || selected.value.has(a.sport)))

const zoneSeconds = computed(() => {
  const totals = [0, 0, 0, 0, 0]
  for (const a of filtered.value) estimateZonesFromHR(a.avgHR, a.duration, settings.value.maxHR).forEach(z => { totals[z.zone - 1] += z.seconds })
  return totals
})
const totalSeconds = computed(() => zoneSeconds.value.reduce((a, b) => a + b, 0))
const zoneBPM = computed(() => getZoneBPM(settings.value.maxHR))

const weekly = computed(() => {
  const weeks: Record<string, number[]> = {}
  for (const a of filtered.value) {
    const d = new Date(a.startTime)
    const day = d.getDay()
    const monday = new Date(d)
    monday.setDate(d.getDate() + (day === 0 ? -6 : 1 - day))
    const key = monday.toISOString().slice(0, 10)
    const w = (weeks[key] ??= [0, 0, 0, 0, 0])
    estimateZonesFromHR(a.avgHR, a.duration, settings.value.maxHR).forEach(z => { w[z.zone - 1] += z.seconds / 3600 })
  }
  return Object.entries(weeks).sort(([a], [b]) => a.localeCompare(b)).slice(-24).map(([date, z]) => ({ date: date.slice(5), z }))
})

const option = computed<EChartsOption>(() => ({
  animation: false,
  grid: { ...baseGrid, top: 8, right: 10 },
  tooltip: {
    trigger: 'axis', axisPointer: { type: 'shadow' }, ...tooltipStyle,
    valueFormatter: (v: unknown) => `${Number(v).toFixed(1)}h`,
  },
  xAxis: categoryAxis(weekly.value.map(w => w.date), { axisLabel: { color: '#64748b', fontSize: 10 } }),
  yAxis: valueAxis({ axisLabel: { color: '#64748b', fontSize: 10, formatter: '{value}h' } }),
  series: HR_ZONE_DEFS.map((def, i) => ({ name: def.name, type: 'bar' as const, stack: 'a', itemStyle: { color: def.color }, data: weekly.value.map(w => +w.z[i].toFixed(2)) })),
}))
</script>

<template>
  <div class="flex-1 p-6 overflow-y-auto">
    <div class="mb-6">
      <h1 class="text-xl font-bold text-slate-100">Análisis de Zonas</h1>
      <p class="text-sm text-slate-500 mt-0.5">Distribución del tiempo por zonas de FC</p>
      <div class="flex items-center gap-2 mt-4">
        <span class="text-xs text-slate-500 w-16">Deporte</span>
        <div class="flex flex-wrap bg-slate-800 rounded-lg p-0.5 gap-0.5">
          <button v-for="s in sportOptions" :key="s" :aria-pressed="isActive(s)" class="px-3 py-1.5 rounded-md text-sm transition-colors" :class="isActive(s) ? 'bg-primary text-white' : 'text-slate-400 hover:text-slate-200'" @click="toggle(s)">
            {{ s === 'all' ? 'Todos' : (SPORT_LABELS[s] ?? s) }}
          </button>
        </div>
      </div>
    </div>

    <div class="space-y-3 mb-8">
      <div v-for="(def, i) in HR_ZONE_DEFS" :key="def.zone" class="flex items-center gap-4">
        <div class="w-6 text-xs font-medium" :style="{ color: def.color }">Z{{ def.zone }}</div>
        <div class="w-20 text-xs text-slate-400">{{ def.name }}</div>
        <div class="w-24 text-xs text-slate-500 font-mono">{{ zoneBPM[i].low }}–{{ zoneBPM[i].high }} bpm</div>
        <div class="flex-1 bg-slate-800 rounded-full h-3"><div class="h-3 rounded-full transition-all" :style="{ width: `${totalSeconds > 0 ? (zoneSeconds[i] / totalSeconds) * 100 : 0}%`, background: def.color }" /></div>
        <div class="w-16 text-xs text-slate-300 text-right font-mono">{{ formatDuration(zoneSeconds[i]) }}</div>
        <div class="w-10 text-xs text-slate-500 text-right">{{ (totalSeconds > 0 ? (zoneSeconds[i] / totalSeconds) * 100 : 0).toFixed(0) }}%</div>
      </div>
    </div>

    <div v-if="weekly.length" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
      <div class="text-xs text-slate-500 uppercase tracking-wider mb-4">Distribución semanal (últimas 24 semanas)</div>
      <Chart :option="option" :height="280" />
    </div>
    <p class="mt-4 text-xs text-slate-600">Zonas estimadas en base a FC media y FCmax configurada ({{ settings.maxHR }} bpm).</p>
  </div>
</template>
