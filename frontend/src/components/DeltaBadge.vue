<script setup lang="ts">
import { t } from '../i18n'
import { computed } from 'vue'

const props = withDefaults(defineProps<{ value: number; unit?: string; decimals?: number }>(), { unit: '', decimals: 1 })
const same = computed(() => Math.abs(props.value) < 0.5)
const up = computed(() => props.value > 0)
const formatted = computed(() => Math.abs(props.value).toFixed(props.value % 1 === 0 ? 0 : props.decimals))
</script>

<template>
  <span v-if="same" class="text-xs text-slate-500">{{ t('delta.same') }}</span>
  <span v-else class="text-xs font-medium" :class="up ? 'text-emerald-400' : 'text-rose-400'">{{ up ? '↑' : '↓' }} {{ formatted }}{{ unit }}</span>
</template>
