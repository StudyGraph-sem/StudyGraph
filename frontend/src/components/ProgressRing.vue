<script setup lang="ts">
defineProps<{ percentage: number }>()
</script>

<template>
  <svg
    class="progress-ring"
    viewBox="0 0 120 120"
    role="img"
    :aria-label="`Взвешенный прогресс: ${percentage}%`"
  >
    <circle class="ring-track" cx="60" cy="60" r="48" />
    <circle
      class="ring-value"
      cx="60"
      cy="60"
      r="48"
      pathLength="100"
      :stroke-dasharray="`${percentage} ${100 - percentage}`"
      transform="rotate(-90 60 60)"
    />
    <text x="60" y="60" text-anchor="middle" dominant-baseline="central">
      {{ percentage.toLocaleString('ru-RU', { maximumFractionDigits: 1 }) }}%
    </text>
  </svg>
</template>

<style scoped>
.progress-ring {
  width: 150px;
  height: 150px;
  flex-shrink: 0;
}
circle {
  fill: none;
  stroke-width: 10;
}
.ring-track {
  stroke: #e6e6e6;
}
.ring-value {
  stroke: #171717;
}
text {
  font:
    bold 22px system-ui,
    sans-serif;
  fill: #171717;
}
</style>
