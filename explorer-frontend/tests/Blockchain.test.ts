import { describe, expect, it } from "vitest";
import { useBlockchain } from "../app/composables/Blockchain";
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
});