<template>
  <div class="rounded p-4 bg-gray-50 dark:bg-gray-800">
    <SharedBlocksTable :data="recentBlocks" :reactivity-fix="reactivityFix" />
  </div>
</template>

<script setup lang="ts">
import type { SimplifiedBlock } from "@/models/API/SimplifiedBlock";
import { updateLatestBlocks } from "@/composables/Blockchain";
import { useConfigs } from "@/composables/Configs";
import { useLatestBlockInfo } from "@/composables/States";

const { getApiPath } = useConfigs();
const config = useRuntimeConfig();
const latestBlock = useLatestBlockInfo();

const recentBlocksInfo = await useFetch<Array<SimplifiedBlock>>(
  `${getApiPath()}/blocks?offset=0&count=${config.public.recentBlocksCount}&sort=1`,
);
if (recentBlocksInfo.error.value)
  showError(createError({ statusCode: 500, statusMessage: "Failed to load recent blocks", cause: recentBlocksInfo.error.value }));
const recentBlocks = reactive<Array<SimplifiedBlock>>(
  recentBlocksInfo.data.value ?? [],
);
const reactivityFix = ref(0);

watch(latestBlock, (nval) => {
  if (nval == null)
    return;
  if (updateLatestBlocks(recentBlocks, nval, config.public.recentBlocksCount))
    reactivityFix.value++;
});
</script>