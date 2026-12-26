import type { SimplifiedBlock } from "../app/models/API/SimplifiedBlock";
import { describe, expect, it } from "vitest";
import { updateLatestBlocks, useBlockchain } from "../app/composables/Blockchain";
import { BlockType } from "../app/models/Data/Block";

describe("useBlockchain.getPow", () => {
  it.each([
    [BlockType.UNKNOWN, ["Unknown", "&nbsp;", null]],
    [BlockType.POW_X16RT, ["Proof-of-work", "X16RT", "X16RT"]],
    [BlockType.POW_ProgPow, ["Proof-of-work", "ProgPow", "ProgPow"]],
    [BlockType.POW_RandomX, ["Proof-of-work", "RandomX", "RandomX"]],
    [BlockType.POW_Sha256D, ["Proof-of-work", "Sha256D", "Sha256D"]],
    [BlockType.POS, ["Proof-of-stake", "&nbsp;", null]],
  ])("formats proof type %s", (proofType, expected) => {
    expect(useBlockchain().getPow(proofType)).toEqual(expected);
  });

  describe("updateLatestBlocks", () => {
    const block = (height: number, size = 1): SimplifiedBlock => ({
      height,
      size,
      weight: 1,
      proofType: 5,
      time: 1,
      medianTime: 1,
      txCount: 1,
    });

    it("replaces existing heights and ignores older unseen events", () => {
      const blocks = [block(10), block(9), block(8)];
      expect(updateLatestBlocks(blocks, block(10, 2), 3)).toBe(true);
      expect(updateLatestBlocks(blocks, block(7), 3)).toBe(false);
      expect(blocks).toEqual([block(10, 2), block(9), block(8)]);
    });

    it("adds new blocks without discarding existing entries until the list is full", () => {
      const blocks = [block(10)];
      updateLatestBlocks(blocks, block(11), 2);
      expect(blocks).toEqual([block(11), block(10)]);
      updateLatestBlocks(blocks, block(12), 2);
      expect(blocks).toEqual([block(12), block(11)]);
    });
  });
});