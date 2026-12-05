<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { api } from '../../api/http'
import { useAuthStore } from '../../stores/auth'
import { useToastStore } from '../../stores/toast'
import SettingsSection from './SettingsSection.vue'
import { t, dateTag } from '../../i18n'
import InviteDialog from './InviteDialog.vue'
import Modal from '../Modal.vue'

interface UserRow { id: string; email: string; userName: string; displayName: string | null; isAdmin: boolean; isBlocked: boolean; createdAt: string; isSelf: boolean }

const auth = useAuthStore()
const toast = useToastStore()
const users = ref<UserRow[]>([])
const busyId = ref<string | null>(null)
interface Invite { id: string; email: string; isAdmin: boolean; createdAt: string; expiresAt: string; status: 'pending' | 'used' | 'expired' | 'revoked' }
const invites = ref<Invite[]>([])
const inviting = ref(false)
const STATUS: Record<Invite['status'], { label: string; cls: string }> = {
  pending: { label: 'invites.pending', cls: 'text-amber-300 border-amber-700/50 bg-amber-950/30' },
  used: { label: 'invites.used', cls: 'text-green-300 border-green-700/50 bg-green-950/30' },
  expired: { label: 'invites.expired', cls: 'text-slate-400 border-slate-600/50 bg-slate-800/50' },
  revoked: { label: 'invites.revoked', cls: 'text-slate-400 border-slate-600/50 bg-slate-800/50' },
}
const fmt = (d: string) => new Date(d).toLocaleDateString(dateTag(), { day: '2-digit', month: 'short' })
async function loadInvites() { invites.value = await api.get<Invite[]>('/api/invitations').catch(() => []) }
async function revoke(id: string) { await api.del(`/api/invitations/${id}`).catch(() => {}); await loadInvites() }
const confirmId = ref<string | null>(null)
const confirmKind = ref<'role' | 'block' | 'delete'>('role')
function ask(id: string, kind: 'role' | 'block' | 'delete') { confirmId.value = id; confirmKind.value = kind } // asks for confirmation before changing someone's role

async function load() { users.value = await api.get<UserRow[]>('/api/users').catch(() => []) }
onMounted(() => { load(); loadInvites() })

async function setBlocked(u: UserRow, blocked: boolean) {
  busyId.value = u.id
  try {
    await api.put(`/api/users/${u.id}/blocked`, { blocked })
    toast.ok(t(blocked ? 'users.toastBlocked' : 'users.toastUnblocked', { name: u.displayName || u.email }))
    confirmId.value = null
    await load()
  } catch (e) {
    toast.error((e as Error).message)
  } finally {
    busyId.value = null
  }
}

// Reset link: the administrator shares it however they like (no email delivery involved).
const resetFor = ref<UserRow | null>(null)
const resetUrl = ref('')
const resetOpen = computed({ get: () => resetFor.value != null, set: (v: boolean) => { if (!v) { resetFor.value = null; resetUrl.value = '' } } })
async function issueResetLink(u: UserRow) {
  busyId.value = u.id
  try {
    const r = await api.post<{ userName: string; token: string }>(`/api/users/${u.id}/reset-link`, {})
    resetUrl.value = `${location.origin}/login?reset=${encodeURIComponent(r.token)}&user=${encodeURIComponent(r.userName)}`
    resetFor.value = u
  } catch (e) {
    toast.error((e as Error).message)
  } finally {
    busyId.value = null
  }
}
async function copyResetUrl() {
  try { await navigator.clipboard.writeText(resetUrl.value); toast.ok(t('users.copied')) } catch { /* the field is selectable */ }
}

async function remove(u: UserRow) {
  busyId.value = u.id
  try {
    await api.del(`/api/users/${u.id}`)
    toast.ok(t('users.toastDeleted', { name: u.displayName || u.email }))
    confirmId.value = null
    await load()
  } catch (e) {
    toast.error((e as Error).message)
  } finally {
    busyId.value = null
  }
}

async function setRole(u: UserRow, isAdmin: boolean) {
  busyId.value = u.id
  try {
    await api.put(`/api/users/${u.id}/role`, { isAdmin })
    toast.ok(t(isAdmin ? 'users.toastNowAdmin' : 'users.toastNowUser', { name: u.displayName || u.email }))
    confirmId.value = null
    if (u.isSelf) await auth.init() // our own role changed: refresh what the UI shows
    else await load()
  } catch (e) {
    toast.error((e as Error).message)
  } finally {
    busyId.value = null
    if (u.isSelf) await load().catch(() => {})
  }
}
</script>

<template>
  <SettingsSection :title="t('users.title')">
    <template #actions>
      <button type="button" class="btn btn-primary !h-8 !px-3 text-xs" @click="inviting = true">{{ t('users.invite') }}</button>
    </template>
    <div class="px-5 py-4 space-y-4">
      <p class="text-sm text-slate-400">{{ t('users.intro') }}</p>
      <ul v-if="users.length" class="divide-y divide-slate-700/40 border border-slate-700/40 rounded-lg overflow-hidden">
        <li v-for="u in users" :key="u.id" class="px-3 py-2.5 bg-slate-900/40">
          <div class="flex items-center gap-3">
            <div class="min-w-0 flex-1">
              <div class="text-sm text-slate-200 truncate">{{ u.displayName || u.email }}<span v-if="u.isSelf" class="text-xs text-slate-500"> {{ t('users.you') }}</span></div>
              <div v-if="u.displayName" class="text-xs text-slate-500 truncate">{{ u.email }}</div>
            </div>
            <span v-if="u.isBlocked" class="text-[11px] px-2 py-0.5 rounded-full border shrink-0 text-red-300 border-red-800/50 bg-red-950/30">{{ t('users.blocked') }}</span>
            <span class="text-[11px] px-2 py-0.5 rounded-full border shrink-0" :class="u.isAdmin ? 'text-primary border-primary/40 bg-primary/10' : 'text-slate-400 border-slate-600/60 bg-slate-800/50'">{{ u.isAdmin ? t('role.admin') : t('role.user') }}</span>
            <template v-if="confirmId !== u.id">
              <button v-if="!u.isBlocked" type="button" class="btn btn-ghost !h-8 !px-3 text-xs" :disabled="busyId === u.id" @click="ask(u.id, 'role')">{{ u.isAdmin ? t('users.removeAdmin') : t('users.makeAdmin') }}</button>
              <button v-if="!u.isSelf" type="button" class="btn btn-ghost !h-8 !px-3 text-xs" :disabled="busyId === u.id" @click="issueResetLink(u)">{{ t('users.resetLink') }}</button>
              <button v-if="!u.isSelf" type="button" class="btn btn-ghost !h-8 !px-3 text-xs" :class="u.isBlocked ? '' : 'hover:!text-red-300'" :disabled="busyId === u.id" @click="ask(u.id, 'block')">{{ u.isBlocked ? t('users.unblock') : t('users.block') }}</button>
              <button v-if="!u.isSelf" type="button" class="btn btn-ghost !h-8 !px-3 text-xs hover:!text-red-300" :disabled="busyId === u.id" @click="ask(u.id, 'delete')">{{ t('common.delete') }}</button>
            </template>
          </div>
          <div v-if="confirmId === u.id && confirmKind === 'role'" class="mt-2 flex flex-wrap items-center gap-2 text-xs text-slate-400">
            <span>{{ u.isAdmin ? (u.isSelf ? t('users.askSelfDemote') : t('users.askDemote')) : t('users.askPromote') }}</span>
            <button type="button" class="btn !h-7 !px-3 text-xs" :class="u.isAdmin ? 'btn-danger' : 'btn-primary'" :disabled="busyId === u.id" @click="setRole(u, !u.isAdmin)">{{ t('common.confirm') }}</button>
            <button type="button" class="btn btn-ghost !h-7 !px-3 text-xs" @click="confirmId = null">{{ t('common.cancel') }}</button>
          </div>
          <div v-else-if="confirmId === u.id && confirmKind === 'delete'" class="mt-2 flex flex-wrap items-center gap-2 text-xs text-slate-400">
            <span>{{ t('users.askDelete') }}</span>
            <button type="button" class="btn btn-danger !h-7 !px-3 text-xs" :disabled="busyId === u.id" @click="remove(u)">{{ t('users.deleteForever') }}</button>
            <button type="button" class="btn btn-ghost !h-7 !px-3 text-xs" @click="confirmId = null">{{ t('common.cancel') }}</button>
          </div>
          <div v-else-if="confirmId === u.id" class="mt-2 flex flex-wrap items-center gap-2 text-xs text-slate-400">
            <span>{{ u.isBlocked ? t('users.askUnblock') : t('users.askBlock') }}</span>
            <button type="button" class="btn !h-7 !px-3 text-xs" :class="u.isBlocked ? 'btn-primary' : 'btn-danger'" :disabled="busyId === u.id" @click="setBlocked(u, !u.isBlocked)">{{ t('common.confirm') }}</button>
            <button type="button" class="btn btn-ghost !h-7 !px-3 text-xs" @click="confirmId = null">{{ t('common.cancel') }}</button>
          </div>
        </li>
      </ul>

      <div v-if="invites.length" class="space-y-2">
        <h3 class="text-xs font-semibold text-slate-400 uppercase tracking-wider">{{ t('invites.title') }}</h3>
        <ul class="divide-y divide-slate-700/40 border border-slate-700/40 rounded-lg overflow-hidden">
          <li v-for="i in invites" :key="i.id" class="flex items-center gap-3 px-3 py-2 text-sm bg-slate-900/40">
            <span class="flex-1 min-w-0 truncate text-slate-300">{{ i.email }}</span>
            <span v-if="i.isAdmin" class="text-[11px] px-2 py-0.5 rounded-full border text-primary border-primary/40 bg-primary/10">{{ t('invites.admin') }}</span>
            <span class="text-xs text-slate-500 hidden sm:inline">{{ i.status === 'pending' ? t('invites.expires', { date: fmt(i.expiresAt) }) : fmt(i.createdAt) }}</span>
            <span class="text-xs px-2 py-0.5 rounded-full border" :class="STATUS[i.status].cls">{{ t(STATUS[i.status].label) }}</span>
            <button v-if="i.status === 'pending'" type="button" class="text-xs text-slate-500 hover:text-red-400" @click="revoke(i.id)">{{ t('invites.revoke') }}</button>
          </li>
        </ul>
      </div>
    </div>
  </SettingsSection>
  <InviteDialog v-model="inviting" @changed="loadInvites" />
  <Modal v-model="resetOpen" :title="t('users.resetTitle')">
    <div class="space-y-3">
      <p class="text-sm text-slate-400">{{ t('users.resetIntro', { name: resetFor?.displayName || resetFor?.userName || '', h: 24 }) }}</p>
      <input :value="resetUrl" readonly class="field text-xs" @focus="($event.target as HTMLInputElement).select()">
      <div class="flex justify-end gap-2">
        <button type="button" class="btn btn-ghost" @click="resetOpen = false">{{ t('common.close') }}</button>
        <button type="button" class="btn btn-primary" @click="copyResetUrl">{{ t('users.copy') }}</button>
      </div>
    </div>
  </Modal>
</template>
