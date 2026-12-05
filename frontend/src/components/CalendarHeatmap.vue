<script setup lang="ts">
import { computed, ref } from 'vue'
import type { ActivitySummary } from '../types/garmin'

const props = defineProps<{ activities: ActivitySummary[]; year: number }>()
const MONTHS_ES = ['Ene', 'Feb', 'Mar', 'Abr', 'May', 'Jun', 'Jul', 'Ago', 'Sep', 'Oct', 'Nov', 'Dic']
const DAYS_ES = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom']

const tooltip = ref<{ x: number; y: number; text: string } | null>(null)
const container = ref<HTMLDivElement | null>(null)

const byDay = computed(() => {
  const map: Record<string, number> = {}
  for (const a of props.activities) {
    if (!a.startTime.startsWith(String(props.year))) continue
    const day = a.startTime.slice(0, 10)
    map[day] = (map[day] ?? 0) + a.distance
  }
  return map
})
const maxDist = computed(() => Math.max(...Object.values(byDay.value), 1))

function cellColor(dist: number) {
  if (!dist) return '#1e293b'
  const t = Math.min(dist / maxDist.value, 1)
  if (t < 0.25) return '#1d4ed8'
  if (t < 0.5) return '#2563eb'
  if (t < 0.75) return 'var(--color-primary)'
  return '#60a5fa'
}

const months = computed(() => Array.from({ length: 12 }, (_, mo) => {
  const daysInMonth = new Date(props.year, mo + 1, 0).getDate()
  const firstDow = (new Date(props.year, mo, 1).getDay() + 6) % 7
  const cells: (string | null)[] = [
    ...Array<null>(firstDow).fill(null),
    ...Array.from({ length: daysInMonth }, (_, d) => `${props.year}-${String(mo + 1).padStart(2, '0')}-${String(d + 1).padStart(2, '0')}`),
  ]
  const weeks: (string | null)[][] = []
  for (let i = 0; i < cells.length; i += 7) weeks.push(cells.slice(i, i + 7).concat(Array<null>(7).fill(null)).slice(0, 7))
  return { label: MONTHS_ES[mo], weeks }
}))

function onMove(e: MouseEvent, date: string | null) {
  if (!date) { tooltip.value = null; return }
  const rect = container.value?.getBoundingClientRect()
  if (!rect) return
  const dist = byDay.value[date] ?? 0
  const dayName = ['Dom', 'Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb'][new Date(date + 'T00:00:00').getDay()]
  const dd = parseInt(date.split('-')[2])
  tooltip.value = { x: e.clientX - rect.left, y: e.clientY - rect.top, text: dist > 0 ? `${dayName} ${dd} · ${dist.toFixed(1)} km` : `${dayName} ${dd} · Sin actividad` }
}
</script>

<template>
  <div ref="container" class="overflow-x-auto relative">
    <div v-if="tooltip" class="absolute z-10 pointer-events-none px-2.5 py-1.5 rounded-lg text-xs text-slate-200 bg-slate-900 border border-slate-700 shadow-lg whitespace-nowrap" :style="{ left: tooltip.x + 12 + 'px', top: tooltip.y - 32 + 'px' }">{{ tooltip.text }}</div>
    <div class="flex flex-wrap gap-4" @mouseleave="tooltip = null">
      <div v-for="m in months" :key="m.label" class="shrink-0">
        <div class="text-xs text-slate-400 font-medium mb-1.5 text-center">{{ m.label }}</div>
        <div class="flex gap-1 mb-1"><div v-for="d in DAYS_ES" :key="d" class="w-3 text-center" style="font-size: 8px; color: #475569">{{ d[0] }}</div></div>
        <div class="flex flex-col gap-1">
          <div v-for="(week, wi) in m.weeks" :key="wi" class="flex gap-1">
            <div v-for="(date, di) in week" :key="di" class="w-3 h-3 rounded-sm cursor-default" :style="{ background: date ? cellColor(byDay[date] ?? 0) : 'transparent' }" @mousemove="onMove($event, date)" />
          </div>
        </div>
      </div>
    </div>
  </div>
</template>
