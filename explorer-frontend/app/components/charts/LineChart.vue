<template>
  <div>
    <canvas ref="ctxRef" role="img" :aria-label="props.data.title" />
  </div>
</template>

<script setup lang="ts">
import type { ChartOptions } from "chart.js";
import type { GraphData } from "@/models/System/GraphData";
import { Chart } from "chart.js";
import { useThemeState } from "@/composables/States";

const props = defineProps<{
  data: GraphData;
}>();

const ctxRef = ref<HTMLCanvasElement | null>(null);
const themeState = useThemeState();

watch([() => props.data, themeState], () => {
  if (chart == null)
    return;
  chart.options = getChartOptions();
  chart.update();
});

let chart: Chart | null = null;
const getChartOptions = (): ChartOptions => {
  const textColor = themeState.value === "dark" ? "#d1d5db" : "#374151";
  return {
    responsive: true,
    maintainAspectRatio: true,
    plugins: {
      title: {
        display: true,
        text: props.data.title,
        color: textColor,
      },
      legend: {
        display: false,
        labels: {
          usePointStyle: true,
        },
      },
    },
    scales: {
      x: {
        type: "linear",
        position: "bottom",
        display: true,

        title: {
          display: true,
          text: props.data.xaxisTitle,
          color: textColor,
        },
        ticks: {
          maxTicksLimit: 12,
          color: textColor,
        },
      },
      y: {
        display: true,
        title: {
          display: true,
          text: props.data.yaxisTitle,
          color: textColor,
        },
        ticks: { color: textColor },
      },
    },
  };
};

onBeforeUnmount(() => chart?.destroy());
onMounted(() => {
  const ctx = ctxRef.value?.getContext("2d");
  chart = new Chart(ctx!, {
    type: "line",
    data: {
      labels: props.data.labels,
      datasets: [
        {
          label: "",
          data: props.data.data,
          borderColor: "#36a2eb",
          borderWidth: 1,
          backgroundColor: "#84CBFA",
          fill: "origin",
          pointRadius: 1,
        },
      ],
    },
    options: getChartOptions(),
  });
});
</script>