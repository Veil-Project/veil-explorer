import { afterEach, describe, expect, it, vi } from "vitest";
import { parseApiString, useConfigs } from "../app/composables/Configs";

describe("parseApiString", () => {
  const chainApis = [
    { name: "main", path: "https://main.example/api" },
    { name: "test", path: "https://test.example/api" },
  ];

  it("returns the selected chain API when available", () => {
    expect(parseApiString("test", "main", chainApis)).toBe("https://test.example/api");
  });

  it("falls back to the configured default chain", () => {
    expect(parseApiString("unknown", "main", chainApis)).toBe("https://main.example/api");
  });

  it("returns an empty string when neither chain is configured", () => {
    expect(parseApiString("unknown", "missing", chainApis)).toBe("");
  });

  it("uses the current chain from runtime configuration", () => {
    vi.stubGlobal("useRuntimeConfig", () => ({
      public: { chainDefault: "main", chainApis },
    }));
    vi.stubGlobal("useChainState", () => ({ value: "test" }));

    expect(useConfigs().getApiPath()).toBe("https://test.example/api");
  });

  it("uses the default chain when the current chain is unavailable", () => {
    vi.stubGlobal("useRuntimeConfig", () => ({
      public: { chainDefault: "main", chainApis },
    }));
    vi.stubGlobal("useChainState", () => ({ value: "missing" }));

    expect(useConfigs().getApiPath()).toBe("https://main.example/api");
  });
});

afterEach(() => vi.unstubAllGlobals());