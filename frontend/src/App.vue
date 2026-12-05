<script setup lang="ts">
import { onUnmounted } from 'vue'
import { useRouter } from 'vue-router'
import { onUnauthorized } from './api/http'
import { useAuthStore } from './stores/auth'
import { useActivityStore } from './stores/activity'
import Toaster from './components/Toaster.vue'

const router = useRouter()
const auth = useAuthStore()
const store = useActivityStore()

// Any 401 from the API means the session expired: drop local state and go to the login page.
const off = onUnauthorized(() => {
  if (!auth.user) return
  auth.clearSession()
  store.reset()
  router.push({ name: 'login' })
})
onUnmounted(off)
</script>

<template>
  <router-view />
  <Toaster />
</template>
