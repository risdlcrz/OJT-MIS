<template>
  <section class="content dashboard-page" :style="{ '--scroll': scrollY }">
    <div class="row">
      <div class="col-md-12">
        <div v-if="isLoading" class="text-center py-5">
          <div class="spinner-border text-warning" role="status"></div>
        </div>
        <div v-else-if="error" class="alert alert-danger m-3">
          {{ error }}
          <button type="button" class="btn btn-sm btn-outline-danger ms-2" @click="load">Retry</button>
        </div>
        <template v-else>
          <aside
            v-if="showMoaAlert"
            class="moa-alert"
            :class="moaExpired ? 'moa-alert-danger' : 'moa-alert-warn'"
            role="alert"
          >
            <i class="fas fa-exclamation-triangle moa-alert-icon" aria-hidden="true"></i>
            <div class="moa-alert-body">
              <h2 class="moa-alert-title">
                {{ moaExpired ? 'Your school\'s MOA has expired' : 'Your school\'s MOA is expiring soon' }}
              </h2>
              <p class="moa-alert-text">
                The Memorandum of Agreement between the office and <strong>{{ schoolMoa.name }}</strong>
                {{ moaExpired ? 'expired on' : 'expires on' }}
                <strong>{{ formatMoaDate(schoolMoa.moaExpiry) }}</strong><template v-if="!moaExpired">
                  ({{ daysLeftLabel(schoolMoa.moaDaysRemaining).toLowerCase() }})</template>.
                Please coordinate with HR about your school's MOA status.
              </p>
            </div>
            <button
              v-if="!moaExpired"
              type="button"
              class="moa-alert-close"
              aria-label="Dismiss MOA reminder"
              @click="dismissMoaAlert"
            >
              &times;
            </button>
          </aside>

          <div class="ojt-hero">
            <div class="ojt-hero-inner">
              <p class="ojt-hero-kicker">Intern dashboard</p>
              <h1 class="ojt-hero-title ojt-hero-title-name">{{ intern.fullName || 'Intern' }}</h1>
              <div class="ojt-hero-actions">
                <a class="ojt-btn ojt-btn-primary" href="/intern-dtr.html" @click.prevent="go('intern-dtr.html')">
                  Scan QR for DTR
                </a>
                <a class="ojt-btn ojt-btn-ghost" href="/intern-attendance.html" @click.prevent="go('intern-attendance.html')">
                  View attendance
                </a>
                <a class="ojt-btn ojt-btn-ghost" href="/intern-documents.html" @click.prevent="go('intern-documents.html')">
                  Request documents
                </a>
              </div>
            </div>

            <button type="button" class="ojt-scroll-cue" aria-label="Scroll to status" @click="scrollToSummary">
              <span></span>
              <span></span>
            </button>
          </div>

          <section ref="summaryEl" class="ojt-summary">
            <h2 class="ojt-section-title">Status</h2>
            <div class="ojt-stats">
              <article class="stat-card stat-orange reveal">
                <div>
                  <span class="stat-label">Total Hours Rendered</span>
                  <span class="stat-number">{{ hoursRendered }}</span>
                </div>
                <i class="fas fa-clock"></i>
              </article>

              <article class="stat-card stat-blue reveal">
                <div>
                  <span class="stat-label">Remaining Hours</span>
                  <span class="stat-number">{{ remainingHours }}</span>
                </div>
                <i class="fas fa-hourglass-half"></i>
              </article>

              <article class="stat-card stat-purple reveal">
                <div>
                  <span class="stat-label">School MOA Expiry</span>
                  <span class="stat-number stat-number-text">
                    {{ schoolMoa?.moaExpiry ? formatMoaDate(schoolMoa.moaExpiry) : 'Not on file' }}
                  </span>
                  <span v-if="schoolMoa?.moaState" class="moa-stat-status">
                    <span class="badge" :class="moaBadgeClass(schoolMoa.moaState)">{{ schoolMoa.moaState }}</span>
                    <span v-if="schoolMoa.moaState === MOA_EXPIRING_SOON" class="moa-stat-days">
                      {{ daysLeftLabel(schoolMoa.moaDaysRemaining) }}
                    </span>
                  </span>
                </div>
                <i class="fas fa-file-signature"></i>
              </article>
            </div>

            <div class="ojt-info-grid">
              <article class="ojt-info reveal">
                <h3>Today</h3>
                <p class="ojt-info-main">{{ todayLabel }}</p>
                <p class="ojt-info-meta">{{ intern.applicantOffice || intern.program || 'Internship' }}</p>
              </article>
              <article class="ojt-info reveal">
                <h3>Required hours</h3>
                <p class="ojt-info-main">{{ intern.requiredHours || 0 }} hours</p>
                <div class="progress mt-2" style="height: 8px;">
                  <div class="progress-bar" role="progressbar" :style="{ width: progress + '%' }"></div>
                </div>
              </article>
              <article class="ojt-info reveal">
                <h3>Internship</h3>
                <p class="ojt-info-main">{{ formatDate(intern.startDate) }} – {{ formatDate(intern.endDate) }}</p>
                <p class="ojt-info-meta">{{ intern.schoolName || intern.email || '—' }}</p>
              </article>
            </div>
          </section>
        </template>
      </div>
    </div>
  </section>
</template>

<script setup>
import { computed, nextTick, onBeforeUnmount, onMounted, ref } from 'vue'
import { getApiErrorMessage, internPortalAPI } from '@/services/api'
import { useHeroDashboard } from '@/utils/dashboard'
import { go } from '@/utils/navigation'
import { daysLeftLabel, formatMoaDate, moaBadgeClass, MOA_EXPIRED, MOA_EXPIRING_SOON } from '@/utils/moa'
import '../assets/css/Dashboard.css'

const { scrollY, summaryEl, scrollToSummary, revealCards } = useHeroDashboard()

const intern = ref({})
const hoursRendered = ref(0)
const remainingHours = ref(0)
const today = ref(null)
const isLoading = ref(true)
const error = ref('')

/* MOA of the intern's school ({ name, moaExpiry, moaState, moaDaysRemaining }), or null. */
const schoolMoa = ref(null)
const moaDismissed = ref(false)
const moaExpired = computed(() => schoolMoa.value?.moaState === MOA_EXPIRED)
const showMoaAlert = computed(() => {
  const state = schoolMoa.value?.moaState
  if (state === MOA_EXPIRED) return true
  return state === MOA_EXPIRING_SOON && !moaDismissed.value
})

/* "Expiring Soon" can be dismissed for this browser session; an expired MOA always shows. */
function moaDismissKey() {
  const moa = schoolMoa.value
  return moa ? `ojt:moa-dismissed:${moa.name}:${moa.moaExpiry}` : ''
}

function dismissMoaAlert() {
  moaDismissed.value = true
  try { sessionStorage.setItem(moaDismissKey(), '1') } catch { /* storage unavailable */ }
}

function readMoaDismissed() {
  try { return sessionStorage.getItem(moaDismissKey()) === '1' } catch { return false }
}

const progress = computed(() => {
  const required = Number(intern.value.requiredHours) || 0
  if (required <= 0) return 0
  return Math.min(100, Math.round((Number(hoursRendered.value) / required) * 100))
})

function shiftSpan(shift) {
  if (!shift?.timeIn) return '—'
  return `${formatTime(shift.timeIn)}–${shift.timeOut ? formatTime(shift.timeOut) : 'in'}`
}

const todayLabel = computed(() => {
  if (!today.value) return 'No time in yet'
  return `AM ${shiftSpan(today.value.morning)} · PM ${shiftSpan(today.value.afternoon)}`
})

function formatDate(v) {
  const d = v ? new Date(v) : null
  return d && !Number.isNaN(d.getTime())
    ? d.toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric' })
    : '—'
}

function formatTime(v) {
  const d = v ? new Date(v) : null
  return d && !Number.isNaN(d.getTime())
    ? d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
    : '—'
}

async function load() {
  isLoading.value = true
  error.value = ''
  try {
    const data = await internPortalAPI.getPortal()
    intern.value = data.intern || {}
    hoursRendered.value = data.hoursRendered || 0
    remainingHours.value = data.remainingHours || 0
    today.value = data.today
    schoolMoa.value = data.schoolMoa || null
    moaDismissed.value = readMoaDismissed()
  } catch (e) {
    error.value = getApiErrorMessage(e, 'Unable to load intern dashboard.')
  } finally {
    isLoading.value = false
    nextTick(revealCards)
  }
}

function onDtrUpdated(event) {
  const detail = event.detail || {}
  if (detail.today) today.value = detail.today
  if (detail.hoursRendered != null) hoursRendered.value = detail.hoursRendered
  if (detail.remainingHours != null) remainingHours.value = detail.remainingHours
}

onMounted(() => {
  load()
  window.addEventListener('ojt:dtr-updated', onDtrUpdated)
})

onBeforeUnmount(() => {
  window.removeEventListener('ojt:dtr-updated', onDtrUpdated)
})
</script>

