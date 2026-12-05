<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { api } from '../../api/http'
import SettingsSection from './SettingsSection.vue'

interface Invite { id: string; email: string; createdAt: string; expiresAt: string; status: 'pending' | 'used' | 'expired' | 'revoked' }

const invites = ref<Invite[]>([])
const email = ref('')
const busy = ref(false)
const error = ref<string | null>(null)
const created = ref<{ email: string; link: string } | null>(null) // the link is shown once; only its hash is stored
const copied = ref(false)

const STATUS: Record<Invite['status'], { label: string; cls: string }> = {
  pending: { label: 'Pendiente', cls: 'text-amber-300 border-amber-700/50 bg-amber-950/30' },
  used: { label: 'Usada', cls: 'text-green-300 border-green-700/50 bg-green-950/30' },
  expired: { label: 'Caducada', cls: 'text-slate-400 border-slate-600/50 bg-slate-800/50' },
  revoked: { label: 'Revocada', cls: 'text-slate-400 border-slate-600/50 bg-slate-800/50' },
}

async function load() { invites.value = await api.get<Invite[]>('/api/invitations').catch(() => []) }
onMounted(load)

async function create() {
  error.value = null
  created.value = null
  if (!/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(email.value.trim())) { error.value = 'Introduce un email válido.'; return }
  busy.value = true
  try {
    const r = await api.post<{ email: string; token: string }>('/api/invitations', { email: email.value.trim() })
    created.value = { email: r.email, link: `${window.location.origin}/login?invite=${encodeURIComponent(r.token)}` }
    email.value = ''
    await load()
  } catch (e) {
    error.value = (e as Error).message
  } finally {
    busy.value = false
  }
}

async function revoke(id: string) {
  await api.del(`/api/invitations/${id}`).catch(() => {})
  await load()
}

async function copy() {
  if (!created.value) return
  await navigator.clipboard.writeText(created.value.link)
  copied.value = true
  setTimeout(() => (copied.value = false), 2000)
}
const fmt = (d: string) => new Date(d).toLocaleDateString('es-ES', { day: '2-digit', month: 'short' })
</script>

<template>
  <SettingsSection title="Invitaciones">
    <div class="px-5 py-4 space-y-3">
      <p class="text-sm text-slate-400">
        El registro es solo por invitación. Cada enlace es de un solo uso, está ligado al email indicado y caduca a los 7 días.
      </p>

      <form class="flex flex-wrap gap-2" @submit.prevent="create">
        <input v-model="email" type="email" placeholder="email@de-la-persona.com" autocomplete="off" spellcheck="false"
          class="flex-1 min-w-52 h-9 px-3 rounded-lg bg-slate-900/80 border border-slate-700 text-sm text-slate-200 placeholder:text-slate-500/70 outline-none focus:border-primary">
        <button type="submit" :disabled="busy" class="h-9 px-4 rounded-lg bg-primary text-white text-sm font-medium hover:brightness-110 disabled:opacity-60">{{ busy ? 'Creando…' : 'Crear invitación' }}</button>
      </form>
      <p v-if="error" role="alert" class="text-xs text-red-400">{{ error }}</p>

      <div v-if="created" class="space-y-2">
        <div class="px-3 py-2 rounded-lg text-xs border bg-amber-950/30 border-amber-800/40 text-amber-200">
          Enlace para {{ created.email }}. Cópialo ahora: no se volverá a mostrar.
        </div>
        <div class="flex items-center gap-2">
          <code class="flex-1 min-w-0 truncate bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-xs text-slate-200">{{ created.link }}</code>
          <button type="button" class="h-8 px-3 rounded-lg text-xs text-slate-300 hover:bg-slate-700/50" @click="copy">{{ copied ? 'Copiado ✓' : 'Copiar' }}</button>
        </div>
      </div>

      <ul v-if="invites.length" class="divide-y divide-slate-700/40 border border-slate-700/40 rounded-lg overflow-hidden">
        <li v-for="i in invites" :key="i.id" class="flex items-center gap-3 px-3 py-2 text-sm bg-slate-900/40">
          <span class="flex-1 min-w-0 truncate text-slate-300">{{ i.email }}</span>
          <span class="text-xs text-slate-500 hidden sm:inline">{{ i.status === 'pending' ? `caduca ${fmt(i.expiresAt)}` : fmt(i.createdAt) }}</span>
          <span class="text-xs px-2 py-0.5 rounded-full border" :class="STATUS[i.status].cls">{{ STATUS[i.status].label }}</span>
          <button v-if="i.status === 'pending'" type="button" class="text-xs text-slate-500 hover:text-red-400" @click="revoke(i.id)">Revocar</button>
        </li>
      </ul>
    </div>
  </SettingsSection>
</template>
