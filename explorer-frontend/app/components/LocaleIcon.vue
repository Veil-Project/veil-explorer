<template>
  <img
    v-if="code === 'en' || code === 'ru'" class="locale-icon" width="24" height="14" alt=""
    :src="`/images/locales/${code}.png`"
  />
  <span v-else class="locale-code" aria-hidden="true">{{ code }}</span>
</template>

<script setup lang="ts">
defineProps<{ code: string }>();
</script>

<style scoped>
.locale-icon {
  width: 24px;
}

.locale-code {
  display: inline-block;
  width: 24px;
  font-size: 0.75rem;
  text-align: center;
  text-transform: uppercase;
}
</style>