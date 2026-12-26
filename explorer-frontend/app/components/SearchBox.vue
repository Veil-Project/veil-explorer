<template>
  <div class="flex justify-center">
    <form
      method="post" class="
        block
        relative
        max-w-7xl
        w-full
        my-6
        text-gray-600
        dark:text-gray-300
      " @submit.prevent="search()"
    >
      <span class="absolute inset-y-0 left-0 flex items-center pl-3">
        <button type="submit" :aria-label="t('Core.Search.Action')" class="p-1 focus:outline-none focus-visible:outline focus-visible:outline-2 focus-visible:outline-sky-700 dark:focus-visible:outline-sky-400">
          <svg
            fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" stroke-width="2"
            viewBox="0 0 24 24" class="w-6 h-6" :aria-label="t('Core.Search.Action')"
          >
            <path d="M21 21l-6-6m2-5a7 7 0 11-14 0 7 7 0 0114 0z"></path>
          </svg>
        </button>
      </span>
      <input
        id="searchbox" v-model="searchmodel" type="text" name="q" class="
          py-4
          text-sm
          rounded
          pl-12
          pr-4
          focus:outline-none
          focus-visible:outline
          focus-visible:outline-2
          focus-visible:outline-sky-700
          dark:focus-visible:outline-sky-400
          w-full
          text-gray-700
          bg-gray-300
          dark:text-gray-300 dark:bg-gray-600
        " :placeholder="t('Core.Search.Placeholcer')" autocomplete="off" :aria-label="t('Core.Search.Label')"
        @input="onInput"
      />
      <p v-if="searchError" role="alert" class="mt-2 text-sm text-rose-700 dark:text-rose-400">
        {{ t("Core.Search.Error") }}
      </p>
    </form>
  </div>
</template>

<script setup lang="ts">
import type { SearchResponse } from "@/models/API/SearchResponse";
import { EntityType } from "@/models/API/SearchResponse";

const { t } = useI18n();
const { getApiPath } = useConfigs();
const searchmodel = ref<string>("");
const searchError = ref(false);
const router = useRouter();
const { chainPath } = useRoutingHelper();
let searchRevision = 0;

const onInput = () => {
  searchRevision++;
  searchError.value = false;
};

const search = async () => {
  const query = searchmodel.value.trim();
  if (query === "")
    return;
  const revision = ++searchRevision;
  searchError.value = false;
  let resData: SearchResponse | null;
  try {
    resData = await $fetch<SearchResponse | null>(`${getApiPath()}/search`, {
      method: "POST",
      body: { query },
    });
  }
  catch (error) {
    if (revision === searchRevision) {
      console.error("Search request failed", error);
      searchError.value = true;
    }
    return;
  }

  if (revision !== searchRevision)
    return;

  const data = resData;
  if (data === null) {
    await router.push(chainPath("/search/notfound"));
    return;
  }

  if (data.query !== query) {
    console.error("Search response does not match the requested query");
    searchError.value = true;
    return;
  }

  switch (data.type) {
    case EntityType.UNKNOWN:
      await router.push(chainPath("/search/notfound"));
      break;
    case EntityType.BLOCK_HEIGHT:
      await router.push(chainPath(`/block-height/${data.query}`));
      break;
    case EntityType.BLOCK_HASH:
      await router.push(chainPath(`/block/${data.query}`));
      break;
    case EntityType.TRANSACTION_HASH:
      await router.push(chainPath(`/tx/${data.query}`));
      break;
    case EntityType.ADDRESS:
      await router.push(chainPath(`/address/${data.query}`));
      break;
    default:
      console.error("Search response contains an unknown result type", data.type);
      searchError.value = true;
  }
};
</script>