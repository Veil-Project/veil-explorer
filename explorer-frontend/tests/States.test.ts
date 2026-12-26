import { afterEach, describe, expect, it, vi } from "vitest";
import {
  useBackgroundInfo,
  useBlockchainInfo,
  useChainState,
  useLatestBlockInfo,
  useThemeState,
} from "../app/composables/States";

describe("state composables", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("uses the expected state keys and initial values", () => {
    const calls: Array<[string, unknown]> = [];
    vi.stubGlobal("useState", (key: string, initialValue: () => unknown) => {
      const value = initialValue();
      calls.push([key, value]);
      return { value };
    });

    expect(useThemeState().value).toBe("");
    expect(useChainState().value).toBe("");
    expect(useBlockchainInfo().value).toBeNull();
    expect(useBackgroundInfo().value).toBeNull();
    expect(useLatestBlockInfo().value).toBeNull();
    expect(calls.map(([key]) => key)).toEqual([
      "themestate",
      "chainstate",
      "blockchainInfo",
      "backgroundInfo",
      "latestBlockInfo",
    ]);
  });
});