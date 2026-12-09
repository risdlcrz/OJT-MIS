import { ref, watch } from 'vue'

/*
 * Server-side paging for a table.
 *
 * fetchPage({ page, pageSize, search }) must return the API's paged shape:
 *   { items, total, page, pageSize, totalPages }
 *
 * Typing in `search` reloads from page 1 after a short pause. Responses
 * that arrive out of order (an older, slower request) are ignored.
 */
export function usePagedList(fetchPage, { pageSize = 25, debounceMs = 300, onError } = {}) {
  const items = ref([])
  const total = ref(0)
  const page = ref(1)
  const size = ref(pageSize)
  const totalPages = ref(0)
  const search = ref('')
  const loading = ref(false)
  const loaded = ref(false)

  let latest = 0

  async function load() {
    const request = ++latest
    loading.value = true
    try {
      const result = await fetchPage({
        page: page.value,
        pageSize: size.value,
        search: search.value.trim() || undefined
      })
      if (request !== latest) return
      items.value = result?.items || []
      total.value = result?.total || 0
      // The API moves a page past the end back to the last page.
      page.value = result?.page || 1
      totalPages.value = result?.totalPages || 0
      loaded.value = true
    } catch (error) {
      if (request !== latest) return
      if (onError) onError(error)
      else throw error
    } finally {
      if (request === latest) loading.value = false
    }
  }

  function goTo(target) {
    const next = Math.max(1, Math.min(Number(target) || 1, totalPages.value || 1))
    if (next === page.value && loaded.value) return Promise.resolve()
    page.value = next
    return load()
  }

  /* Reload from page 1, for example after a filter changes. */
  function reset() {
    page.value = 1
    return load()
  }

  let timer = null
  watch(search, () => {
    window.clearTimeout(timer)
    timer = window.setTimeout(() => { reset().catch(() => {}) }, debounceMs)
  })

  return { items, total, page, pageSize: size, totalPages, search, loading, loaded, load, goTo, reset }
}
