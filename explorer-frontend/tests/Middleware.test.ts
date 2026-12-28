import { afterEach, describe, expect, it, vi } from "vitest";

describe("route middleware", () => {
  afterEach(() => {
    vi.resetModules();
    vi.unstubAllGlobals();
  });

  it("uses the configured default chain when the stored chain is invalid", async () => {
    const chainState = { value: "" };
    vi.stubGlobal("defineNuxtRouteMiddleware", (middleware: unknown) => middleware);
    vi.stubGlobal("useChainState", () => chainState);
    vi.stubGlobal("useCookie", () => ({ value: "invalid" }));
    vi.stubGlobal("useRuntimeConfig", () => ({
      public: {
        chainDefault: "main",
        chainApis: [{ name: "main", path: "https://main.example/api" }],
      },
    }));

    const { default: middleware } = await import("../app/middleware/chain.global");
    middleware({} as Parameters<typeof middleware>[0]);

    expect(chainState.value).toBe("main");
  });

  it("rejects unknown chains instead of showing the default chain's data", async () => {
    const chainState = { value: "" };
    const error = { statusCode: 404, statusMessage: "Unknown chain" };
    const abortNavigation = vi.fn(value => value);
    vi.stubGlobal("defineNuxtRouteMiddleware", (middleware: unknown) => middleware);
    vi.stubGlobal("useChainState", () => chainState);
    vi.stubGlobal("useCookie", () => ({ value: "main" }));
    vi.stubGlobal("useRuntimeConfig", () => ({
      public: {
        chainDefault: "main",
        chainApis: [{ name: "main", path: "https://main.example/api" }],
      },
    }));
    vi.stubGlobal("createError", () => error);
    vi.stubGlobal("abortNavigation", abortNavigation);

    const { default: middleware } = await import("../app/middleware/chain.global");
    const result = middleware({ params: { chain: "invalid" } } as Parameters<typeof middleware>[0]);

    expect(chainState.value).toBe("main");
    expect(abortNavigation).toHaveBeenCalledWith(error);
    expect(result).toBe(error);
  });

  it("redirects server-side home requests to the active chain path", async () => {
    const navigateTo = vi.fn((path: string, options: object) => ({ path, options }));
    vi.stubGlobal("defineNuxtRouteMiddleware", (middleware: unknown) => middleware);
    vi.stubGlobal("useNuxtApp", () => ({ $localePath: (path: string) => `/ru${path}` }));
    vi.stubGlobal("useChainState", () => ({ value: "test" }));
    vi.stubGlobal("navigateTo", navigateTo);

    const { default: middleware } = await import("../app/middleware/home");
    const result = middleware({} as Parameters<typeof middleware>[0], {} as Parameters<typeof middleware>[1]);

    expect(navigateTo).toHaveBeenCalledWith("/ru/test", { redirectCode: 301 });
    expect(result).toEqual({ path: "/ru/test", options: { redirectCode: 301 } });
  });
});