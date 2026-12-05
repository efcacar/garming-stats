<script setup lang="ts">
defineProps<{ title: string }>()
</script>

<template>
  <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl overflow-hidden">
    <div class="px-5 py-3 border-b border-slate-700/50 bg-slate-800/80 flex items-center justify-between gap-3 min-h-[3rem]">
      <h2 class="text-xs font-semibold text-slate-400 uppercase tracking-wider">{{ title }}</h2>
      <slot name="actions" />
    </div>
    <div class="divide-y divide-slate-700/40"><slot /></div>
  </div>
</template>
