import { createRouter, createWebHistory } from 'vue-router'
import { useAuthStore } from '../stores/auth'
import { isWrappedSeason } from '../utils/wrappedSeason'

export const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/login', name: 'login', component: () => import('../pages/Login.vue'), meta: { public: true } },
    {
      path: '/',
      component: () => import('../layouts/MainLayout.vue'),
      children: [
        { path: '', name: 'dashboard', component: () => import('../pages/Dashboard.vue') },
        { path: 'activities', component: () => import('../pages/Activities.vue') },
        { path: 'compare', component: () => import('../pages/ActivityComparison.vue') },
        { path: 'activity/:id', component: () => import('../pages/ActivityDetail.vue') },
        { path: 'fitness', component: () => import('../pages/FitnessChartPage.vue') },
        { path: 'zones', component: () => import('../pages/ZoneAnalysis.vue') },
        { path: 'records', component: () => import('../pages/Records.vue') },
        { path: 'gear', component: () => import('../pages/Gear.vue') },
        { path: 'sleep', component: () => import('../pages/Sleep.vue') },
        { path: 'weight', component: () => import('../pages/Weight.vue') },
        { path: 'stats', component: () => import('../pages/Stats.vue') },
        { path: 'performance', component: () => import('../pages/PerformanceAnalysis.vue') },
        { path: 'wrapped', name: 'wrapped', component: () => import('../pages/Wrapped.vue'), beforeEnter: () => (isWrappedSeason() ? true : '/') },
        { path: 'settings', component: () => import('../pages/Settings.vue') },
        { path: 'account', component: () => import('../pages/Account.vue') },
      ],
    },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
})

router.beforeEach(async to => {
  const auth = useAuthStore()
  if (!auth.ready) await auth.init()
  if (!to.meta.public && !auth.user) return { name: 'login', query: to.fullPath !== '/' ? { redirect: to.fullPath } : undefined }
  if (to.name === 'login' && auth.user) return '/'
})
