<template>
  <nav v-if="total > 0" class="ojt-pager" aria-label="Table pages">
    <span class="ojt-pager-range">
      Showing {{ first }}–{{ last }} of {{ total }}
    </span>
    <ul v-if="totalPages > 1" class="pagination pagination-sm mb-0">
      <li class="page-item" :class="{ disabled: page <= 1 || disabled }">
        <button type="button" class="page-link" aria-label="Previous page" :disabled="page <= 1 || disabled"
                @click="emit('change', page - 1)">
          <i class="fas fa-chevron-left" aria-hidden="true"></i>
        </button>
      </li>
      <li v-for="(item, i) in pages" :key="`${item}-${i}`" class="page-item"
          :class="{ active: item === page, disabled: item === GAP || disabled }">
        <span v-if="item === GAP" class="page-link">…</span>
        <button v-else type="button" class="page-link" :aria-current="item === page ? 'page' : undefined"
                :disabled="disabled" @click="emit('change', item)">
          {{ item }}
        </button>
      </li>
      <li class="page-item" :class="{ disabled: page >= totalPages || disabled }">
        <button type="button" class="page-link" aria-label="Next page" :disabled="page >= totalPages || disabled"
                @click="emit('change', page + 1)">
          <i class="fas fa-chevron-right" aria-hidden="true"></i>
        </button>
      </li>
    </ul>
  </nav>
</template>

<script setup>
import { computed } from 'vue'

const GAP = '…'

const props = defineProps({
  page: { type: Number, required: true },
  pageSize: { type: Number, required: true },
  total: { type: Number, required: true },
  totalPages: { type: Number, required: true },
  disabled: { type: Boolean, default: false }
})

const emit = defineEmits(['change'])

const first = computed(() => (props.page - 1) * props.pageSize + 1)
const last = computed(() => Math.min(props.page * props.pageSize, props.total))

/* 1 … 4 5 [6] 7 8 … 20: first, last, and two either side of the current page. */
const pages = computed(() => {
  const count = props.totalPages
  const current = props.page
  const wanted = new Set([1, count])
  for (let p = current - 2; p <= current + 2; p++) {
    if (p >= 1 && p <= count) wanted.add(p)
  }
  const sorted = [...wanted].sort((a, b) => a - b)
  const out = []
  sorted.forEach((p, i) => {
    if (i > 0 && p - sorted[i - 1] > 1) out.push(GAP)
    out.push(p)
  })
  return out
})
</script>

<style scoped>
.ojt-pager {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.5rem 1rem;
  padding: 0.75rem 0 0.25rem;
}

.ojt-pager-range {
  color: #8a7f78;
  font-size: 0.8rem;
}
</style>
