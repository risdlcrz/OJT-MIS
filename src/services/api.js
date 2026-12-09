import axios from 'axios'
import { go } from '@/utils/navigation'

/**
 * Base URL for the OJTMISApi backend.
 *
 * The default is relative ('/api') because the Vite dev server (vite.config.js)
 * forwards it to the .NET backend. So there is no hard-coded port
 * and no CORS. Set VITE_API_URL if you need an
 * absolute URL (for example, in production).
 */
const API_BASE_URL = import.meta.env.VITE_API_URL || '/api'

/**
 * Turns a URL the API returns for a file (such as a profile picture,
 * "/api/avatars/....jpg") into one the browser can load, even when the API
 * is on another address (VITE_API_URL). Other values pass through unchanged.
 * Use it only for display: send the API back the value it gave.
 */
export function apiAssetUrl(url) {
  if (!url || !url.startsWith('/api/') || API_BASE_URL === '/api') return url
  return API_BASE_URL.replace(/\/api\/?$/, '') + url
}

/**
 * Shared axios instance used by every resource API below.
 * Keeps base URL, timeout and auth/error handling in one place.
 */
const apiClient = axios.create({
  baseURL: API_BASE_URL,
  timeout: 15000,
  headers: {
    'Content-Type': 'application/json'
  }
})

// Attach the bearer token to every outgoing request when one is available.
apiClient.interceptors.request.use(
  (config) => {
    const token = localStorage.getItem('authToken')
    if (token) {
      config.headers.Authorization = `Bearer ${token}`
    }
    return config
  },
  (error) => Promise.reject(error)
)

// Modules the notification bell watches. After a successful change
// here, the bell refreshes right away (it does not wait for the poll).
const NOTIFICATION_MODULES = ['/schools', '/signatories', '/applicants', '/interns', '/internrequests', '/account/profile']

/* Short, non-technical messages. Raw server text, stack traces and axios
   internals ("Request failed with status code 500") are never shown. */
const GENERIC_ERROR = 'Something went wrong. Please try again.'
const SERVER_ERROR = 'Something went wrong on our side. Please try again. If it keeps happening, contact an administrator.'
const NETWORK_ERROR = 'Cannot reach the server. Check your connection and try again.'
const TIMEOUT_ERROR = 'The server took too long to respond. Please try again.'
const TOO_LARGE_ERROR = 'The upload is too large. Choose a smaller file.'
const RATE_LIMIT_ERROR = 'Too many attempts. Please wait a moment and try again.'

/* sessionStorage key: why the user was signed out, shown once on the login page. */
export const SIGN_OUT_REASON_KEY = 'ojtSignOutReason'

/* Anything that reads like code, SQL, a path or a stack frame. */
const TECHNICAL_PATTERN =
  /exception|stack ?trace|\bat [\w$.<>]+\(|\bSystem\.|\bMicrosoft\.|\bSqlClient|\bSQL Server|LineNumber|BytePosition|Path: \$|<\/?[a-z!][^>]*>|[a-z]:\\|\.cs:line|\.js:\d+|is not a function|Cannot read propert|undefined|status code \d{3}/i
/* SQL keywords only in capitals, so "Select an office" is still shown. */
const SQL_PATTERN = /\b(SELECT .+ FROM|INSERT INTO|UPDATE \S+ SET|DELETE FROM|FOREIGN KEY|constraint "|CONSTRAINT)\b/

/** The text when it is short, human and safe to show; otherwise ''. */
export function safeMessage(text) {
  if (typeof text !== 'string') return ''
  const trimmed = text.trim()
  if (!trimmed || trimmed.length > 300 || TECHNICAL_PATTERN.test(trimmed) || SQL_PATTERN.test(trimmed)) return ''
  return trimmed
}

function messageFor(error) {
  if (!error.response) {
    return error.code === 'ECONNABORTED' || error.code === 'ETIMEDOUT' ? TIMEOUT_ERROR : NETWORK_ERROR
  }

  const { status, data } = error.response
  // JSON replies from the API carry a vetted `message`. Plain-text or HTML
  // bodies (a proxy error page, a crash dump) are never shown.
  const body = data && typeof data === 'object' ? data : null

  const fromApi =
    safeMessage(body?.message) ||
    (body?.errors ? safeMessage(Object.values(body.errors).flat().join(' ')) : '')
  if (fromApi) return fromApi

  if (status === 413) return TOO_LARGE_ERROR
  if (status === 429) return RATE_LIMIT_ERROR
  if (status >= 500) return SERVER_ERROR
  return safeMessage(body?.title) || GENERIC_ERROR
}

// Normalise API failures so callers can always read a short, safe message.
apiClient.interceptors.response.use(
  (response) => {
    const method = (response.config.method || '').toLowerCase()
    const url = response.config.url || ''
    const isMonitored = NOTIFICATION_MODULES.some((path) => url.startsWith(path))

    if (isMonitored && ['post', 'put', 'patch', 'delete'].includes(method)) {
      window.dispatchEvent(new Event('ojt:notifications-changed'))
    }

    return response
  },
  (error) => {
    const status = error.response?.status
    const data = error.response?.data
    const message = messageFor(error)

    if (status === 401) {
      clearSession()
      go('/login.html')
    } else if (status === 403 && data?.code === 'account_locked' && data?.signedOut) {
      // This user's own account was locked: end the session and tell them why
      // on the login page. (A 403 about someone else's locked account, sent to
      // HR, has no `signedOut` and keeps HR signed in.)
      clearSession()
      sessionStorage.setItem(SIGN_OUT_REASON_KEY, message)
      go('/login.html')
    }

    return Promise.reject(Object.assign(error, { userMessage: message }))
  }
)

/**
 * A short, user-facing message for anything thrown by the API layer or by
 * page code. Technical text never reaches the screen; the fallback is used
 * instead.
 * @param {unknown} error
 * @param {string} fallback
 * @returns {string}
 */
export function getApiErrorMessage(error, fallback = GENERIC_ERROR) {
  if (error?.userMessage) return error.userMessage
  if (error?.isAxiosError) return fallback
  return safeMessage(error?.message) || fallback
}

/**
 * Builds a CRUD helper set for a lowercase REST resource.
 * @param {string} resource
 */
function crud(resource) {
  return {
    getAll: async (params) => (await apiClient.get(`/${resource}`, params ? { params } : undefined)).data,
    /* One page: resolves to { items, total, page, pageSize, totalPages }.
       Only endpoints that support paging (applicants, interns) accept this. */
    getPage: async (params = {}) =>
      (await apiClient.get(`/${resource}`, { params: { page: 1, ...params } })).data,
    getById: async (id) => (await apiClient.get(`/${resource}/${id}`)).data,
    create: async (data) => (await apiClient.post(`/${resource}`, data)).data,
    update: async (id, data) => (await apiClient.put(`/${resource}/${id}`, data)).data,
    delete: async (id) => (await apiClient.delete(`/${resource}/${id}`)).data
  }
}

/**
 * Session helpers. The token and profile are kept in localStorage
 * so the axios interceptor above can read them.
 */
export const authAPI = {
  login: async (email, password) => {
    const { data } = await apiClient.post('/auth/login', { email, password })
    saveSession(data)
    return data.profile
  },
  /* No session is returned: the email must be verified and HR must approve first. */
  register: async (payload) => (await apiClient.post('/auth/register', payload)).data,
  confirmEmail: async (payload) => (await apiClient.post('/auth/confirm-email', payload)).data,
  resendConfirmation: async (email) => (await apiClient.post('/auth/resend-confirmation', { email })).data,
  me: async () => {
    const { data } = await apiClient.get('/auth/me')
    saveProfile(data)
    return data
  },
  logout: () => clearSession(),
  forgotPassword: async (email) => (await apiClient.post('/auth/forgot-password', { email })).data,
  resetPassword: async (payload) => (await apiClient.post('/auth/reset-password', payload)).data
}

export function saveProfile(profile) {
  localStorage.setItem('ojtUser', JSON.stringify(profile))
}

export function saveSession(data) {
  localStorage.setItem('authToken', data.token)
  localStorage.setItem('ojtExpiresAt', data.expiresAt)
  saveProfile(data.profile)
}

export function clearSession() {
  localStorage.removeItem('authToken')
  localStorage.removeItem('ojtUser')
  localStorage.removeItem('ojtExpiresAt')
}

/** The current profile from localStorage. */
export function currentUser() {
  try {
    return JSON.parse(localStorage.getItem('ojtUser') || 'null')
  } catch {
    return null
  }
}

/** True when someone is signed in and their role is HR Admin. */
export function isHRAdmin() {
  return (currentUser()?.roles || []).includes('HRAdmin')
}

/** True when the role is Intern and not HR Admin. */
export function isIntern() {
  const roles = currentUser()?.roles || []
  return roles.includes('Intern') && !roles.includes('HRAdmin')
}

/** True for department supervisors / signatories who are not HR Admin. */
export function isSupervisor() {
  const roles = currentUser()?.roles || []
  return roles.includes('Supervisor') && !roles.includes('HRAdmin')
}

export const schoolsAPI = crud('schools')
export const internsAPI = {
  ...crud('interns'),
  /* Current ID code (null until an ID is generated). Reading never changes it. */
  attendanceQr: async (id) => (await apiClient.get(`/interns/${id}/attendance-qr`)).data,
  /* Issues a new unique code for a new ID; the previous card stops working. */
  issueAttendanceQr: async (id) => (await apiClient.post(`/interns/${id}/attendance-qr`)).data
}
export const applicantsAPI = {
  ...crud('applicants'),
  /* Preview the start and end date before saving. */
  estimateDates: async (payload) => (await apiClient.post('/applicants/estimate-dates', payload)).data,
  /* Hire the applicant: copies the profile to an Intern and works out the dates. */
  hire: async (id, payload) => (await apiClient.post(`/applicants/${id}/hire`, payload)).data
}
export const internRequestsAPI = {
  ...crud('internrequests'),
  /* Only the requests that still have open slots. */
  available: async () => (await apiClient.get('/internrequests/available')).data,
  /* Change only the status (e.g. open a supervisor's Pending request). */
  setStatus: async (request, status) =>
    (await apiClient.put(`/internrequests/${request.id}`, { ...request, status })).data
}

/**
 * Supervisor / signatory portal. Every endpoint is scoped server-side to the
 * department of the signed-in supervisor.
 */
export const supervisorAPI = {
  department: async () => (await apiClient.get('/supervisor/department')).data,
  interns: async (params = {}) => (await apiClient.get('/supervisor/interns', { params })).data,
  dtr: async (params = {}) => (await apiClient.get('/supervisor/dtr', { params })).data,
  timeAdjustments: async (status = 'Pending') =>
    (await apiClient.get('/supervisor/time-adjustments', { params: { status } })).data,
  reviewTimeAdjustment: async (id, decision) =>
    (await apiClient.post(`/supervisor/time-adjustments/${id}/review`, { decision })).data,
  applicants: async (params = {}) => (await apiClient.get('/supervisor/applicants', { params })).data,
  orientations: async (params = {}) => (await apiClient.get('/supervisor/orientations', { params })).data,
  slots: async () => (await apiClient.get('/supervisor/slots')).data,
  requestSlots: async (payload) => (await apiClient.post('/supervisor/slots', payload)).data,
  updateSlots: async (id, payload) => (await apiClient.put(`/supervisor/slots/${id}`, payload)).data
}
export const programsAPI = crud('programs')
export const signatoriesAPI = crud('signatories')
export const dtrAPI = crud('dtr')
export const internPortalAPI = {
  getPortal: async () => (await apiClient.get('/intern/portal')).data,
  logTime: async (payload) => (await apiClient.post('/Attendance/LogTime', { payload })).data,
  scanDtr: async (payload) => (await apiClient.post('/Attendance/LogTime', { payload })).data,
  requestDocument: async (documentType, notes = '') =>
    (await apiClient.post('/intern/documents', { documentType, notes })).data,
  requestAdjustment: async ({ attendanceLogId, requestedTime, targetField, reason }) =>
    (await apiClient.post('/Attendance/RequestAdjustment', {
      attendanceLogId,
      requestedTime,
      targetField,
      reason
    })).data
}
export const notificationsAPI = {
  getAll: async (take = 20) => (await apiClient.get('/notifications', { params: { take } })).data,
  markRead: async (id) => (await apiClient.patch(`/notifications/${id}/read`)).data,
  markAllRead: async () => (await apiClient.patch('/notifications/read-all')).data,
  clear: async () => (await apiClient.delete('/notifications')).data
}

/** Kasalukuyang account: profile at change-password. */
export const accountAPI = {
  getProfile: async () => (await apiClient.get('/account/profile')).data,
  /* Important changes by a Supervisor or Intern come back as profile.pendingRequest (HR approves them). */
  updateProfile: async (payload) => (await apiClient.put('/account/profile', payload)).data,
  cancelChangeRequest: async () => (await apiClient.post('/account/profile/change-request/cancel')).data,
  /* The server signs out other devices and returns a fresh token for this one. */
  changePassword: async (payload) => {
    const data = (await apiClient.post('/account/change-password', payload)).data
    if (data?.token) {
      localStorage.setItem('authToken', data.token)
      localStorage.setItem('ojtExpiresAt', data.expiresAt)
    }
    return data
  }
}

/** HR Admin only: list and manage user accounts. */
export const adminUsersAPI = {
  getAll: async (role = '') =>
    (await apiClient.get('/admin/users', { params: role ? { role } : {} })).data,
  /* One page: resolves to { items, total, page, pageSize, totalPages }. */
  getPage: async (params = {}) =>
    (await apiClient.get('/admin/users', { params: { page: 1, ...params } })).data,
  create: async (payload) => (await apiClient.post('/admin/users', payload)).data,
  update: async (id, payload) => (await apiClient.put(`/admin/users/${id}`, payload)).data,
  sendPasswordReset: async (id) => (await apiClient.post(`/admin/users/${id}/password-reset`)).data,
  approve: async (id) => (await apiClient.post(`/admin/users/${id}/approve`)).data,
  /* Sign-in refused and open sessions end. A reason is required. */
  lock: async (id, reason) => (await apiClient.post(`/admin/users/${id}/lock`, { reason })).data,
  /* Lifts the lock and clears the failed sign-in counter. */
  unlock: async (id) => (await apiClient.post(`/admin/users/${id}/unlock`)).data,
  availablePeople: async () => (await apiClient.get('/admin/users/available-people')).data
}

/** HR Admin only: approve or reject the profile changes Supervisors and Interns ask for. */
export const profileChangesAPI = {
  /* One page: resolves to { items, total, page, pageSize, totalPages }. */
  getPage: async (params = {}) =>
    (await apiClient.get('/admin/profile-changes', { params: { page: 1, ...params } })).data,
  pendingCount: async () => (await apiClient.get('/admin/profile-changes/pending-count')).data?.count || 0,
  approve: async (id) => (await apiClient.post(`/admin/profile-changes/${id}/approve`)).data,
  reject: async (id, reason) => (await apiClient.post(`/admin/profile-changes/${id}/reject`, { reason })).data
}

/** Upload limits shared with the API (see src/utils/uploads.js). */
export const uploadsAPI = {
  policy: async () => (await apiClient.get('/uploads/policy')).data
}

/** HR Admin only: review attendance time adjustment requests. */
export const hrAttendanceAPI = {
  getPending: async () => (await apiClient.get('/HR/AttendanceRequests/Pending')).data,
  approve: async (id) => (await apiClient.post(`/HR/AttendanceRequests/Approve/${id}`)).data,
  reject: async (id) => (await apiClient.post(`/HR/AttendanceRequests/Reject/${id}`)).data,
  eligibleForCertificate: async () => (await apiClient.get('/HR/Certificates/Eligible')).data,
  logGeneratedDocument: async (payload) => (await apiClient.post('/HR/Documents/Generated', payload)).data,
  /* Permanent issuance history (ID cards and certificates) per intern. */
  getGeneratedDocuments: async (internId = null) =>
    (await apiClient.get('/HR/Documents/Generated', { params: internId ? { internId } : {} })).data
}

/**
 * HR Admin only: renders the Certificate of Completion and emails the PDF to
 * the intern's registered address. Rendering plus delivery can take longer than
 * a normal API call, so this request gets a longer timeout.
 */
export const certificateAPI = {
  generateAndSend: async (internId, payload = {}) =>
    (await apiClient.post(`/Certificate/GenerateAndSend/${internId}`, payload, { timeout: 60000 })).data
}

/** HR Admin only: audit trail of every user's actions. */
export const logsAPI = {
  getAll: async ({ category = 'all', search = '', take = 500 } = {}) =>
    (await apiClient.get('/logs', {
      params: { category, search, take }
    })).data
}

export default apiClient
