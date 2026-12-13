<script setup lang="ts">
import { t, dateTag } from '../i18n'
import { computed } from 'vue'
import type { EChartsOption } from 'echarts'
import Chart from './Chart.vue'
import type { ActivitySample, Sport } from '../types/garmin'
import { formatDuration, formatPace } from '../utils/formatters'
import { AXIS, GRID_LINE_STRONG } from '../charts/echarts'

const props = defineProps<{ samples: ActivitySample[]; hoveredIndex: number | null; sport?: Sport }>()
const emit = defineEmits<{ hover: [index: number | null] }>()

const METRICS = [
  { key: 'elevation', label: t('ch.altimetry'), color: '#22c55e', unit: 'm' },
  { key: 'pace', label: t('m.pace'), color: '#3b82f6', unit: '/km' },
  { key: 'heartRate', label: t('ch.hr'), color: '#ef4444', unit: 'bpm' },
  { key: 'power', label: t('m.power'), color: '#a78bfa', unit: 'W' },
] as const

// On a bike the pace chart shows speed (km/h) instead of min/km; samples only carry pace (sec/km).
const isSpeed = computed(() => props.sport === 'cycling')
const metricLabel = (m: typeof METRICS[number]) => (m.key === 'pace' && isSpeed.value ? t('m.speed') : m.label)
const metricUnit = (m: typeof METRICS[number]) => (m.key === 'pace' && isSpeed.value ? 'km/h' : m.unit)
function valueOf(s: ActivitySample, key: typeof METRICS[number]['key']): number | null {
  const v = s[key]
  if (key === 'pace' && isSpeed.value) return v != null && v > 0 ? 3600 / v : null
  return v
}

const selected = computed(() => (props.hoveredIndex != null ? props.samples[props.hoveredIndex] : undefined))

function format(key: typeof METRICS[number]['key'], unit: string, n: number) {
  return key === 'pace' && !isSpeed.value ? formatPace(n) : `${n.toLocaleString(dateTag(), { maximumFractionDigits: 1 })} ${unit}`
}

function readout(m: typeof METRICS[number]) {
  const s = selected.value
  if (!s) return ''
  const v = valueOf(s, m.key)
  const dist = s.distance != null ? `${s.distance.toLocaleString(dateTag(), { minimumFractionDigits: 2, maximumFractionDigits: 2 })} km` : t('m.noDistance')
  return `${formatDuration(s.time)} · ${dist} · ${v != null ? format(m.key, metricUnit(m), v) : t('ch.noValue')}`
}

const available = (key: typeof METRICS[number]['key']) => props.samples.some(s => s[key] != null)

function option(m: typeof METRICS[number]): EChartsOption {
  const s = selected.value
  const v = s ? valueOf(s, m.key) : null
  const isPace = m.key === 'pace' && !isSpeed.value
  return {
    animation: false,
    grid: { top: 5, right: 8, bottom: 0, left: 0, containLabel: true },
    tooltip: { trigger: 'axis', showContent: false, axisPointer: { type: 'line', lineStyle: { color: '#cbd5e1', type: 'dashed' } } },
    xAxis: { type: 'value', min: 'dataMin', max: 'dataMax', axisLine: { show: false }, axisTick: { show: false }, splitLine: { show: false }, axisLabel: { color: AXIS, fontSize: 10, formatter: (v: number) => formatDuration(v), hideOverlap: true } },
    yAxis: { type: 'value', scale: true, inverse: isPace, axisLine: { show: false }, axisTick: { show: false }, splitLine: { lineStyle: { color: GRID_LINE_STRONG, type: 'dashed' } },
      axisLabel: { color: AXIS, fontSize: 10, width: 40, formatter: (n: number) => (isPace ? formatPace(n).replace(' /km', '') : String(Math.round(n))) } },
    series: [{
      type: 'line', showSymbol: false, connectNulls: false, lineStyle: { width: 1.5, color: m.color }, itemStyle: { color: m.color },
      areaStyle: { color: m.color, opacity: 0.22, origin: isPace ? 'end' : 'auto' }, sampling: 'lttb',
      data: props.samples.map(sp => [sp.time, valueOf(sp, m.key)]),
      markLine: s ? { silent: true, symbol: 'none', label: { show: false }, lineStyle: { color: '#cbd5e1', type: 'dashed' }, data: [{ xAxis: s.time }] } : undefined,
      markPoint: s && v != null ? { symbol: 'circle', symbolSize: 9, itemStyle: { color: m.color, borderColor: '#fff', borderWidth: 1 }, label: { show: false }, data: [{ name: 'hover', coord: [s.time, v] }] } : undefined,
    }],
  }
}

/** Charts share the same x-domain (elapsed time); map the hovered time to the nearest sample index (binary search). */
function onHover(time: number | null) {
  const s = props.samples
  if (time == null || !s.length) return emit('hover', null)
  let lo = 0
  let hi = s.length - 1
  while (lo < hi) {
    const mid = (lo + hi) >> 1
    if (s[mid].time < time) lo = mid + 1
    else hi = mid
  }
  const prev = lo > 0 && Math.abs(s[lo - 1].time - time) <= Math.abs(s[lo].time - time) ? lo - 1 : lo
  emit('hover', prev)
}
</script>

<template>
  <div class="grid grid-cols-1 md:grid-cols-2 gap-3 mb-6">
    <section v-for="m in METRICS" :key="m.key" :aria-label="metricLabel(m)" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-3 min-w-0">
      <div class="flex flex-wrap justify-between gap-2 text-xs mb-2">
        <h2 class="text-xs font-normal text-slate-500 uppercase tracking-wider">{{ metricLabel(m) }}</h2>
        <span class="text-slate-300 tabular-nums">{{ readout(m) }}</span>
      </div>
      <p v-if="!available(m.key)" class="text-xs text-slate-500">{{ t('ch.noData') }}</p>
      <Chart :option="option(m)" :height="150" @hover="onHover" />
    </section>
  </div>
</template>
