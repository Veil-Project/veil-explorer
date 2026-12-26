import { afterEach, describe, expect, it, vi } from "vitest";
import { useRoutingHelper } from "../app/composables/RoutingHelper";

describe("useRoutingHelper", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("creates a localized route using the active chain", () => {
    vi.stubGlobal("useChainState", () => ({ value: "test" }));
    vi.stubGlobal("useLocalePath", () => (path: string) => `/ru${path}`);

    expect(useRoutingHelper().chainPath("/blocks/4")).toBe("/ru/test/blocks/4");
  });
});