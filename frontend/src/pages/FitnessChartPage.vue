<script setup lang="ts">
import { t } from '../i18n'
import { computed, ref } from 'vue'
import type { EChartsOption } from 'echarts'
import { useFitnessHistory } from '../composables/useFitnessHistory'
import { formatShortDate } from '../utils/formatters'
import Chart from '../components/Chart.vue'
import { baseGrid, categoryAxis, cssColor, tooltipStyle, valueAxis } from '../charts/echarts'

const RANGES = [{ label: t('fit.3m'), days: 90 }, { label: t('fit.6m'), days: 180 }, { label: t('fit.1y'), days: 365 }, { label: t('fit.all'), days: Infinity }]
const range = ref<number>(180)
const { history, current } = useFitnessHistory()

const data = computed(() => {
  if (range.value === Infinity) return history.value
  const cutoff = new Date()
  cutoff.setDate(cutoff.getDate() - range.value)
  const cut = cutoff.toISOString().slice(0, 10)
  return history.value.filter(p => p.date >= cut)
})
const tsbColor = computed(() => { const v = current.value?.tsb ?? 0; return v > 5 ? '#22c55e' : v < -20 ? '#ef4444' : v < -10 ? '#f97316' : '#eab308' })
const tsbLabel = computed(() => { const v = current.value?.tsb ?? 0; return v > 5 ? t('fit.rested') : v > -5 ? t('fit.optimal') : v > -20 ? t('fit.tired') : t('fit.veryTired') })

const option = computed<EChartsOption>(() => {
  const line = (name: string, key: 'ctl' | 'atl' | 'tsb', color: string, width: number, dashed = false) => ({
    name, type: 'line' as const, smooth: true, showSymbol: false, data: data.value.map(p => +p[key].toFixed(1)),
    lineStyle: { width, color, type: dashed ? ('dashed' as const) : ('solid' as const) }, itemStyle: { color },
    ...(key === 'tsb' ? { markLine: { silent: true, symbol: 'none', label: { show: false }, lineStyle: { color: '#475569', type: 'dashed' as const }, data: [{ yAxis: 0 }] } } : {}),
  })
  return {
    animation: false,
    grid: { ...baseGrid, top: 30, right: 20 },
    legend: { top: 0, textStyle: { color: '#94a3b8', fontSize: 12 }, icon: 'roundRect', itemHeight: 3 },
    tooltip: { trigger: 'axis', ...tooltipStyle },
    xAxis: categoryAxis(data.value.map(p => p.date), { axisLabel: { color: '#64748b', fontSize: 11, formatter: (v: string) => formatShortDate(v), interval: Math.max(0, Math.floor(data.value.length / 8)) } }),
    yAxis: valueAxis({ axisLabel: { color: '#64748b', fontSize: 11 } }),
    series: [line(t('dash.fitnessCtl'), 'ctl', cssColor(), 2), line(t('dash.fatigueAtl'), 'atl', '#f97316', 2), line(t('fit.formTsb'), 'tsb', '#22c55e', 1.5, true)],
  }
})
</script>

<template>
  <div class="flex-1 p-6 overflow-y-auto">
    <div class="flex flex-wrap gap-3 items-start justify-between mb-6">
      <div>
        <h1 class="text-xl font-bold text-slate-100">{{ t('fit.title') }}</h1>
        <p class="text-sm text-slate-500 mt-0.5">{{ t('fit.model') }}</p>
      </div>
      <div class="flex bg-slate-800 rounded-lg p-0.5 gap-0.5">
        <button v-for="r in RANGES" :key="r.days" class="px-3 py-1.5 rounded-md text-sm transition-colors" :class="range === r.days ? 'bg-primary text-white' : 'text-slate-400 hover:text-slate-200'" @click="range = r.days">{{ r.label }}</button>
      </div>
    </div>

    <div v-if="current" class="grid grid-cols-1 sm:grid-cols-3 gap-3 mb-6">
      <div class="bg-slate-800/60 border border-primary/20 rounded-xl p-4">
        <div class="text-xs text-slate-500 uppercase tracking-wider">{{ t('dash.fitnessCtl') }}</div>
        <div class="text-3xl font-bold text-primary mt-1">{{ Math.round(current.ctl) }}</div>
        <div class="text-xs text-slate-500 mt-1">{{ t('fit.chronic') }}</div>
      </div>
      <div class="bg-slate-800/60 border border-orange-500/20 rounded-xl p-4">
        <div class="text-xs text-slate-500 uppercase tracking-wider">{{ t('dash.fatigueAtl') }}</div>
        <div class="text-3xl font-bold text-orange-400 mt-1">{{ Math.round(current.atl) }}</div>
        <div class="text-xs text-slate-500 mt-1">{{ t('fit.acute') }}</div>
      </div>
      <div class="bg-slate-800/60 border border-green-500/20 rounded-xl p-4">
        <div class="text-xs text-slate-500 uppercase tracking-wider">{{ t('fit.formTsb') }}</div>
        <div class="text-3xl font-bold mt-1" :style="{ color: tsbColor }">{{ current.tsb > 0 ? '+' : '' }}{{ Math.round(current.tsb) }}</div>
        <div class="text-xs text-slate-500 mt-1">{{ tsbLabel }}</div>
      </div>
    </div>

    <div v-if="data.length > 0" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4"><Chart :option="option" :height="360" /></div>
    <div v-else class="text-center py-16 text-slate-500 text-sm">{{ t('fit.notEnough') }}</div>

    <div class="mt-6 bg-slate-800/40 border border-slate-700/50 rounded-xl p-4 text-xs text-slate-500 space-y-1">
      <p><span class="text-primary">{{ t('dash.fitnessCtl') }}</span> {{ t('fit.ctlNote') }}</p>
      <p><span class="text-orange-400">{{ t('dash.fatigueAtl') }}</span> {{ t('fit.atlNote') }}</p>
      <p><span class="text-green-400">{{ t('fit.formTsb') }}</span> {{ t('fit.tsbNote') }}</p>
    </div>
  </div>
</template>
