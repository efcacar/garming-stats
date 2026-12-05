<script setup lang="ts">
import { computed } from 'vue'

const props = withDefaults(defineProps<{ value: number; max: number; color: string; size?: number; stroke?: number }>(), { size: 72, stroke: 7 })
const r = computed(() => (props.size - props.stroke * 2) / 2)
const circumference = computed(() => 2 * Math.PI * r.value)
const filled = computed(() => Math.min(props.value / props.max, 1) * circumference.value)
</script>

<template>
  <div class="relative" :style="{ width: size + 'px', height: size + 'px' }">
    <svg :width="size" :height="size" style="transform: rotate(-90deg)">
      <circle :cx="size / 2" :cy="size / 2" :r="r" fill="none" stroke="#1e293b" :stroke-width="stroke" />
      <circle :cx="size / 2" :cy="size / 2" :r="r" fill="none" :stroke="color" :stroke-width="stroke" :stroke-dasharray="`${filled} ${circumference}`" stroke-linecap="round" :style="{ filter: `drop-shadow(0 0 4px ${color}88)` }" />
    </svg>
    <div class="absolute inset-0 flex items-center justify-center"><slot /></div>
  </div>
</template>
