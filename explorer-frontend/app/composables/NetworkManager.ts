import type { SimplifiedBlock } from "@/models/API/SimplifiedBlock";
import type { GetBlockchainInfoResult } from "@/models/Node/GetBlockchainInfoResult";
import type { GetChainalgoStatsResult } from "@/models/Node/GetChainalgoStatsResult";
import * as signalR from "@microsoft/signalr";
import { useConfigs } from "@/composables/Configs";
import { useBackgroundInfo, useBlockchainInfo, useLatestBlockInfo } from "@/composables/States";

export const useNetworkManager = () => {
  const { getApiPath } = useConfigs();
  const backgroundInfoDataState = useBackgroundInfo();
  const blockchainInfoDataState = useBlockchainInfo();
  const latestBlockState = useLatestBlockInfo();
  let connection: signalR.HubConnection | null = null;
  let retryTimer: ReturnType<typeof setTimeout> | undefined;
  let stopped = false;

  const start = async () => {
    if (stopped || connection === null)
      return;
    try {
      await connection.start();
    }
    catch (error) {
      if (!stopped) {
        console.error("Failed to connect to live updates", error);
        retryTimer = setTimeout(() => start(), 5000);
      }
    }
  };

  const connect = () => {
    if (connection !== null)
      return;
    stopped = false;
    connection = new signalR.HubConnectionBuilder()
      .withUrl(`${getApiPath()}/events`)
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: (retryContext) => {
          return 5000;
        },
      })
      .configureLogging(signalR.LogLevel.Error)
      .build();

    connection.on("blockchainInfoUpdated", (chainInfo: GetBlockchainInfoResult) => {
      blockchainInfoDataState.value = chainInfo;
    });
    connection.on("backgroundInfoUpdated", (currentSyncedBlock: number, algoStats: GetChainalgoStatsResult) => {
      backgroundInfoDataState.value = {
        currentSyncedBlock,
        algoStats,
      };
    });
    connection.on("blocksUpdated", (simplifiedBlock: SimplifiedBlock) => {
      latestBlockState.value = simplifiedBlock;
    });

    void start();
  };

  const disconnect = () => {
    stopped = true;
    clearTimeout(retryTimer);
    const activeConnection = connection;
    connection = null;
    if (activeConnection)
      void activeConnection.stop().catch(error => console.error("Failed to disconnect from live updates", error));
  };

  return { connect, disconnect };
};