import { afterEach, describe, expect, it, vi } from "vitest";
import { useRoutingHelper } from "../app/composables/RoutingHelper";

describe("useRoutingHelper", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("creates a localized route using the active chain", () => {
    vi.stubGlobal("useChainState", () => ({ value: "test" }));
    vi.stubGlobal("useLocalePath", () => (path: string) => `/ru${path}`);
    vi.stubGlobal("useRuntimeConfig", () => ({ public: { chainDefault: "main" } }));

    expect(useRoutingHelper().chainPath("/blocks/4")).toBe("/ru/test/blocks/4");
  });

  it("uses the default chain when route initialization failed", () => {
    vi.stubGlobal("useChainState", () => ({ value: "" }));
    vi.stubGlobal("useLocalePath", () => (path: string) => `/ru${path}`);
    vi.stubGlobal("useRuntimeConfig", () => ({ public: { chainDefault: "main" } }));

    expect(useRoutingHelper().chainPath("/")).toBe("/ru/main/");
  });
});