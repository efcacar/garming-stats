<script setup lang="ts">
defineProps<{ years: string[]; hidden: Set<string>; colorOf: (year: string) => string }>()
defineEmits<{ toggle: [year: string] }>()
</script>

<template>
  <div class="flex flex-wrap justify-end gap-x-3 gap-y-1">
    <button v-for="y in years" :key="y" class="flex items-center gap-1 text-xs transition-opacity select-none" :class="hidden.has(y) ? 'opacity-30 line-through' : 'text-slate-400 hover:text-slate-200'" @click="$emit('toggle', y)">
      <span class="w-2 h-2 rounded-full inline-block" :style="{ background: colorOf(y) }" />{{ y }}
    </button>
  </div>
</template>
