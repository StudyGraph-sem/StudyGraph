import { createRouter, createWebHistory } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import LoginView from '@/views/LoginView.vue'
import RegisterView from '@/views/RegisterView.vue'
import ProfileView from '@/views/ProfileView.vue'
import SubjectsView from '@/views/SubjectsView.vue'
import { rememberShareToken } from '@/features/graph/share'

export function safeRedirect(value: unknown): string {
  return typeof value === 'string' &&
    ([
      '/dashboard',
      '/tasks',
      '/reports',
      '/history',
      '/notifications',
      '/profile',
      '/subjects',
    ].includes(value) ||
      /^\/reports\?roadmapId=[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(
        value,
      ) ||
      /^\/(?:roadmaps|subjects)\/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(
        value,
      ) ||
      /^\/roadmaps\/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\?subject=[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(
        value,
      ))
    ? value
    : '/profile'
}
const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  routes: [
    { path: '/', redirect: '/dashboard' },
    {
      path: '/dashboard',
      component: () => import('@/views/DashboardView.vue'),
      meta: { requiresAuth: true },
    },
    {
      path: '/tasks',
      component: () => import('@/views/TasksView.vue'),
      meta: { requiresAuth: true },
    },
    {
      path: '/reports',
      component: () => import('@/views/ReportsView.vue'),
      meta: { requiresAuth: true },
    },
    {
      path: '/history',
      component: () => import('@/views/HistoryView.vue'),
      meta: { requiresAuth: true },
    },
    { path: '/login', component: LoginView, meta: { guestOnly: true } },
    { path: '/register', component: RegisterView, meta: { guestOnly: true } },
    { path: '/profile', component: ProfileView, meta: { requiresAuth: true } },
    {
      path: '/notifications',
      component: () => import('@/views/NotificationsView.vue'),
      meta: { requiresAuth: true },
    },
    { path: '/subjects', component: SubjectsView, meta: { requiresAuth: true } },
    {
      path: '/subjects/:subjectId',
      component: () => import('@/views/SharedSubjectView.vue'),
      meta: { requiresAuth: true },
    },
    {
      path: '/roadmaps/:roadmapId',
      component: () => import('@/views/RoadmapGraphView.vue'),
      meta: { requiresAuth: true },
    },
    { path: '/:pathMatch(.*)*', redirect: '/profile' },
  ],
})
router.beforeEach(async (to) => {
  if (typeof to.params.subjectId === 'string') rememberShareToken(to.params.subjectId, to.hash)
  const auth = useAuthStore()
  await auth.initialize()
  if (to.meta.requiresAuth && !auth.authenticated)
    return { path: '/login', query: { redirect: to.hash ? to.path : to.fullPath } }
  if (to.meta.guestOnly && auth.authenticated) return '/profile'
})
export default router
