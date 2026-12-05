import { defineStore } from 'pinia'
import { ref } from 'vue'
import { api, ApiError } from '../api/http'
import { locale } from '../i18n'

export interface User { id: string; email: string; userName: string; emailAddress: string | null; displayName: string | null; isAdmin: boolean }
export interface ProfileChanges { displayName?: string; userName?: string; email?: string; currentPassword?: string }

export const useAuthStore = defineStore('auth', () => {
  const user = ref<User | null>(null)
  const ready = ref(false)
  const bootstrap = ref(false) // no account exists yet: the first one can be created without an invitation

  async function init() {
    try {
      user.value = await api.get<User>('/api/auth/me')
    } catch (e) {
      if (!(e instanceof ApiError) || e.status !== 401) console.error(e)
      user.value = null
    }
    try { bootstrap.value = (await api.get<{ bootstrap: boolean }>('/api/auth/config')).bootstrap } catch { /* optional */ }
    ready.value = true
  }

  async function login(email: string, password: string) {
    user.value = await api.post<User>('/api/auth/login', { email, password })
  }

  async function register(email: string, password: string, displayName?: string, inviteToken?: string) {
    user.value = await api.post<User>('/api/auth/register', { email, password, displayName: displayName || null, inviteToken: inviteToken || null, language: locale.value })
    bootstrap.value = false
  }

  /** Email an invitation was issued for, or null if the token is invalid/used/expired. */
  async function checkInvitation(token: string): Promise<string | null> {
    try { return (await api.post<{ email: string }>('/api/auth/invitation/check', { token })).email } catch { return null }
  }

  async function resetPassword(userName: string, token: string, newPassword: string) { await api.post('/api/auth/reset-password', { userName, token, newPassword }) }

  async function updateProfile(changes: ProfileChanges) {
    user.value = await api.put<User>('/api/auth/profile', changes)
  }

  async function logout() {
    try { await api.post('/api/auth/logout') } finally { user.value = null }
  }

  function clearSession() { user.value = null }

  return { user, ready, bootstrap, init, login, register, checkInvitation, resetPassword, updateProfile, logout, clearSession }
})
