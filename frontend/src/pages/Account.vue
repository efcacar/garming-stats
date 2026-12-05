<script setup lang="ts">
import { t } from '../i18n'
import { computed } from 'vue'
import { useAuthStore } from '../stores/auth'
import SettingsSection from '../components/settings/SettingsSection.vue'
import GarminAccount from '../components/settings/GarminAccount.vue'
import Appearance from '../components/settings/Appearance.vue'
import EditProfile from '../components/settings/EditProfile.vue'
import ChangePassword from '../components/settings/ChangePassword.vue'
import Users from '../components/settings/Users.vue'

const auth = useAuthStore()
const initial = computed(() => (auth.user?.displayName || auth.user?.email || '?').trim().charAt(0).toUpperCase())
</script>

<template>
  <div class="flex-1 p-6 overflow-y-auto">
    <h1 class="text-xl font-bold text-slate-100 mb-1">{{ t('account.title') }}</h1>
    <p class="text-sm text-slate-500 mb-6">{{ t('account.subtitle') }}{{ auth.user?.isAdmin ? t('account.subtitleAdmin') : '' }}.</p>

    <div class="grid grid-cols-1 lg:grid-cols-2 gap-4 items-start">
        <SettingsSection :title="t('account.profile')">
          <div class="px-5 py-4 flex items-center gap-4">
            <div class="w-12 h-12 rounded-full bg-primary/15 border border-primary/30 text-primary font-bold text-lg flex items-center justify-center shrink-0">{{ initial }}</div>
            <div class="min-w-0 flex-1">
              <div class="flex items-center gap-1.5 min-w-0">
                <div class="text-sm font-medium text-slate-100 truncate">{{ auth.user?.displayName || auth.user?.email }}</div>
                <EditProfile />
              </div>
              <div class="text-xs text-slate-500 truncate">{{ auth.user?.userName }}<template v-if="auth.user?.emailAddress && auth.user.emailAddress !== auth.user.userName"> · {{ auth.user.emailAddress }}</template></div>
              <span class="inline-block mt-1.5 text-[11px] px-2 py-0.5 rounded-full border" :class="auth.user?.isAdmin ? 'text-primary border-primary/40 bg-primary/10' : 'text-slate-400 border-slate-600/60 bg-slate-800/50'">{{ auth.user?.isAdmin ? t('role.admin') : t('role.user') }}</span>
            </div>
            <ChangePassword />
          </div>
          <Appearance />
        </SettingsSection>
        <GarminAccount />
    </div>

    <div v-if="auth.user?.isAdmin" class="mt-4"><Users /></div>
  </div>
</template>
