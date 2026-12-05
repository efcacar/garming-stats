<script setup lang="ts">
import { t } from '../i18n'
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
  const v = props.tsb
  if (v > 10) return { c: PALETTE.emerald, label: t('fit.rested') }
  if (v > -5) return { c: PALETTE.blue, label: t('form.optimal') }
  if (v > -15) return { c: PALETTE.amber, label: t('form.hard') }
  if (v > -25) return { c: PALETTE.orange, label: t('form.fatigue') }
  return { c: PALETTE.rose, label: t('form.rest') }
})
</script>

<template>
  <span class="px-2.5 py-1 rounded-full text-xs font-bold border" :style="{ borderColor: badge.c.border, background: badge.c.bg, color: badge.c.text }">{{ badge.label }}</span>
</template>
