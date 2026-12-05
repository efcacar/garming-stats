<script setup lang="ts">
import { computed } from 'vue'

const props = defineProps<{ tsb: number }>()
const PALETTE = {
  emerald: { border: '#22c55e40', bg: '#22c55e15', text: '#86efac' },
  blue: { border: '#3b82f640', bg: '#3b82f615', text: '#93c5fd' },
  amber: { border: '#f59e0b40', bg: '#f59e0b15', text: '#fcd34d' },
  orange: { border: '#f9731640', bg: '#f9731615', text: '#fdba74' },
  rose: { border: '#f4363640', bg: '#f4363615', text: '#fca5a5' },
} as const

const badge = computed(() => {
  const t = props.tsb
  if (t > 10) return { c: PALETTE.emerald, label: '😴 Descansado' }
  if (t > -5) return { c: PALETTE.blue, label: '✅ Forma óptima' }
  if (t > -15) return { c: PALETTE.amber, label: '💪 Entrenando fuerte' }
  if (t > -25) return { c: PALETTE.orange, label: '😓 Acumulando fatiga' }
  return { c: PALETTE.rose, label: '🔴 Descansa ya' }
})
</script>

<template>
  <span class="px-2.5 py-1 rounded-full text-xs font-bold border" :style="{ borderColor: badge.c.border, background: badge.c.bg, color: badge.c.text }">{{ badge.label }}</span>
</template>
