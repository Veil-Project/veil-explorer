import type { SimplifiedBlock } from "@/models/API/SimplifiedBlock";
import { BlockType } from "@/models/Data/Block";

export const updateLatestBlocks = (blocks: Array<SimplifiedBlock>, block: SimplifiedBlock, limit: number) => {
  const existingIndex = blocks.findIndex(existing => existing.height === block.height);
  if (existingIndex !== -1) {
    blocks[existingIndex] = block;
    return true;
  }
  if (blocks.length > 0 && block.height < blocks[0]!.height)
    return false;

  blocks.unshift(block);
  if (blocks.length > limit)
    blocks.splice(limit);
  return true;
};

export const useBlockchain = () => {
  const getPow = (proofType: BlockType) => {
    let high = "";
    let low = "&nbsp;";
    let lowI: string | null = null;

    switch (proofType) {
      case BlockType.UNKNOWN: {
        high = "Unknown";
        break;
      }
      case BlockType.POW_X16RT: {
        high = "Proof-of-work";
        low = "X16RT";
        break;
      }
      case BlockType.POW_ProgPow: {
        high = "Proof-of-work";
        low = "ProgPow";
        break;
      }
      case BlockType.POW_RandomX: {
        high = "Proof-of-work";
        low = "RandomX";
        break;
      }
      case BlockType.POW_Sha256D: {
        high = "Proof-of-work";
        low = "Sha256D";
        break;
      }
      case BlockType.POS: {
        high = "Proof-of-stake";
        break;
      }
    }

    if (low !== "&nbsp;")
      lowI = low;

    return [high, low, lowI];
  };
  return { getPow };
};