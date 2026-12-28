<template>
  <div class="grid md:grid-cols-2 lg:grid-cols-4 gap-3">
    <div class="rounded p-4 text-xs bg-gray-50 dark:bg-gray-800">
      <div class="font-semibold mb-2 text-sm">
        {{ t("NetworkSummary.Blockchain") }}
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <CubeIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" />
          <span>{{ t("NetworkSummary.LastIndexedBlock") }}</span>
        </div>
        <div class="text-right">
          {{ backgroundData?.currentSyncedBlock ?? t("Core.NoData") }}
        </div>
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <HashtagIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" /><span>{{ t("NetworkSummary.BestBlockHash")
          }}</span>
        </div>
        <div class="text-right overflow-hidden text-ellipsis max-right-width">
          {{ blockchainData?.bestblockhash ?? t("Core.NoData") }}
        </div>
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <ArrowPathIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" /><span>{{
            t("NetworkSummary.LastBlockUpdate")
          }}</span>
        </div>
        <div class="text-right overflow-hidden text-ellipsis max-right-width">
          <span v-if="blockchainData != null">{{
            formatDateTimeLocal(blockchainData?.mediantime)
          }}</span>
          <span v-else>{{ t("Core.NoData") }}</span>
        </div>
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <CircleStackIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" />
          <span>{{ t("NetworkSummary.DataSize") }}</span>
        </div>
        <div class="text-right max-right-width">
          {{ getSize() }}
        </div>
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <PuzzlePieceIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" />
          <span>{{ t("NetworkSummary.NextSuperblock") }}</span>
        </div>
        <div class="text-right max-right-width">
          {{ blockchainData?.next_super_block ?? t("Core.NoData") }}
        </div>
      </div>
    </div>
    <div class="rounded p-4 text-xs bg-gray-50 dark:bg-gray-800">
      <div class="font-semibold mb-2 text-sm">
        {{ t("NetworkSummary.Difficulty") }}
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <CreditCardIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" />
          <span>PoS</span>
        </div>
        <div class="text-right">
          {{ blockchainData?.difficulty_pos ?? t("Core.NoData") }}
        </div>
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <CpuChipIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" /><span>ProgPow</span>
        </div>
        <div class="text-right">
          {{ blockchainData?.difficulty_progpow ?? t("Core.NoData") }}
        </div>
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <BoltIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" /><span>RandomX</span>
        </div>
        <div class="text-right">
          {{ blockchainData?.difficulty_randomx ?? t("Core.NoData") }}
        </div>
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <ServerIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" />
          <span>SHA256D</span>
        </div>
        <div class="text-right">
          {{ blockchainData?.difficulty_sha256d ?? t("Core.NoData") }}
        </div>
      </div>
    </div>
    <div class="rounded p-4 text-xs bg-gray-50 dark:bg-gray-800">
      <div class="font-semibold mb-2 text-sm">
        {{ t("NetworkSummary.BlockSplit") }}
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <CreditCardIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" />
          <span>PoS</span>
        </div>
        <div class="text-right">
          <span
            v-if="backgroundData != null
              && backgroundData.algoStats != null
              && backgroundData.algoStats.pos != null
            "
          >{{ backgroundData?.algoStats?.pos }} ({{
            calculateBlocksplit(backgroundData?.algoStats?.pos)
          }}%)</span>
          <span v-else>{{ t("Core.NoData") }}</span>
        </div>
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <CpuChipIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" /><span>ProgPow</span>
        </div>
        <div class="text-right">
          <span
            v-if="backgroundData != null
              && backgroundData.algoStats != null
              && backgroundData.algoStats.progpow != null
            "
          >{{ backgroundData?.algoStats?.progpow }} ({{
            calculateBlocksplit(backgroundData?.algoStats?.progpow)
          }}%)</span>
          <span v-else>{{ t("Core.NoData") }}</span>
        </div>
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <BoltIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" /><span>RandomX</span>
        </div>
        <div class="text-right">
          <span
            v-if="backgroundData != null
              && backgroundData.algoStats != null
              && backgroundData.algoStats.randomx != null
            "
          >{{ backgroundData?.algoStats?.randomx }} ({{
            calculateBlocksplit(backgroundData?.algoStats?.randomx)
          }}%)</span>
          <span v-else>{{ t("Core.NoData") }}</span>
        </div>
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <ServerIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" />
          <span>SHA256D</span>
        </div>
        <div class="text-right">
          <span v-if="backgroundData != null && backgroundData.algoStats != null">{{ backgroundData?.algoStats?.sha256d }}
            ({{
              calculateBlocksplit(backgroundData?.algoStats?.sha256d)
            }}%)</span>
          <span v-else>{{ t("Core.NoData") }}</span>
        </div>
      </div>
    </div>
    <div class="rounded p-4 text-xs bg-gray-50 dark:bg-gray-800">
      <div class="font-semibold mb-2 text-sm">
        {{ t("NetworkSummary.Supply") }}
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <BanknotesIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" />
          <span>{{ t("NetworkSummary.Total") }}</span>
        </div>
        <div class="text-right">
          <span v-if="blockchainData != null">
            {{ blockchainData?.moneysupply / supplyDelimiter }}
          </span>
          <span v-else>{{ t("Core.NoData") }}</span>
        </div>
      </div>
      <div class="flex justify-between mb-2">
        <div class="flex items-center">
          <ChartBarIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" /><span>{{ t("NetworkSummary.ZerocoinTotal")
          }}</span>
        </div>
        <div class="text-right">
          <span v-if="zerocoinTotal != null">{{ (zerocoinTotal / supplyDelimiter).toFixed(2) }} ({{ supplyPercentage(zerocoinTotal) }})</span>
          <span v-else>{{ t("Core.NoData") }}</span>
        </div>
      </div>
      <div v-if="blockchainData != null && blockchainData.zerocoinsupply != null">
        <div
          v-for="(val, index) in zerocoinDenominations" :key="`denom-${index}`" class="flex justify-between mb-2"
        >
          <div class="flex items-center">
            <ChartPieIcon class="h-5 w-5 mr-2 text-sky-700 dark:text-sky-400" /><span>{{ val.denom }}-denom</span>
          </div>
          <div class="text-right">
            {{ (val.amount / supplyDelimiter).toFixed(2) }} ({{ supplyPercentage(val.amount) }})
          </div>
        </div>
      </div>
    </div>
  </div>
</template>

<script setup lang="ts">
import {
  ArrowPathIcon,
  // ,
  BanknotesIcon,
  BoltIcon,
  ChartBarIcon,
  ChartPieIcon,
  CircleStackIcon,
  CpuChipIcon,
  //
  CreditCardIcon,
  CubeIcon,
  HashtagIcon,
  PuzzlePieceIcon,
  ServerIcon,
} from "@heroicons/vue/24/solid";
import { useFormatting } from "@/composables/Formatting";
import { useBackgroundInfo, useBlockchainInfo } from "@/composables/States";
import { COIN } from "@/core/Constants";

const { t } = useI18n();
const { formatDateTimeLocal } = useFormatting();
const blockchainData = useBlockchainInfo();
const backgroundData = useBackgroundInfo();

const supplyDelimiter = ref(COIN);

const getSize = () => {
  let size = blockchainData.value?.size_on_disk ?? t("Core.NoData");
  if (blockchainData.value != null) {
    size
      = `${((size as number) / 1024 / 1024 / 1024).toFixed(2).toString()} GB`;
  }
  return size;
};

const calculateBlocksplit = (val: number) => {
  const stats = backgroundData.value?.algoStats;
  const overall = (stats?.pos ?? 0) + (stats?.progpow ?? 0) + (stats?.randomx ?? 0) + (stats?.sha256d ?? 0);
  return overall === 0 ? "0.00" : ((val / overall) * 100).toFixed(2);
};

const zerocoinTotal = computed(() =>
  blockchainData.value?.zerocoinsupply?.find(entry => entry.denom === "total")?.amount,
);
const zerocoinDenominations = computed(() =>
  blockchainData.value?.zerocoinsupply?.filter(entry => entry.denom !== "total") ?? [],
);
const supplyPercentage = (amount: number) => {
  const total = blockchainData.value?.moneysupply;
  return total ? `${((amount / total) * 100).toFixed(2)}%` : t("Core.NoData");
};
</script>

<style scoped>
.max-right-width {
  max-width: 120px;
}
</style>