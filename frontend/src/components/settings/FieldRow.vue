<script setup lang="ts">
import { computed } from 'vue'

const props = defineProps<{ label: string; hint?: string; unit: string; modelValue: number; min: number; max: number }>()
const emit = defineEmits<{ 'update:modelValue': [value: number] }>()

const pct = computed(() => ((props.modelValue - props.min) / (props.max - props.min)) * 100)
function onInput(e: Event) {
  const v = Number((e.target as HTMLInputElement).value)
  if (Number.isFinite(v)) emit('update:modelValue', v)
}
</script>

<template>
  <div class="px-5 py-4">
    <div class="flex items-center justify-between mb-2">
      <div>
        <div class="text-sm font-medium text-slate-200">{{ label }}</div>
        <div v-if="hint" class="text-xs text-slate-500 mt-0.5">{{ hint }}</div>
      </div>
      <div class="flex items-center gap-1.5 ml-6 shrink-0">
        <input
          type="number" :value="modelValue" :min="min" :max="max"
          class="w-20 bg-slate-900 border border-slate-700 rounded-lg px-3 py-1.5 text-sm text-slate-100 text-center tabular-nums focus:outline-none focus:border-primary transition-colors"
          @input="onInput"
        />
        <span class="text-xs text-slate-500 w-8">{{ unit }}</span>
      </div>
    </div>
    <input
      type="range" :min="min" :max="max" :value="modelValue"
      class="w-full h-1.5 rounded-full accent-blue-500 cursor-pointer"
      :style="{ background: `linear-gradient(to right, var(--color-primary) ${pct}%, #1e293b ${pct}%)` }"
      @input="onInput"
    />
    <div class="flex justify-between mt-1">
      <span class="text-xs text-slate-600">{{ min }}</span>
      <span class="text-xs text-slate-600">{{ max }}</span>
    </div>
  </div>
</template>
