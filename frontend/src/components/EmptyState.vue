<script setup lang="ts">
import { computed } from 'vue'
import { useActivityStore } from '../stores/activity'

const store = useActivityStore()
const connected = computed(() => store.garmin?.connected === true)
</script>

<template>
  <div class="flex-1 p-8 max-w-2xl">
    <div class="bg-amber-950/40 border border-amber-800/50 rounded-xl p-6">
      <h2 class="text-amber-300 font-medium text-lg mb-2">Sin datos de Garmin</h2>
      <template v-if="!connected">
        <p class="text-sm text-slate-300">Conecta tu cuenta de Garmin Connect para descargar tus actividades.</p>
        <router-link to="/settings" class="inline-block mt-4 px-4 py-2 rounded-lg bg-primary text-white text-sm font-medium">Ir a Ajustes</router-link>
      </template>
      <template v-else-if="store.syncing">
        <p class="text-sm text-slate-300 animate-pulse">Sincronizando tus actividades… puede tardar unos minutos la primera vez.</p>
      </template>
      <template v-else>
        <p class="text-sm text-slate-300">Todavía no hay actividades descargadas.</p>
        <button class="mt-4 px-4 py-2 rounded-lg bg-primary text-white text-sm font-medium" @click="store.startSync().catch(() => {})">Sincronizar ahora</button>
      </template>
    </div>
  </div>
</template>
