<script setup lang="ts">
import '../charts/echarts'
import VChart from 'vue-echarts'
import type { EChartsOption } from 'echarts'

withDefaults(defineProps<{ option: EChartsOption; height?: number | string }>(), { height: 200 })
const emit = defineEmits<{ ready: [chart: unknown]; hover: [value: number | null]; click: [params: unknown] }>()
</script>

<template>
  <VChart
    :option="option"
    autoresize
    :update-options="{ notMerge: true }"
    :style="{ height: typeof height === 'number' ? height + 'px' : height, width: '100%' }"
    @finished="emit('ready', $event)"
    @click="emit('click', $event)"
    @updateAxisPointer="(e: unknown) => emit('hover', (e as { axesInfo?: { value: number }[] }).axesInfo?.[0]?.value ?? null)"
    @globalout="emit('hover', null)"
  />
</template>
