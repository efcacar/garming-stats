<script setup lang="ts">
import { LOCALES, locale, t, type Locale } from '../i18n'

defineProps<{ compact?: boolean }>()
const emit = defineEmits<{ change: [value: Locale] }>()
</script>

<template>
  <select
    :value="locale" :aria-label="t('login.language')" class="field !w-auto" :class="compact ? '!h-8 !py-0 text-xs' : ''"
    @change="emit('change', ($event.target as HTMLSelectElement).value as Locale)"
  >
    <option v-for="l in LOCALES" :key="l.code" :value="l.code">{{ l.label }}</option>
  </select>
</template>
