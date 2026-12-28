import { afterEach, describe, expect, it, vi } from "vitest";

const responseHeader = vi.hoisted(() => vi.fn());
vi.mock("h3", () => ({ setResponseHeader: responseHeader }));

function importHandler(handlerName: string) {
  switch (handlerName) {
    case "getblockchaininfo":
      return import("../server/api/getblockchaininfo");
    case "getchainalgostats":
      return import("../server/api/getchainalgostats");
    case "getmoneysupply":
      return import("../server/api/getmoneysupply");
    default:
      throw new Error(`Unknown handler: ${handlerName}`);
  }
}

describe("server API handlers", () => {
  afterEach(() => {
    vi.resetModules();
    vi.unstubAllGlobals();
    vi.clearAllMocks();
  });

  it.each([
    ["getblockchaininfo", "getblockchaininfo"],
    ["getchainalgostats", "getchainalgostats"],
    ["getmoneysupply", "getmoneysupply"],
  ])("proxies %s to the default chain backend", async (handlerName, endpoint) => {
    const fetch = vi.fn().mockResolvedValue({ ok: true });
    const setResponseStatus = vi.fn();
    vi.stubGlobal("defineEventHandler", (handler: unknown) => handler);
    vi.stubGlobal("useRuntimeConfig", () => ({
      public: {
        chainDefault: "main",
        chainApis: [{ name: "main", path: "https://main.example/api" }],
      },
    }));
    vi.stubGlobal("$fetch", fetch);
    vi.stubGlobal("setResponseStatus", setResponseStatus);

    const { default: handler } = await importHandler(handlerName);
    const result = await handler({} as Parameters<typeof handler>[0]);

    expect(fetch).toHaveBeenCalledWith(`https://main.example/api/${endpoint}`);
    expect(setResponseStatus).toHaveBeenCalledWith(expect.anything(), 200);
    expect(responseHeader).toHaveBeenCalledWith(expect.anything(), "content-type", "application/json");
    expect(result).toEqual({ ok: true });
  });

  it("sanitizes the address path parameter before proxying", async () => {
    const fetch = vi.fn().mockResolvedValue({ balance: 12 });
    vi.stubGlobal("defineEventHandler", (handler: unknown) => handler);
    vi.stubGlobal("useRuntimeConfig", () => ({
      public: {
        chainDefault: "main",
        chainApis: [{ name: "main", path: "https://main.example/api" }],
      },
    }));
    vi.stubGlobal("$fetch", fetch);
    vi.stubGlobal("setResponseStatus", vi.fn());

    const { default: handler } = await import("../server/api/getaddressbalance/[...address]");
    const result = await handler({ context: { params: { address: "veil!@#123" } } } as Parameters<typeof handler>[0]);

    expect(fetch).toHaveBeenCalledWith("https://main.example/api/getaddressbalance/veil123");
    expect(result).toEqual({ balance: 12 });
  });
});