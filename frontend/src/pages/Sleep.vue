<script setup lang="ts">
import { t } from '../i18n'
import { computed, ref } from 'vue'
import { storeToRefs } from 'pinia'
import type { EChartsOption } from 'echarts'
import { useActivityStore } from '../stores/activity'
import { sleepHrs as hrs, sleepScoreColor as scoreColor } from '../utils/sleep'
import SleepCard from '../components/SleepCard.vue'
import Chart from '../components/Chart.vue'
import { baseGrid, categoryAxis, cssColor, tooltipStyle, valueAxis } from '../charts/echarts'

const { sleep } = storeToRefs(useActivityStore())
const view = ref<'charts' | 'list'>('charts')

const chartData = computed(() => sleep.value.slice(-30).map(e => ({
  date: e.date.slice(5),
  deep: +(e.deepSeconds / 3600).toFixed(2), rem: +(e.remSeconds / 3600).toFixed(2), light: +(e.lightSeconds / 3600).toFixed(2),
  score: e.score ?? null, hrv: e.avgHRV ?? null,
})))
const mean = (xs: number[]) => (xs.length ? xs.reduce((a, b) => a + b, 0) / xs.length : null)
const avgDuration = computed(() => mean(sleep.value.map(e => e.durationSeconds)) ?? 0)
const avgScore = computed(() => mean(sleep.value.flatMap(e => (e.score != null ? [e.score] : []))))
const avgHRV = computed(() => mean(sleep.value.flatMap(e => (e.avgHRV != null ? [e.avgHRV] : []))))
const totalHours = computed(() => chartData.value.reduce((s, d) => s + (d.deep + d.rem + d.light) * 3600, 0))
const hasScore = computed(() => chartData.value.some(d => d.score != null))
const hasHrv = computed(() => chartData.value.some(d => d.hrv != null))
const xAxis = computed(() => categoryAxis(chartData.value.map(d => d.date), { axisLabel: { color: '#64748b', fontSize: 9, interval: 4 } }))
const grid = { ...baseGrid, top: 4, right: 8, left: 0 }

const stacks = [['deep', t('sl.deepCap'), '#6366f1'], ['rem', 'REM', '#a855f7'], ['light', t('sl.lightCap'), '#475569']] as const
const durationOption = computed<EChartsOption>(() => ({
  animation: false, grid,
  tooltip: {
    trigger: 'axis', axisPointer: { type: 'shadow' }, ...tooltipStyle,
    formatter: (params: unknown) => {
      const ps = params as { axisValue: string; seriesName: string; value: number; color: string }[]
      const total = ps.reduce((s, p) => s + p.value, 0)
      return `<div style="color:#64748b;margin-bottom:4px">${ps[0].axisValue}</div>` +
        ps.map(p => `<div style="display:flex;justify-content:space-between;gap:12px;color:${p.color}"><span>${p.seriesName}</span><span>${p.value.toFixed(1)} h</span></div>`).join('') +
        `<div style="border-top:1px solid #334155;margin-top:4px;padding-top:4px;display:flex;justify-content:space-between;color:#94a3b8"><span>{{ t('common.total') }}</span><span>${total.toFixed(1)} h</span></div>`
    },
  },
  xAxis: xAxis.value, yAxis: valueAxis({ min: 0, max: 10 }),
  series: stacks.map(([key, name, color], i) => ({
    name, type: 'bar' as const, stack: 'a', data: chartData.value.map(d => d[key]),
    itemStyle: { color, borderRadius: i === 2 ? [3, 3, 0, 0] : 0 },
  })),
}))

function areaOption(key: 'score' | 'hrv', name: string, color: string, max?: number): EChartsOption {
  return {
    animation: false, grid,
    tooltip: { trigger: 'axis', ...tooltipStyle },
    xAxis: xAxis.value, yAxis: valueAxis({ min: 0, ...(max ? { max } : {}) }),
    series: [{
      name, type: 'line', smooth: true, showSymbol: false, connectNulls: true, data: chartData.value.map(d => d[key]),
      lineStyle: { width: 1.5, color }, itemStyle: { color },
      areaStyle: { color: { type: 'linear', x: 0, y: 0, x2: 0, y2: 1, colorStops: [{ offset: 0.05, color: color + '4d' }, { offset: 0.95, color: color + '05' }] } },
    }],
  }
}
const scoreOption = computed(() => areaOption('score', t('sl.scoreShort'), cssColor(), 100))
const hrvOption = computed(() => areaOption('hrv', 'HRV', '#06b6d4'))
</script>

<template>
  <div v-if="sleep.length === 0" class="flex-1 flex items-center justify-center text-slate-500 text-sm">{{ t('sl.empty') }}</div>
  <div v-else class="flex-1 p-6 overflow-y-auto">
    <div class="flex flex-wrap gap-3 items-start justify-between mb-6">
      <div>
        <h1 class="text-xl font-bold text-slate-100">{{ t('nav.sleep') }}</h1>
        <p class="text-sm text-slate-500 mt-0.5">{{ sleep.length }} noches registradas</p>
      </div>
      <div class="flex bg-slate-800 rounded-lg p-0.5 gap-0.5">
        <button v-for="v in (['charts', 'list'] as const)" :key="v" class="px-3 py-1.5 rounded-md text-sm transition-colors" :class="view === v ? 'bg-primary text-white' : 'text-slate-400 hover:text-slate-200'" @click="view = v">
          {{ v === 'charts' ? t('sl.charts') : '📋 Lista' }}
        </button>
      </div>
    </div>

    <div class="grid grid-cols-2 sm:grid-cols-3 gap-3 mb-6">
      <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 text-center"><div class="text-2xl font-bold text-slate-100">{{ hrs(avgDuration) }}</div><div class="text-xs text-slate-500 mt-1">{{ t('sl.avgDuration') }}</div></div>
      <div v-if="avgScore != null" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 text-center"><div class="text-2xl font-bold" :style="{ color: scoreColor(Math.round(avgScore)) }">{{ avgScore.toFixed(0) }}</div><div class="text-xs text-slate-500 mt-1">{{ t('sl.avgScore') }}</div></div>
      <div v-if="avgHRV != null" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 text-center"><div class="text-2xl font-bold text-cyan-400">{{ avgHRV.toFixed(0) }}</div><div class="text-xs text-slate-500 mt-1">{{ t('sl.avgHrv') }}</div></div>
    </div>

    <div v-if="view === 'charts'" class="space-y-4">
      <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
        <div class="text-xs text-slate-500 uppercase tracking-wider mb-3">{{ t('sl.last30') }}</div>
        <Chart :option="durationOption" :height="140" />
        <div class="flex gap-4 mt-2 justify-between items-center">
          <div class="flex gap-4">
            <div v-for="[, l, c] in stacks" :key="l" class="flex items-center gap-1.5"><div class="w-2 h-2 rounded-full" :style="{ background: c }" /><span class="text-xs font-medium" :style="{ color: c }">{{ l }}</span></div>
          </div>
          <div class="text-xs text-slate-500">{{ t('common.totalColon') }} <span class="text-slate-300 font-medium">{{ hrs(totalHours) }}</span></div>
        </div>
      </div>
      <div v-if="hasScore" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
        <div class="text-xs text-slate-500 uppercase tracking-wider mb-3">{{ t('sl.score') }}</div>
        <Chart :option="scoreOption" :height="120" />
      </div>
      <div v-if="hasHrv" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
        <div class="text-xs text-slate-500 uppercase tracking-wider mb-3">{{ t('sl.hrv') }}</div>
        <Chart :option="hrvOption" :height="120" />
      </div>
    </div>
    <div v-else class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3"><SleepCard v-for="e in [...sleep].reverse()" :key="e.date" :entry="e" /></div>
  </div>
</template>
