import { defineStore } from 'pinia'
import { ref } from 'vue'
import { api, ApiError } from '../api/http'

export interface User { id: string; email: string; displayName: string | null }

export const useAuthStore = defineStore('auth', () => {
  const user = ref<User | null>(null)
  const ready = ref(false)
  const registrationOpen = ref(false)

  async function init() {
    try {
      user.value = await api.get<User>('/api/auth/me')
    } catch (e) {
      if (!(e instanceof ApiError) || e.status !== 401) console.error(e)
      user.value = null
    }
    try { registrationOpen.value = (await api.get<{ registrationOpen: boolean }>('/api/auth/config')).registrationOpen } catch { /* optional */ }
    ready.value = true
  }

  async function login(email: string, password: string) {
    user.value = await api.post<User>('/api/auth/login', { email, password })
  }

  async function register(email: string, password: string, displayName?: string) {
    user.value = await api.post<User>('/api/auth/register', { email, password, displayName: displayName || null })
  }

  async function logout() {
    try { await api.post('/api/auth/logout') } finally { user.value = null }
  }

  function clearSession() { user.value = null }

  return { user, ready, registrationOpen, init, login, register, logout, clearSession }
})
