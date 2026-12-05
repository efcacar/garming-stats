<script setup lang="ts">
import { computed, ref } from 'vue'
import { storeToRefs } from 'pinia'
import type { EChartsOption } from 'echarts'
import { useActivityStore } from '../stores/activity'
import { formatDuration, sportIcon, fmtNum } from '../utils/formatters'
import { startOfWeek } from '../utils/date'
import type { Sport } from '../types/garmin'
import Chart from '../components/Chart.vue'
import ExpandableCard from '../components/ExpandableCard.vue'
import CalendarHeatmap from '../components/CalendarHeatmap.vue'
import YearLegend from '../components/YearLegend.vue'
import { AXIS, GRID_LINE, axisBase, baseGrid, categoryAxis, cssColor, tooltipStyle, valueAxis } from '../charts/echarts'

const MONTHS_ES = ['Ene', 'Feb', 'Mar', 'Abr', 'May', 'Jun', 'Jul', 'Ago', 'Sep', 'Oct', 'Nov', 'Dic']
const DAYS_ES = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom']
const YEAR_COLORS = ['#60a5fa', '#fb923c', '#4ade80', '#c084fc', '#f87171', '#facc15', '#22d3ee', '#f472b6', '#a3e635', '#2dd4bf']
const SPORT_LABEL: Record<string, string> = { running: '🏃 Running', cycling: '🚴 Ciclismo', swimming: '🏊 Natación', walking: '🚶 Caminar', strength: '💪 Fuerza', padel: '🎾 Pádel', other: '⚡ Otro' }
const SPORT_SORT: Record<string, string> = { running: 'Running', cycling: 'Ciclismo', swimming: 'Natación', walking: 'Caminar', strength: 'Fuerza', padel: 'Pádel', other: 'Otro' }

const { activities } = storeToRefs(useActivityStore())
const selectedSports = ref<Set<Sport>>(new Set())
const hiddenYears = ref<Set<string>>(new Set())
const calYear = ref(new Date().getFullYear())

function toggleSet<T>(s: Set<T>, v: T) { const n = new Set(s); if (n.has(v)) n.delete(v); else n.add(v); return n }
const toggleYear = (y: string) => { hiddenYears.value = toggleSet(hiddenYears.value, y) }
function toggleSport(s: Sport | 'all') { selectedSports.value = s === 'all' ? new Set() : toggleSet(selectedSports.value, s) }
const sportActive = (s: Sport | 'all') => (s === 'all' ? selectedSports.value.size === 0 : selectedSports.value.has(s))

const years = computed(() => [...new Set(activities.value.map(a => a.startTime.slice(0, 4)))].sort().reverse())
const yearColorMap = computed(() => new Map([...years.value].reverse().map((y, i) => [y, YEAR_COLORS[i % YEAR_COLORS.length]])))
const yearColor = (y: string) => yearColorMap.value.get(y) ?? YEAR_COLORS[0]
const filtered = computed(() => (selectedSports.value.size === 0 ? activities.value : activities.value.filter(a => selectedSports.value.has(a.sport))))
const sportOptions = computed(() => ['all' as const, ...([...new Set(activities.value.map(a => a.sport))].sort((a, b) => (SPORT_SORT[a] ?? a).localeCompare(SPORT_SORT[b] ?? b, 'es')) as Sport[])])

const totals = computed(() => ({
  distance: filtered.value.reduce((s, a) => s + a.distance, 0),
  elevation: filtered.value.reduce((s, a) => s + a.elevationGain, 0),
  time: filtered.value.reduce((s, a) => s + a.duration, 0),
  count: filtered.value.length,
}))

const monthlyData = computed(() => {
  const map: Record<string, number> = {}
  for (const a of filtered.value) { const k = a.startTime.slice(0, 7); map[k] = (map[k] ?? 0) + a.distance }
  return Object.keys(map).sort().slice(-24).map(k => ({ month: `${MONTHS_ES[parseInt(k.slice(5)) - 1]} ${k.slice(2, 4)}`, dist: +map[k].toFixed(1) }))
})
const bestMonth = computed(() => (monthlyData.value.length ? monthlyData.value.reduce((b, m) => (m.dist > b.dist ? m : b)) : null))

const weeklyDistance = computed(() => {
  const current = startOfWeek()
  return Array.from({ length: 16 }, (_, i) => {
    const start = new Date(current)
    start.setDate(current.getDate() - (15 - i) * 7)
    const next = new Date(start)
    next.setDate(start.getDate() + 7)
    const distance = filtered.value.reduce((sum, a) => { const t = new Date(a.startTime); return t >= start && t < next ? sum + a.distance : sum }, 0)
    return { week: start.toLocaleDateString('es-ES', { day: '2-digit', month: '2-digit' }), distance: +distance.toFixed(1) }
  })
})

const yearlyData = computed(() => {
  const map: Record<string, { dist: number; elev: number; count: number }> = {}
  for (const a of filtered.value) {
    const y = a.startTime.slice(0, 4)
    const r = (map[y] ??= { dist: 0, elev: 0, count: 0 })
    r.dist += a.distance; r.elev += a.elevationGain; r.count++
  }
  return Object.entries(map).sort(([a], [b]) => a.localeCompare(b)).map(([year, v]) => ({ year, dist: +v.dist.toFixed(1), elev: Math.round(v.elev), count: v.count }))
})
const bestYear = computed(() => (yearlyData.value.length ? yearlyData.value.reduce((b, y) => (y.dist > b.dist ? y : b)) : null))

const dowData = computed(() => {
  const c = [0, 0, 0, 0, 0, 0, 0]
  for (const a of filtered.value) c[(new Date(a.startTime).getDay() + 6) % 7]++
  return DAYS_ES.map((label, i) => ({ label, count: c[i] }))
})
const hourData = computed(() => {
  const c = Array.from({ length: 24 }, (_, h) => ({ hour: `${String(h).padStart(2, '0')}h`, count: 0 }))
  for (const a of filtered.value) c[new Date(a.startTime).getHours()].count++
  return c
})
const distHist = computed(() => [
  { label: '0–5', min: 0, max: 5 }, { label: '5–10', min: 5, max: 10 }, { label: '10–15', min: 10, max: 15 }, { label: '15–21', min: 15, max: 21 },
  { label: '21–30', min: 21, max: 30 }, { label: '30–42', min: 30, max: 42 }, { label: '42+', min: 42, max: Infinity },
].map(b => ({ label: b.label, count: filtered.value.filter(a => a.distance >= b.min && a.distance < b.max).length })).filter(b => b.count > 0))

const longestStreak = computed(() => {
  const days = [...new Set(filtered.value.map(a => a.startTime.slice(0, 10)))].sort()
  let max = 0, cur = 0, prev = ''
  for (const d of days) {
    const diff = prev ? (new Date(d).getTime() - new Date(prev).getTime()) / 86400000 : 0
    cur = diff === 1 ? cur + 1 : 1
    if (cur > max) max = cur
    prev = d
  }
  return max
})

interface Acc { dist: number; elev: number; time: number; count: number; sumPace: number; cntPace: number; sumSpeed: number; cntSpeed: number; sumHR: number; cntHR: number }
const monthly = computed(() => {
  const by: Record<string, Record<number, Acc>> = {}
  for (const a of filtered.value) {
    const y = a.startTime.slice(0, 4)
    const mo = parseInt(a.startTime.slice(5, 7)) - 1
    const r = ((by[y] ??= {})[mo] ??= { dist: 0, elev: 0, time: 0, count: 0, sumPace: 0, cntPace: 0, sumSpeed: 0, cntSpeed: 0, sumHR: 0, cntHR: 0 })
    r.dist += a.distance; r.elev += a.elevationGain; r.time += a.duration; r.count++
    if (a.avgPace && a.sport === 'running') { r.sumPace += a.avgPace; r.cntPace++ }
    if (a.avgSpeed && a.sport === 'cycling') { r.sumSpeed += a.avgSpeed; r.cntSpeed++ }
    if (a.avgHR) { r.sumHR += a.avgHR; r.cntHR++ }
  }
  const ys = Object.keys(by).sort()
  const pick = (f: (d: Acc | undefined) => number | null) => Object.fromEntries(ys.map(y => [y, MONTHS_ES.map((_, mo) => f(by[y]?.[mo]))]))
  return {
    years: ys,
    dist: pick(d => (d ? +d.dist.toFixed(1) : 0)),
    elev: pick(d => (d ? Math.round(d.elev) : 0)),
    time: pick(d => (d ? +(d.time / 3600).toFixed(1) : 0)),
    count: pick(d => (d ? d.count : 0)),
    pace: pick(d => (d && d.cntPace ? +(d.sumPace / d.cntPace / 60).toFixed(2) : null)),
    speed: pick(d => (d && d.cntSpeed ? +(d.sumSpeed / d.cntSpeed).toFixed(1) : null)),
    hr: pick(d => (d && d.cntHR ? Math.round(d.sumHR / d.cntHR) : null)),
  }
})
const hasData = (k: 'pace' | 'speed' | 'hr') => monthly.value.years.some(y => monthly.value[k][y].some(v => v != null))

const cumulative = computed(() => {
  const currentYear = String(new Date().getFullYear())
  const cur = filtered.value.filter(a => a.startTime.startsWith(currentYear))
  if (!cur.length) return { dates: [] as string[], years: [] as string[], series: {} as Record<string, number[]>, lastDate: '' }
  const lastDate = cur.reduce((l, a) => (a.startTime.slice(5, 10) > l ? a.startTime.slice(5, 10) : l), '01-01')
  const ys = [...new Set(filtered.value.map(a => a.startTime.slice(0, 4)))].filter(y => y <= currentYear).sort()
  const daily: Record<string, Record<string, number>> = {}
  for (const y of ys) {
    daily[y] = {}
    for (const a of filtered.value) if (a.startTime.startsWith(y)) { const d = a.startTime.slice(5, 10); daily[y][d] = (daily[y][d] ?? 0) + a.distance }
  }
  const dates: string[] = []
  const series: Record<string, number[]> = Object.fromEntries(ys.map(y => [y, []]))
  const running = Object.fromEntries(ys.map(y => [y, 0]))
  const date = new Date(Date.UTC(Number(currentYear), 0, 1))
  const end = new Date(Date.UTC(Number(currentYear) + 1, 0, 1))
  while (date < end) {
    const key = date.toISOString().slice(5, 10)
    dates.push(key)
    for (const y of ys) { running[y] += daily[y][key] ?? 0; series[y].push(+running[y].toFixed(1)) }
    date.setUTCDate(date.getUTCDate() + 1)
  }
  return { dates, years: ys, series, lastDate }
})
const cumTitle = computed(() => {
  const y = String(new Date().getFullYear())
  const last = cumulative.value.series[y]?.at(-1) ?? 0
  return `Distancia acumulada al ${cumulative.value.lastDate} · ${y}: ${Number(last).toFixed(0)} km`
})

const topByDist = computed(() => [...filtered.value].sort((a, b) => b.distance - a.distance).slice(0, 10))
const seasonal = computed(() => {
  const m = Array.from({ length: 12 }, () => ({ sum: 0, count: 0 }))
  for (const a of filtered.value) { const mo = parseInt(a.startTime.slice(5, 7)) - 1; m[mo].sum += a.distance; m[mo].count++ }
  return MONTHS_ES.map((label, i) => ({ label, avg: m[i].count ? +(m[i].sum / m[i].count).toFixed(1) : 0, count: m[i].count }))
})

// ── ECharts option builders ──
const lblAxis = (size = 9, extra: Record<string, unknown> = {}) => ({ color: AXIS, fontSize: size, ...extra })
const unitAxis = (unit: string, extra: Record<string, unknown> = {}) => valueAxis({ axisLabel: { color: AXIS, fontSize: 10, formatter: `{value}${unit}` }, ...extra })
const gridFor = (h: number) => ({ ...baseGrid, top: 8, right: 8, left: 0, bottom: h > 300 ? 8 : 0 })
const tip = (fmt?: (v: number, name: string) => string) => ({
  trigger: 'axis' as const, ...tooltipStyle,
  ...(fmt ? { valueFormatter: undefined, formatter: (p: unknown) => {
    const ps = p as { axisValueLabel: string; seriesName: string; value: number | null; color: string }[]
    return `<div style="color:#cbd5e1;margin-bottom:2px">${ps[0].axisValueLabel}</div>` + ps.filter(x => x.value != null).map(x => `<div style="color:${x.color}">${x.seriesName}: ${fmt(Number(x.value), x.seriesName)}</div>`).join('')
  } } : {}),
})

function yearLines(key: 'dist' | 'elev' | 'time' | 'count' | 'pace' | 'speed' | 'hr', unit: string, h: number, extra: { reversed?: boolean; fmt?: (v: number) => string } = {}): EChartsOption {
  const m = monthly.value
  return {
    animation: false, grid: gridFor(h),
    tooltip: tip((v) => (extra.fmt ? extra.fmt(v) : `${v}${unit}`)),
    xAxis: categoryAxis(MONTHS_ES, { axisLabel: lblAxis() }),
    yAxis: unitAxis(unit, { scale: key === 'pace' || key === 'speed' || key === 'hr', inverse: !!extra.reversed }),
    series: m.years.filter(y => !hiddenYears.value.has(y)).map(y => ({
      name: y, type: 'line' as const, smooth: true, showSymbol: false, connectNulls: true, data: m[key][y],
      lineStyle: { width: 2, color: yearColor(y) }, itemStyle: { color: yearColor(y) },
    })),
  }
}
const paceFmt = (n: number) => `${Math.floor(n)}:${String(Math.round((n - Math.floor(n)) * 60)).padStart(2, '0')} /km`

function barOption(cats: string[], data: number[], colors: string | string[], unit: string, name: string, h: number, labelInterval?: number): EChartsOption {
  return {
    animation: false, grid: gridFor(h),
    tooltip: { trigger: 'axis', axisPointer: { type: 'shadow' }, ...tooltipStyle, valueFormatter: (v: unknown) => `${v}${unit}` },
    xAxis: categoryAxis(cats, { axisLabel: lblAxis(9, labelInterval != null ? { interval: labelInterval } : {}) }),
    yAxis: unitAxis(unit),
    series: [{ name, type: 'bar', data: data.map((v, i) => ({ value: v, itemStyle: { color: Array.isArray(colors) ? colors[i] : colors, borderRadius: [3, 3, 0, 0] } })) }],
  }
}
const highlight = (xs: number[], hi: string) => { const mx = Math.max(...xs); return xs.map(v => (v === mx ? hi : '#334155')) }

const weeklyOption = (h: number): EChartsOption => {
  const p = cssColor()
  return {
    animation: false, grid: gridFor(h),
    tooltip: { trigger: 'axis', ...tooltipStyle, formatter: (ps: unknown) => { const x = (ps as { axisValue: string; value: number }[])[0]; return `Semana del ${x.axisValue}<br/>Distancia: ${x.value} km` } },
    xAxis: categoryAxis(weeklyDistance.value.map(w => w.week), { axisLabel: lblAxis() }),
    yAxis: unitAxis(' km'),
    series: [{ name: 'Distancia', type: 'line', smooth: true, symbolSize: 5, data: weeklyDistance.value.map(w => w.distance), lineStyle: { width: 2, color: p }, itemStyle: { color: p } }],
  }
}
const yearlyOption = (key: 'dist' | 'elev', unit: string, name: string, h: number) =>
  barOption(yearlyData.value.map(y => y.year), yearlyData.value.map(y => y[key]), yearlyData.value.map(y => yearColor(y.year)), unit, name, h)
const yearlyCountOption = (h: number): EChartsOption => {
  const p = cssColor()
  return {
    animation: false, grid: gridFor(h), tooltip: tip(v => String(v)),
    xAxis: categoryAxis(yearlyData.value.map(y => y.year), { axisLabel: lblAxis(10) }), yAxis: valueAxis(),
    series: [{ name: 'Actividades', type: 'line', smooth: true, symbolSize: 8, data: yearlyData.value.map(y => y.count), lineStyle: { width: 2, color: p }, itemStyle: { color: p } }],
  }
}
const cumOption = (h: number): EChartsOption => {
  const p = cssColor()
  const cy = String(new Date().getFullYear())
  const c = cumulative.value
  return {
    animation: false, grid: gridFor(h), tooltip: tip(v => `${v} km`),
    xAxis: categoryAxis(c.dates, { axisLabel: lblAxis(9, { interval: Math.floor(c.dates.length / 6) }) }),
    yAxis: unitAxis(' km'),
    series: c.years.filter(y => !hiddenYears.value.has(y)).map(y => ({
      name: y, type: 'line' as const, smooth: true, showSymbol: false, data: c.series[y],
      lineStyle: { width: y === cy ? 2 : 1.5, color: y === cy ? p : yearColor(y) }, itemStyle: { color: y === cy ? p : yearColor(y) },
      ...(y === cy ? { areaStyle: { color: { type: 'linear' as const, x: 0, y: 0, x2: 0, y2: 1, colorStops: [{ offset: 0.05, color: p + '4d' }, { offset: 0.95, color: p + '05' }] } } } : {}),
    })),
  }
}
const seasonalOption = (h: number): EChartsOption => {
  const p = cssColor()
  return {
    animation: false, grid: { ...gridFor(h), right: 8 }, tooltip: tip((v, n) => (n === 'Actividades' ? String(v) : `${v} km`)),
    xAxis: categoryAxis(seasonal.value.map(s => s.label), { axisLabel: lblAxis(10) }),
    yAxis: [valueAxis(), { type: 'value' as const, ...axisBase, splitLine: { show: false }, axisLabel: { color: AXIS, fontSize: 10, formatter: '{value} km' } }],
    series: [
      { name: 'Actividades', type: 'bar', yAxisIndex: 0, data: seasonal.value.map(s => s.count), itemStyle: { color: '#334155', borderRadius: [3, 3, 0, 0] } },
      { name: 'Dist. media (km)', type: 'line', yAxisIndex: 1, smooth: true, symbolSize: 6, data: seasonal.value.map(s => s.avg), lineStyle: { width: 2, color: p }, itemStyle: { color: p } },
    ],
  }
}
void GRID_LINE
</script>

<template>
  <div v-if="activities.length === 0" class="flex-1 flex items-center justify-center text-slate-500 text-sm">Sin actividades.</div>
  <div v-else class="flex-1 p-6 overflow-y-auto">
    <div class="mb-6">
      <h1 class="text-xl font-bold text-slate-100">Estadísticas</h1>
      <p class="text-sm text-slate-500 mt-0.5">Resumen global de tu actividad deportiva</p>
      <div class="flex items-center gap-2 mt-4">
        <span class="text-xs text-slate-500 w-16">Deporte</span>
        <div class="flex flex-wrap bg-slate-800 rounded-lg p-0.5 gap-0.5">
          <button v-for="s in sportOptions" :key="s" :aria-pressed="sportActive(s)" class="px-3 py-1.5 rounded-md text-sm transition-colors" :class="sportActive(s) ? 'bg-primary text-white' : 'text-slate-400 hover:text-slate-200'" @click="toggleSport(s)">
            {{ s === 'all' ? 'Todos' : (SPORT_LABEL[s] ?? '⚡ Otro') }}
          </button>
        </div>
      </div>
    </div>

    <div class="grid grid-cols-2 sm:grid-cols-4 gap-3 mb-6">
      <div v-for="[label, value] in ([['Actividades', fmtNum(totals.count)], ['Distancia', `${fmtNum(totals.distance)} km`], ['Tiempo', `${fmtNum(Math.floor(totals.time / 3600))} h`], ['Desnivel +', `${fmtNum(totals.elevation)} m`]] as [string, string][])" :key="label" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 text-center">
        <div class="text-2xl font-bold text-slate-100 tabular-nums">{{ value }}</div>
        <div class="text-xs text-slate-500 mt-1 uppercase tracking-wider">{{ label }}</div>
      </div>
    </div>

    <div v-if="bestMonth || longestStreak > 1" class="grid grid-cols-2 sm:grid-cols-3 gap-3 mb-6">
      <div v-if="bestMonth" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 text-center"><div class="text-2xl font-bold text-slate-100">{{ bestMonth.month }}</div><div class="text-xs text-slate-500 mt-0.5">{{ bestMonth.dist.toFixed(0) }} km</div><div class="text-xs text-slate-500 mt-1 uppercase tracking-wider">Mejor mes</div></div>
      <div v-if="longestStreak > 1" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 text-center"><div class="text-2xl font-bold text-slate-100">{{ longestStreak }} días</div><div class="text-xs text-slate-500 mt-1 uppercase tracking-wider">Racha más larga</div></div>
      <div v-if="bestYear" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 text-center"><div class="text-2xl font-bold text-slate-100">{{ bestYear.year }}</div><div class="text-xs text-slate-500 mt-0.5">{{ fmtNum(bestYear.dist) }} km</div><div class="text-xs text-slate-500 mt-1 uppercase tracking-wider">Mejor año</div></div>
    </div>

    <div class="space-y-4">
      <ExpandableCard title="Actividad por día">
        <template #legend>
          <div class="flex bg-slate-900 rounded-lg p-0.5 gap-0.5">
            <button v-for="y in [...years.slice(0, 5)].reverse()" :key="y" class="px-2.5 py-1 rounded-md text-xs transition-colors" :class="calYear === Number(y) ? 'bg-primary text-white' : 'text-slate-400 hover:text-slate-200'" @click="calYear = Number(y)">{{ y }}</button>
          </div>
        </template>
        <CalendarHeatmap :activities="filtered" :year="calYear" />
        <div class="flex items-center gap-2 mt-3 justify-end">
          <span class="text-xs text-slate-600">Menos</span>
          <div v-for="c in ['#1e293b', '#1d4ed8', '#2563eb', 'var(--color-primary)', '#60a5fa']" :key="c" class="w-3 h-3 rounded-sm" :style="{ background: c }" />
          <span class="text-xs text-slate-600">Más</span>
        </div>
      </ExpandableCard>

      <ExpandableCard v-slot="{ height }" title="Kilómetros por semana · últimas 16 (semana actual parcial)" :height="200"><Chart :option="weeklyOption(height)" :height="height" /></ExpandableCard>

      <template v-for="group in [
        [['Distancia mensual', 'dist', ' km', 200], ['Desnivel mensual', 'elev', ' m', 200]],
        [['Horas de entrenamiento mensual', 'time', ' h', 180], ['Actividades por mes', 'count', '', 180]],
      ] as [string, 'dist' | 'elev' | 'time' | 'count', string, number][][]" :key="group[0][1]">
        <div class="grid grid-cols-1 lg:grid-cols-2 gap-4">
          <ExpandableCard v-for="[title, key, unit, h] in group" :key="key" :title="title" :height="h">
            <template #legend><YearLegend :years="monthly.years" :hidden="hiddenYears" :color-of="yearColor" @toggle="toggleYear" /></template>
            <template #default="{ height }"><Chart :option="yearLines(key, unit, height)" :height="height" /></template>
          </ExpandableCard>
        </div>
      </template>

      <div class="grid grid-cols-1 lg:grid-cols-2 gap-4">
        <ExpandableCard v-slot="{ height }" title="Distancia anual" :height="200"><Chart :option="yearlyOption('dist', ' km', 'Distancia', height)" :height="height" /></ExpandableCard>
        <ExpandableCard v-slot="{ height }" title="Desnivel anual" :height="200"><Chart :option="yearlyOption('elev', ' m', 'Desnivel', height)" :height="height" /></ExpandableCard>
      </div>

      <ExpandableCard v-if="cumulative.dates.length > 1" :title="cumTitle" :height="160">
        <template #legend><YearLegend :years="cumulative.years" :hidden="hiddenYears" :color-of="yearColor" @toggle="toggleYear" /></template>
        <template #default="{ height }"><Chart :option="cumOption(height)" :height="height" /></template>
      </ExpandableCard>

      <div class="grid grid-cols-1 lg:grid-cols-2 gap-4">
        <ExpandableCard v-if="hasData('pace')" title="Ritmo medio mensual · Running" :height="160">
          <template #legend><YearLegend :years="monthly.years" :hidden="hiddenYears" :color-of="yearColor" @toggle="toggleYear" /></template>
          <template #default="{ height }"><Chart :option="yearLines('pace', '', height, { reversed: true, fmt: paceFmt })" :height="height" /></template>
        </ExpandableCard>
        <ExpandableCard v-if="hasData('speed')" title="Velocidad media mensual · Ciclismo" :height="160">
          <template #legend><YearLegend :years="monthly.years" :hidden="hiddenYears" :color-of="yearColor" @toggle="toggleYear" /></template>
          <template #default="{ height }"><Chart :option="yearLines('speed', ' km/h', height)" :height="height" /></template>
        </ExpandableCard>
        <ExpandableCard v-if="hasData('hr')" title="FC media mensual" :height="160">
          <template #legend><YearLegend :years="monthly.years" :hidden="hiddenYears" :color-of="yearColor" @toggle="toggleYear" /></template>
          <template #default="{ height }"><Chart :option="yearLines('hr', ' bpm', height)" :height="height" /></template>
        </ExpandableCard>
      </div>

      <ExpandableCard v-slot="{ height }" title="Patrón estacional · actividades por mes (media histórica)" :height="160"><Chart :option="seasonalOption(height)" :height="height" /></ExpandableCard>

      <div class="grid grid-cols-1 lg:grid-cols-2 gap-4">
        <ExpandableCard v-slot="{ height }" title="Actividades por día de la semana" :height="160"><Chart :option="barOption(dowData.map(d => d.label), dowData.map(d => d.count), highlight(dowData.map(d => d.count), '#22c55e'), '', 'Actividades', height)" :height="height" /></ExpandableCard>
        <ExpandableCard v-slot="{ height }" title="Actividades por hora del día" :height="160"><Chart :option="barOption(hourData.map(d => d.hour), hourData.map(d => d.count), highlight(hourData.map(d => d.count), '#f59e0b'), '', 'Actividades', height, 2)" :height="height" /></ExpandableCard>
      </div>

      <div class="grid grid-cols-1 lg:grid-cols-2 gap-4">
        <ExpandableCard v-slot="{ height }" title="Distribución de distancias" :height="180"><Chart :option="barOption(distHist.map(d => d.label), distHist.map(d => d.count), '#a855f7', '', 'Actividades', height)" :height="height" /></ExpandableCard>
        <ExpandableCard v-slot="{ height }" title="Evolución anual de actividades" :height="180"><Chart :option="yearlyCountOption(height)" :height="height" /></ExpandableCard>
      </div>

      <div v-if="topByDist.length" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-5">
        <div class="text-xs text-slate-500 uppercase tracking-wider mb-4">Top 10 actividades por distancia</div>
        <div class="space-y-2">
          <router-link v-for="(a, i) in topByDist" :key="a.id" :to="`/activity/${a.id}`" class="flex items-center gap-3 px-3 py-2 rounded-lg hover:bg-slate-700/40 transition-colors group">
            <span class="text-xs text-slate-600 w-5 text-right tabular-nums">{{ i + 1 }}</span>
            <span class="text-base">{{ sportIcon(a.sport) }}</span>
            <span class="flex-1 text-sm text-slate-300 truncate group-hover:text-white">{{ a.title }}</span>
            <span class="text-xs text-slate-500">{{ a.startTime.slice(0, 10) }}</span>
            <span class="text-sm font-mono font-semibold text-primary w-20 text-right">{{ a.distance.toFixed(1) }} km</span>
            <span class="text-xs text-slate-500 w-16 text-right">{{ formatDuration(a.duration) }}</span>
          </router-link>
        </div>
      </div>
    </div>
  </div>
</template>
