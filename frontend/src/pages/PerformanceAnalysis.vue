<script setup lang="ts">
import { t } from '../i18n'
import { computed } from 'vue'
import { storeToRefs } from 'pinia'
import type { EChartsOption } from 'echarts'
import { useActivityStore } from '../stores/activity'
import { formatDuration } from '../utils/formatters'
import { useAerobicEfficiency, useTriathlonBalance, useCadenceData, useVo2maxTrend, useConsistencyHeatmap, useWeeklyLoad } from '../composables/usePerformanceData'
import Chart from '../components/Chart.vue'
import { baseGrid, categoryAxis, cssColor, tooltipStyle, valueAxis } from '../charts/echarts'

const { activities } = storeToRefs(useActivityStore())
const ef = useAerobicEfficiency()
const balance = useTriathlonBalance(21)
const cadence = useCadenceData()
const vo2 = useVo2maxTrend()
const weeklyLoad = useWeeklyLoad(16)
const heatmap = useConsistencyHeatmap(28)

const avgWeeklyTSS = computed(() => {
  const w = weeklyLoad.value
  return w.length ? Math.round(w.slice(-8).reduce((s, x) => s + x.tss, 0) / Math.min(w.length, 8)) : 0
})
const vo2Label = computed(() => {
  const c = vo2.value.current
  return c ? (c >= 60 ? t('perf.elite') : c >= 55 ? t('perf.excellent') : c >= 48 ? t('perf.good') : c >= 42 ? t('perf.moderate') : t('perf.improvable')) : null
})

const insights = computed(() => {
  const out: { text: string; color: string }[] = []
  const swim = balance.value.find(b => b.key === 'swimming')
  if (swim && swim.actual < swim.ideal - 10) out.push({ text: t('perf.swimUnder'), color: '#ef4444' })
  const trend = ef.value.trendPct
  if (trend != null && trend > 2) out.push({ text: t('perf.efUp'), color: '#22c55e' })
  if (trend != null && trend < -2) out.push({ text: t('perf.efDown'), color: '#f97316' })
  if (weeklyLoad.value.filter(w => w.riskLevel === 'high').length >= 2) out.push({ text: t('perf.rampRisk'), color: '#f97316' })
  const active = heatmap.value.activeDaysCount
  if (active >= 20) out.push({ text: t('perf.consistencyGood'), color: '#22c55e' })
  else if (active < 12) out.push({ text: t('perf.moreFreq'), color: '#eab308' })
  const c = cadence.value
  if (c.length > 0 && c.filter(x => !x.optimal).length > c.length * 0.4) out.push({ text: t('perf.lowCadence'), color: '#eab308' })
  return out
})

const RAMP_COLOR: Record<string, string> = { ok: '#3b82f6', warn: '#eab308', high: '#ef4444' }
const axisLbl = { color: '#64748b', fontSize: 10 }
const grid = { ...baseGrid, top: 4, right: 8, left: 0 }

const efOption = computed<EChartsOption>(() => ({
  animation: false, grid,
  tooltip: { trigger: 'axis', ...tooltipStyle, valueFormatter: (v: unknown) => (v == null ? '–' : Number(v).toFixed(2)) },
  xAxis: categoryAxis(ef.value.data.map(d => d.month), { axisLabel: axisLbl }),
  yAxis: valueAxis({ scale: true }),
  series: [
    { name: t('perf.runEf'), type: 'line', smooth: true, connectNulls: true, symbolSize: 6, data: ef.value.data.map(d => d.run), lineStyle: { width: 2, color: '#ef4444' }, itemStyle: { color: '#ef4444' } },
    { name: t('perf.cycEf'), type: 'line', smooth: true, connectNulls: true, symbolSize: 6, data: ef.value.data.map(d => d.bike), lineStyle: { width: 2, color: '#f97316' }, itemStyle: { color: '#f97316' } },
  ],
}))

const cadenceOption = computed<EChartsOption>(() => ({
  animation: false, grid,
  tooltip: { trigger: 'item', ...tooltipStyle, formatter: (p: unknown) => { const v = (p as { value: number[] }).value; return t('perf.cadenceTip', { c: v[0], v: v[1] }) } },
  xAxis: { type: 'value', scale: true, ...{ axisLine: { show: false }, axisTick: { show: false } }, axisLabel: { ...axisLbl, formatter: '{value} spm' }, splitLine: { lineStyle: { color: '#334155', type: 'dashed' } } },
  yAxis: valueAxis({ scale: true, axisLabel: { ...axisLbl, formatter: '{value} km/h' } }),
  series: [{
    type: 'scatter', symbolSize: 7,
    data: cadence.value.map(c => ({ value: [c.cadencia, c.velocidad], itemStyle: { color: c.optimal ? '#22c55e' : '#ef4444', opacity: 0.7 } })),
    markArea: { silent: true, itemStyle: { color: 'rgba(34,197,94,0.08)' }, data: [[{ xAxis: 170 }, { xAxis: 180 }]] },
    markLine: { silent: true, symbol: 'none', label: { show: false }, lineStyle: { color: 'rgba(34,197,94,0.5)', type: 'dashed' }, data: [{ xAxis: 170 }, { xAxis: 180 }] },
  }],
}))

const vo2Option = computed<EChartsOption>(() => ({
  animation: false, grid,
  tooltip: { trigger: 'axis', ...tooltipStyle, valueFormatter: (v: unknown) => Number(v).toFixed(1) },
  xAxis: categoryAxis(vo2.value.points.map(p => p.date), { axisLabel: { ...axisLbl, interval: Math.max(0, Math.floor(vo2.value.points.length / 6)) } }),
  yAxis: valueAxis({ scale: true }),
  series: [{
    name: 'VO2max', type: 'line', smooth: true, symbolSize: 6, data: vo2.value.points.map(p => p.vo2max), lineStyle: { width: 2, color: '#a855f7' }, itemStyle: { color: '#a855f7' },
    markArea: { silent: true, data: [[{ yAxis: 55, itemStyle: { color: 'rgba(34,197,94,0.05)' } }, { yAxis: 70 }], [{ yAxis: 48, itemStyle: { color: cssColor() + '0d' } }, { yAxis: 55 }]] },
  }],
}))

const loadOption = computed<EChartsOption>(() => ({
  animation: false, grid,
  tooltip: { trigger: 'axis', axisPointer: { type: 'shadow' }, ...tooltipStyle, valueFormatter: (v: unknown) => `${v} TSS` },
  xAxis: categoryAxis(weeklyLoad.value.map(w => w.week), { axisLabel: axisLbl }),
  yAxis: valueAxis(),
  series: [{
    name: 'TSS', type: 'bar',
    data: weeklyLoad.value.map(w => ({ value: w.tss, itemStyle: { color: w.riskLevel === 'ok' ? cssColor() : RAMP_COLOR[w.riskLevel], borderRadius: [3, 3, 0, 0] } })),
    markLine: { silent: true, symbol: 'none', lineStyle: { color: '#475569', type: 'dashed' }, label: { formatter: t('perf.avgLine'), color: '#64748b', fontSize: 9 }, data: [{ yAxis: avgWeeklyTSS.value }] },
  }],
}))

const HEAT = [
  { sport: 'running', emoji: '🏃', rgb: '239,68,68' },
  { sport: 'cycling', emoji: '🚴', rgb: '249,115,22' },
  { sport: 'swimming', emoji: '🏊', rgb: '59,130,246' },
] as const
function heatRow(sport: 'running' | 'cycling' | 'swimming') {
  const data = heatmap.value.bySport[sport]
  const max = Math.max(...data, 0.01)
  return data.map((h, i) => ({ h, i, max }))
}
const balanceColor = (gap: number) => (Math.abs(gap) < 8 ? '#22c55e' : Math.abs(gap) < 15 ? '#eab308' : '#ef4444')
</script>

<template>
  <div v-if="activities.length === 0" class="flex-1 flex items-center justify-center text-slate-500 text-sm">{{ t('perf.empty') }}</div>
  <div v-else class="flex-1 p-6 overflow-y-auto">
    <h1 class="text-xl font-bold text-slate-100 mb-1">{{ t('perf.title') }}</h1>
    <p class="text-sm text-slate-500 mb-5">{{ t('perf.subtitle') }}</p>

    <div v-if="insights.length" class="flex flex-wrap gap-2 mb-6">
      <div v-for="(ins, i) in insights" :key="i" class="text-xs px-2.5 py-1 rounded-full border" :style="{ borderColor: ins.color + '40', background: ins.color + '12', color: ins.color }">{{ ins.text }}</div>
    </div>

    <div class="grid grid-cols-1 sm:grid-cols-2 gap-4">
      <section class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-5">
        <div class="mb-4">
          <div class="text-sm font-medium text-slate-200">{{ t('perf.ef') }}</div>
          <div class="text-xs text-slate-500 mt-0.5">{{ ef.trendPct != null ? t('perf.efTrend', { pct: (ef.trendPct > 0 ? '+' : '') + ef.trendPct }) : t('perf.efHint') }}</div>
        </div>
        <Chart v-if="ef.data.some(d => d.run || d.bike)" :option="efOption" :height="200" />
        <div v-else class="h-48 flex items-center justify-center text-slate-600 text-sm">{{ t('perf.notEnough') }}</div>
        <p class="text-xs text-slate-600 mt-2">{{ t('perf.efNote') }}</p>
      </section>

      <section class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-5">
        <div class="mb-4">
          <div class="text-sm font-medium text-slate-200">{{ t('perf.balance') }}</div>
          <div class="text-xs text-slate-500 mt-0.5">{{ t('perf.balanceNote') }}</div>
        </div>
        <div class="space-y-4 py-2">
          <div v-for="row in balance" :key="row.sport">
            <div class="flex justify-between text-xs mb-1">
              <span class="text-slate-300">{{ row.emoji }} {{ row.sport }}</span>
              <span :style="{ color: balanceColor(row.gap) }">{{ row.actual }}% real · {{ row.ideal }}% ideal · {{ row.gap > 0 ? '+' : '' }}{{ row.gap }}pp · {{ row.hours }}h</span>
            </div>
            <div class="relative h-2.5 bg-slate-700 rounded-full">
              <div class="h-2.5 rounded-full" :style="{ width: `${Math.min(row.actual, 100)}%`, background: balanceColor(row.gap) }" />
              <div class="absolute top-0 h-2.5 w-0.5 bg-slate-300" :style="{ left: `${row.ideal}%` }" />
            </div>
          </div>
        </div>
        <p class="text-xs text-slate-600 mt-3">{{ t('perf.balanceLegend') }}</p>
      </section>

      <section class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-5">
        <div class="mb-4">
          <div class="text-sm font-medium text-slate-200">{{ t('perf.cadence') }}</div>
          <div class="text-xs text-slate-500 mt-0.5">{{ t('perf.cadenceNote') }}</div>
        </div>
        <Chart v-if="cadence.length" :option="cadenceOption" :height="200" />
        <div v-else class="h-48 flex items-center justify-center text-slate-600 text-sm">{{ t('perf.noCadence') }}</div>
      </section>

      <section class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-5">
        <div class="mb-4">
          <div class="text-sm font-medium text-slate-200">{{ t('perf.vo2Trend') }}</div>
          <div class="text-xs text-slate-500 mt-0.5">{{ vo2.current ? `Actual: ${vo2.current.toFixed(1)} ml/kg/min — ${vo2Label}` : t('perf.garminEstimate') }}</div>
        </div>
        <Chart v-if="vo2.points.length > 1" :option="vo2Option" :height="200" />
        <div v-else class="h-48 flex items-center justify-center text-slate-600 text-sm">{{ vo2.points.length === 0 ? t('perf.noVo2') : t('perf.fewMeasures') }}</div>
        <div class="flex gap-3 mt-2 flex-wrap">
          <span v-for="[r, l, c] in [['≥60', t('perf.elite'), '#22c55e'], ['55–59', t('perf.excellent'), '#3b82f6'], ['48–54', t('perf.good'), '#eab308'], ['<48', t('perf.improvable'), '#ef4444']]" :key="r" class="text-xs" :style="{ color: c }">{{ r }} {{ l }}</span>
        </div>
      </section>

      <section class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-5">
        <div class="mb-4">
          <div class="text-sm font-medium text-slate-200">{{ t('perf.weeklyTss') }}</div>
          <div class="text-xs text-slate-500 mt-0.5">{{ t('perf.avgWeeks', { n: avgWeeklyTSS }) }}</div>
        </div>
        <Chart v-if="weeklyLoad.length" :option="loadOption" :height="200" />
        <div v-else class="h-48 flex items-center justify-center text-slate-600 text-sm">{{ t('perf.notEnough') }}</div>
      </section>

      <section class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-5">
        <div class="mb-4">
          <div class="text-sm font-medium text-slate-200">{{ t('perf.consistency') }}</div>
          <div class="text-xs text-slate-500 mt-0.5">{{ t('perf.activeDays', { n: heatmap.activeDaysCount }) }}</div>
        </div>
        <div class="space-y-2 py-1">
          <div v-for="s in HEAT" :key="s.sport" class="flex items-center gap-2">
            <div class="w-5 text-sm">{{ s.emoji }}</div>
            <div class="flex gap-0.5 flex-1">
              <div v-for="c in heatRow(s.sport)" :key="c.i" class="flex-1 rounded-sm" :style="{ height: '20px', background: c.h > 0 ? `rgba(${s.rgb},${0.15 + (c.h / c.max) * 0.85})` : 'rgba(51,65,85,0.3)' }" :title="`${heatmap.dates[c.i]}: ${c.h > 0 ? formatDuration(c.h * 3600) : '–'}`" />
            </div>
          </div>
          <div class="flex gap-0.5 pl-7">
            <div v-for="(d, i) in heatmap.dates" :key="i" class="flex-1" :class="{ 'text-center': i % 7 === 0 }" style="font-size: 8px; color: #475569">{{ i % 7 === 0 ? d.slice(3) : '' }}</div>
          </div>
        </div>
      </section>
    </div>
  </div>
</template>
