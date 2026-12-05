<script setup lang="ts">
import { t } from '../i18n'
import { computed } from 'vue'
import type { EChartsOption } from 'echarts'
import Chart from './Chart.vue'
import { baseGrid, categoryAxis, cssColor, tooltipStyle, valueAxis } from '../charts/echarts'

const props = defineProps<{ coords: number[][] }>()
const emit = defineEmits<{ hover: [idx: number | null] }>()

function haversineKm(a: number[], b: number[]): number {
  const R = 6371
  const dLat = ((b[0] - a[0]) * Math.PI) / 180
  const dLon = ((b[1] - a[1]) * Math.PI) / 180
  const x = Math.sin(dLat / 2) ** 2 + Math.cos((a[0] * Math.PI) / 180) * Math.cos((b[0] * Math.PI) / 180) * Math.sin(dLon / 2) ** 2
  return R * 2 * Math.atan2(Math.sqrt(x), Math.sqrt(1 - x))
}

const data = computed(() => {
  const coords = props.coords
  if (!coords.length || !coords.some(c => c.length >= 3)) return []
  let dist = 0
  return coords
    .map((c, i) => {
      if (i > 0) dist += haversineKm(coords[i - 1], c)
      return { idx: i, dist: +dist.toFixed(2), ele: c[2] ?? null }
    })
    .filter((d): d is { idx: number; dist: number; ele: number } => d.ele != null)
})

const option = computed<EChartsOption>(() => {
  const eles = data.value.map(d => d.ele)
  const primary = cssColor()
  return {
    animation: false,
    grid: { ...baseGrid, top: 4, right: 8, bottom: 0, left: 0 },
    tooltip: { trigger: 'axis', ...tooltipStyle, axisPointer: { type: 'line', lineStyle: { color: '#475569' } }, formatter: (p: unknown) => {
      const item = (p as { value: [number, number] }[])[0]
      return t('el.tooltip', { km: item.value[0], m: item.value[1] })
    } },
    xAxis: { ...categoryAxis(data.value.map(d => d.dist), { axisLabel: { color: '#64748b', fontSize: 10, formatter: (v: string) => `${v} km`, interval: Math.max(1, Math.floor(data.value.length / 6)) } }) },
    yAxis: valueAxis({ min: Math.floor(Math.min(...eles) - 5), max: Math.ceil(Math.max(...eles) + 10), axisLabel: { color: '#64748b', fontSize: 10, formatter: '{value}m' } }),
    series: [{
      type: 'line', showSymbol: false, smooth: true, lineStyle: { width: 1.5, color: primary }, itemStyle: { color: primary },
      areaStyle: { color: { type: 'linear', x: 0, y: 0, x2: 0, y2: 1, colorStops: [{ offset: 0.05, color: primary + '59' }, { offset: 0.95, color: primary + '08' }] } },
      data: data.value.map(d => [d.dist, d.ele]),
    }],
  }
})

function onHover(i: number | null) {
  emit('hover', i != null && data.value[i] ? data.value[i].idx : null)
}
</script>

<template>
  <div v-if="data.length" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4 mb-6">
    <div class="text-xs text-slate-500 uppercase tracking-wider mb-3">{{ t('ch.altimetry') }}</div>
    <Chart :option="option" :height="140" @hover="onHover" />
  </div>
</template>
