<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue'
import { dateTag } from '../i18n'

const props = withDefaults(defineProps<{ value: number; decimals?: number; duration?: number }>(), { decimals: 0, duration: 1100 })
const fmt = (n: number) => n.toLocaleString(dateTag(), { minimumFractionDigits: props.decimals, maximumFractionDigits: props.decimals })
const shown = ref(fmt(props.value))
let frame = 0

onMounted(() => {
  // Count up only when the user hasn't asked for reduced motion; the final value is always the one shown.
  if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) return
  const start = performance.now()
  const tick = (now: number) => {
    const p = Math.min(1, (now - start) / props.duration)
    shown.value = fmt(props.value * (1 - Math.pow(1 - p, 3)))
    if (p < 1) frame = requestAnimationFrame(tick)
  }
  frame = requestAnimationFrame(tick)
})
onBeforeUnmount(() => cancelAnimationFrame(frame))
</script>

<template>
  <span class="tabular-nums"><span aria-hidden="true">{{ shown }}</span><span class="sr-only">{{ fmt(value) }}</span></span>
</template>
