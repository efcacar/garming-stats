<script setup lang="ts">
defineProps<{ label: string; value: string | number; unit?: string; sub?: string; color?: string; large?: boolean; compact?: boolean }>()
</script>

<template>
  <div class="bg-slate-800/60 border border-slate-700/50 flex flex-col gap-1" :class="compact ? 'rounded-lg px-3 py-2' : 'rounded-xl p-4'">
    <div class="text-slate-500 uppercase tracking-wider" :class="compact ? 'text-[10px]' : 'text-xs'">{{ label }}</div>
    <div class="font-bold tabular-nums leading-none" :class="large ? 'text-4xl' : compact ? 'text-lg' : 'text-2xl'" :style="color ? { color } : {}">
      {{ value }}<span v-if="unit" class="font-normal text-slate-400 ml-1" :class="compact ? 'text-xs' : 'text-sm'">{{ unit }}</span>
    </div>
    <div v-if="sub" class="text-xs text-slate-500 mt-0.5">{{ sub }}</div>
  </div>
</template>
