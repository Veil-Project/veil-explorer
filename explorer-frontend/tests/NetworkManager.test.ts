import { afterEach, describe, expect, it, vi } from "vitest";

const signalR = vi.hoisted(() => {
  const handlers = new Map<string, (...args: unknown[]) => void>();
  const connection = {
    on: vi.fn((event: string, handler: (...args: unknown[]) => void) => handlers.set(event, handler)),
    start: vi.fn().mockResolvedValue(undefined),
  };
  const builder = {
    withUrl: vi.fn(),
    withAutomaticReconnect: vi.fn(),
    configureLogging: vi.fn(),
    build: vi.fn(() => connection),
  };
  builder.withUrl.mockReturnValue(builder);
  builder.withAutomaticReconnect.mockReturnValue(builder);
  builder.configureLogging.mockReturnValue(builder);
  return { builder, connection, handlers };
});

vi.mock("@microsoft/signalr", () => ({
  HubConnectionBuilder: vi.fn(() => signalR.builder),
  LogLevel: { Error: 4 },
}));

describe("useNetworkManager", () => {
  afterEach(() => {
    vi.resetModules();
    vi.unstubAllGlobals();
    signalR.handlers.clear();
    vi.clearAllMocks();
  });

  it("connects to the chain events hub and updates shared state from events", async () => {
    const states = new Map<string, { value: unknown }>();
    vi.stubGlobal("useRuntimeConfig", () => ({
      public: {
        chainDefault: "main",
        chainApis: [{ name: "main", path: "https://main.example/api" }],
      },
    }));
    vi.stubGlobal("useChainState", () => ({ value: "main" }));
    vi.stubGlobal("useState", (key: string, initialValue: () => unknown) => {
      if (!states.has(key))
        states.set(key, { value: initialValue() });
      return states.get(key)!;
    });

    const { useNetworkManager } = await import("../app/composables/NetworkManager");
    useNetworkManager().connect();

    expect(signalR.builder.withUrl).toHaveBeenCalledWith("https://main.example/api/events");
    expect(signalR.connection.start).toHaveBeenCalledOnce();

    const chainInfo = { blocks: 42 };
    const algoStats = { difficulty: 10 };
    const block = { height: 43 };
    signalR.handlers.get("blockchainInfoUpdated")?.(chainInfo);
    signalR.handlers.get("backgroundInfoUpdated")?.(42, algoStats);
    signalR.handlers.get("blocksUpdated")?.(block);

    expect(states.get("blockchainInfo")?.value).toBe(chainInfo);
    expect(states.get("backgroundInfo")?.value).toEqual({ currentSyncedBlock: 42, algoStats });
    expect(states.get("latestBlockInfo")?.value).toBe(block);
  });
});