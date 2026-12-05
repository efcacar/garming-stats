<script setup lang="ts">
import { computed, ref } from 'vue'
import { storeToRefs } from 'pinia'
import type { EChartsOption } from 'echarts'
import { useActivityStore } from '../stores/activity'
import type { WeightEntry } from '../types/garmin'
import Chart from '../components/Chart.vue'
import { baseGrid, categoryAxis, cssColor, tooltipStyle, valueAxis } from '../charts/echarts'

type BodyMetricKey = 'bmi' | 'bodyFatPct' | 'muscleMassKg' | 'bodyWaterPct' | 'boneMassKg' | 'visceralFat' | 'metabolicAge'
const BODY_METRICS: { key: BodyMetricKey; label: string; color: string; fmt: (v: number) => string }[] = [
  { key: 'bmi', label: 'IMC', color: '#22d3ee', fmt: v => v.toFixed(1) },
  { key: 'bodyFatPct', label: '% Grasa', color: '#f97316', fmt: v => `${v.toFixed(1)}%` },
  { key: 'muscleMassKg', label: 'Masa muscular', color: '#10b981', fmt: v => `${v.toFixed(1)} kg` },
  { key: 'bodyWaterPct', label: '% Agua corporal', color: '#3b82f6', fmt: v => `${v.toFixed(1)}%` },
  { key: 'boneMassKg', label: 'Masa ósea', color: '#a78bfa', fmt: v => `${v.toFixed(1)} kg` },
  { key: 'visceralFat', label: 'Grasa visceral', color: '#ef4444', fmt: v => v.toFixed(1) },
  { key: 'metabolicAge', label: 'Edad metabólica', color: '#f59e0b', fmt: v => `${Math.round(v)}` },
]

const fmtKg = (v: number) => `${v.toFixed(1)} kg`
const round1 = (v: number) => Number(v.toFixed(1))
const fmtDate = (d: string) => new Date(`${d}T00:00:00`).toLocaleDateString('es-ES', { day: '2-digit', month: 'short', year: 'numeric' })
const daysDiff = (a: string, b: string) => Math.round((new Date(`${a}T00:00:00`).getTime() - new Date(`${b}T00:00:00`).getTime()) / 86400000)

function movingAverage(values: number[], size: number) {
  return values.map((_, i) => {
    const w = values.slice(Math.max(0, i - size + 1), i + 1)
    return Number((w.reduce((s, v) => s + v, 0) / w.length).toFixed(2))
  })
}
function findClosestPast(entries: WeightEntry[], target: string, minDays: number) {
  for (let i = entries.length - 1; i >= 0; i--) if (daysDiff(target, entries[i].date) >= minDays) return entries[i]
  return null
}

const { weight } = storeToRefs(useActivityStore())
const fromDate = ref('')
const toDate = ref('')
const hasFilter = computed(() => Boolean(fromDate.value || toDate.value))
const rangeLabel = computed(() => (hasFilter.value ? `Rango activo: ${fromDate.value || 'inicio'} → ${toDate.value || 'hoy'}` : null))
const filtered = computed(() => weight.value.filter(e => !(fromDate.value && e.date < fromDate.value) && !(toDate.value && e.date > toDate.value)))
const last180 = computed(() => filtered.value.slice(-180))
const values = computed(() => last180.value.map(e => e.weightKg))
const trend = computed(() => movingAverage(values.value, 7))
const latest = computed(() => filtered.value[filtered.value.length - 1])
const first = computed(() => filtered.value[0])
const minW = computed(() => Math.min(...values.value))
const maxW = computed(() => Math.max(...values.value))
const delta30 = computed(() => { const p = findClosestPast(filtered.value, latest.value.date, 30); return p ? latest.value.weightKg - p.weightKg : null })
const delta90 = computed(() => { const p = findClosestPast(filtered.value, latest.value.date, 90); return p ? latest.value.weightKg - p.weightKg : null })
const yMin = computed(() => Math.floor((Math.min(...values.value, ...trend.value) - 1) * 2) / 2)
const yMax = computed(() => Math.ceil((Math.max(...values.value, ...trend.value) + 1) * 2) / 2)
const lastBodyFat = computed(() => [...filtered.value].reverse().find(e => e.bodyFatPct != null))
const lastBone = computed(() => [...filtered.value].reverse().find(e => e.boneMassKg != null))
const recent = computed(() => [...filtered.value].reverse().slice(0, 20).map((e, i, arr) => {
  const prev = arr[i + 1]
  return { e, delta: prev ? round1(round1(e.weightKg) - round1(prev.weightKg)) : null }
}))

const composition = computed(() => BODY_METRICS.map(m => {
  const points = last180.value.filter(e => e[m.key] != null).map(e => ({ date: e.date, d: e.date.slice(5), value: Number(e[m.key]), weightKg: e.weightKg }))
  const lastPoint = points[points.length - 1]
  return { ...m, points, latestValue: lastPoint?.value ?? null, latestDate: lastPoint?.date ?? null }
}).filter(m => m.points.length > 0))

const weightOption = computed<EChartsOption>(() => {
  const primary = cssColor()
  const d = last180.value
  return {
    animation: false,
    grid: { ...baseGrid, top: 6, right: 10, left: 0 },
    tooltip: {
      trigger: 'axis', ...tooltipStyle,
      formatter: (p: unknown) => {
        const ps = p as { dataIndex: number; seriesName: string; value: number; color: string }[]
        const row = d[ps[0].dataIndex]
        return `<div style="color:#64748b">${fmtDate(row.date)}</div>` + ps.map(x => `<div style="color:${x.color}">${x.seriesName}: ${fmtKg(x.value)}</div>`).join('')
      },
    },
    xAxis: categoryAxis(d.map(e => e.date.slice(5)), { axisLabel: { color: '#64748b', fontSize: 10, interval: Math.max(Math.floor(d.length / 8), 1) } }),
    yAxis: valueAxis({ min: yMin.value, max: yMax.value }),
    series: [
      { name: 'Peso', type: 'line', smooth: true, showSymbol: false, data: values.value, lineStyle: { width: 2, color: primary }, itemStyle: { color: primary },
        areaStyle: { color: { type: 'linear', x: 0, y: 0, x2: 0, y2: 1, colorStops: [{ offset: 0.05, color: primary + '40' }, { offset: 0.95, color: primary + '08' }] } },
        markLine: { silent: true, symbol: 'none', label: { show: false }, lineStyle: { color: '#334155', type: 'dashed' }, data: [{ yAxis: latest.value.weightKg }] } },
      { name: 'Tendencia 7d', type: 'line', smooth: true, showSymbol: false, data: trend.value, lineStyle: { width: 1.8, color: '#f59e0b', type: 'dashed' }, itemStyle: { color: '#f59e0b' } },
    ],
  }
})

function metricOption(m: (typeof composition.value)[number]): EChartsOption {
  const primary = cssColor()
  return {
    animation: false,
    grid: { ...baseGrid, top: 4, right: 6, left: 0 },
    tooltip: {
      trigger: 'axis', ...tooltipStyle,
      formatter: (p: unknown) => {
        const row = m.points[(p as { dataIndex: number }[])[0].dataIndex]
        return `<div style="color:#64748b">${fmtDate(row.date)}</div><div style="color:${m.color}">${m.label}: ${m.fmt(row.value)}</div><div style="color:#94a3b8">Peso: ${fmtKg(row.weightKg)}</div>`
      },
    },
    xAxis: categoryAxis(m.points.map(p => p.d), { axisLabel: { color: '#64748b', fontSize: 9, interval: Math.max(Math.floor(m.points.length / 6), 1) } }),
    yAxis: [valueAxis({ scale: true, axisLabel: { color: '#64748b', fontSize: 9 } }), { type: 'value' as const, show: false, min: yMin.value, max: yMax.value }],
    series: [
      { type: 'line', yAxisIndex: 1, smooth: true, showSymbol: false, silent: true, data: m.points.map(p => p.weightKg), lineStyle: { width: 1.2, color: primary, type: 'dashed', opacity: 0.6 }, itemStyle: { color: primary } },
      { type: 'line', yAxisIndex: 0, smooth: true, showSymbol: false, connectNulls: true, data: m.points.map(p => p.value), lineStyle: { width: 2, color: m.color }, itemStyle: { color: m.color } },
    ],
  }
}
const dateInput = 'mt-1 w-full bg-slate-900 border border-slate-700 rounded-md px-3 py-2 text-slate-200'
function reset() { fromDate.value = ''; toDate.value = '' }
</script>

<template>
  <div v-if="weight.length === 0" class="flex-1 flex items-center justify-center text-slate-500 text-sm">Sin datos de peso. Sincroniza tu cuenta de Garmin desde Ajustes.</div>
  <div v-else class="flex-1 p-6 overflow-y-auto">
    <div v-if="filtered.length > 0" class="flex flex-wrap items-start justify-between gap-3 mb-6">
      <div>
        <h1 class="text-xl font-bold text-slate-100">Peso</h1>
        <p class="text-sm text-slate-500 mt-0.5">{{ filtered.length }} mediciones · desde {{ fmtDate(first.date) }} hasta {{ fmtDate(latest.date) }}</p>
      </div>
      <div class="text-right">
        <div class="text-xs text-slate-500 uppercase tracking-wider mb-1">Último registro</div>
        <div class="text-3xl font-black text-primary">{{ fmtKg(latest.weightKg) }}</div>
        <div class="text-xs text-slate-500">{{ fmtDate(latest.date) }}</div>
      </div>
    </div>

    <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 mb-6">
      <div class="text-xs text-slate-500 uppercase tracking-wider mb-3">Filtrar por fechas</div>
      <div class="grid grid-cols-1 sm:grid-cols-2 gap-3 items-end">
        <label class="text-xs text-slate-400">Desde<input v-model="fromDate" type="date" :min="weight[0]?.date" :max="weight[weight.length - 1]?.date" :class="dateInput"></label>
        <label class="text-xs text-slate-400">Hasta<input v-model="toDate" type="date" :min="weight[0]?.date" :max="weight[weight.length - 1]?.date" :class="dateInput"></label>
        <div class="sm:col-span-2 flex flex-col items-start gap-1">
          <button type="button" :disabled="!hasFilter" :title="hasFilter ? 'Quitar rango de fechas aplicado' : 'No hay filtro aplicado'" class="text-xs font-medium underline underline-offset-4 decoration-transparent transition-colors" :class="hasFilter ? 'text-primary hover:decoration-current' : 'text-slate-500 cursor-not-allowed'" @click="reset">Restablecer fechas</button>
          <div v-if="rangeLabel" class="text-xs text-slate-500 text-left">{{ rangeLabel }}</div>
        </div>
      </div>
    </div>

    <div v-if="filtered.length === 0" class="flex items-center justify-center text-slate-500 text-sm py-12">No hay registros de peso en ese rango de fechas.</div>

    <template v-else>
      <div class="grid grid-cols-2 sm:grid-cols-4 gap-3 mb-6">
        <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 text-center"><div class="text-2xl font-bold text-slate-100">{{ fmtKg(minW) }}</div><div class="text-xs text-slate-500 mt-1">Mínimo (180 días)</div></div>
        <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 text-center"><div class="text-2xl font-bold text-slate-100">{{ fmtKg(maxW) }}</div><div class="text-xs text-slate-500 mt-1">Máximo (180 días)</div></div>
        <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 text-center">
          <div class="text-2xl font-bold" :class="delta30 != null && delta30 <= 0 ? 'text-green-400' : 'text-amber-400'">{{ delta30 == null ? '–' : `${delta30 > 0 ? '+' : ''}${delta30.toFixed(1)} kg` }}</div>
          <div class="text-xs text-slate-500 mt-1">Cambio 30 días</div>
        </div>
        <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 text-center">
          <div class="text-2xl font-bold" :class="delta90 != null && delta90 <= 0 ? 'text-green-400' : 'text-amber-400'">{{ delta90 == null ? '–' : `${delta90 > 0 ? '+' : ''}${delta90.toFixed(1)} kg` }}</div>
          <div class="text-xs text-slate-500 mt-1">Cambio 90 días</div>
        </div>
      </div>

      <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 mb-6">
        <div class="text-xs text-slate-500 uppercase tracking-wider mb-3">Evolución de peso · últimos 180 registros</div>
        <Chart :option="weightOption" :height="250" />
        <div class="flex items-center gap-4 mt-2 text-xs">
          <div class="flex items-center gap-1.5 text-slate-300"><span class="inline-block w-2 h-2 rounded-full bg-primary" />Peso diario</div>
          <div class="flex items-center gap-1.5 text-amber-300"><span class="inline-block w-2 h-2 rounded-full" style="background: #f59e0b" />Tendencia (media 7 días)</div>
        </div>
      </div>

      <div v-if="composition.length" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 mb-6">
        <div class="text-xs text-slate-500 uppercase tracking-wider mb-4">Evolución de composición corporal</div>
        <div class="grid grid-cols-1 lg:grid-cols-2 gap-4">
          <div v-for="m in composition" :key="m.key" class="bg-slate-900/50 border border-slate-700/40 rounded-lg p-3">
            <div class="flex items-center justify-between mb-2">
              <div class="text-sm font-medium" :style="{ color: m.color }">{{ m.label }}</div>
              <div class="text-right">
                <div class="text-sm font-semibold text-slate-100">{{ m.latestValue != null ? m.fmt(m.latestValue) : '–' }}</div>
                <div class="text-[11px] text-slate-500">{{ m.latestDate ? fmtDate(m.latestDate) : '' }}</div>
              </div>
            </div>
            <Chart :option="metricOption(m)" :height="120" />
          </div>
        </div>
        <div class="mt-3 text-xs text-slate-500">En cada gráfica: línea sólida = métrica corporal, línea punteada = peso total.</div>
      </div>

      <div class="grid grid-cols-1 lg:grid-cols-2 gap-4">
        <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
          <div class="text-xs text-slate-500 uppercase tracking-wider mb-3">Composición corporal</div>
          <div class="grid grid-cols-2 gap-3 text-sm">
            <div v-for="[label, value] in ([
              ['IMC', latest.bmi != null ? latest.bmi.toFixed(1) : '–'],
              ['% Grasa', lastBodyFat?.bodyFatPct != null ? `${lastBodyFat.bodyFatPct.toFixed(1)}%` : '–'],
              ['Masa muscular', latest.muscleMassKg != null ? fmtKg(latest.muscleMassKg) : '–'],
              ['Agua corporal', latest.bodyWaterPct != null ? `${latest.bodyWaterPct.toFixed(1)}%` : '–'],
              ['Masa ósea', lastBone?.boneMassKg != null ? fmtKg(lastBone.boneMassKg) : '–'],
              ['Edad metabólica', latest.metabolicAge != null ? `${Math.round(latest.metabolicAge)}` : '–'],
            ] as [string, string][])" :key="label" class="bg-slate-900/60 border border-slate-700/40 rounded-lg px-3 py-2">
              <div class="text-xs text-slate-500">{{ label }}</div>
              <div class="text-sm font-semibold text-slate-200 mt-0.5">{{ value }}</div>
            </div>
          </div>
        </div>

        <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
          <div class="text-xs text-slate-500 uppercase tracking-wider mb-3">Últimos registros (delta vs medida anterior)</div>
          <div class="space-y-2 max-h-64 overflow-y-auto pr-1">
            <div v-for="({ e, delta }, idx) in recent" :key="`${e.date}-${e.timestamp ?? idx}`" class="flex items-center justify-between bg-slate-900/60 border border-slate-700/40 rounded-lg px-3 py-2">
              <div>
                <div class="text-sm text-slate-200">{{ fmtDate(e.date) }}</div>
                <div class="text-xs text-slate-500">{{ e.bmi != null ? `IMC ${e.bmi.toFixed(1)}` : 'Sin IMC' }}</div>
              </div>
              <div class="text-right">
                <div class="text-sm font-semibold text-slate-100">{{ fmtKg(e.weightKg) }}</div>
                <div class="text-xs" :class="delta == null ? 'text-slate-500' : delta <= 0 ? 'text-green-400' : 'text-amber-400'">{{ delta == null ? '–' : `${delta > 0 ? '+' : ''}${delta.toFixed(1)} kg` }}</div>
              </div>
            </div>
          </div>
        </div>
      </div>
    </template>
  </div>
</template>
