import { afterEach, describe, expect, it, vi } from "vitest";
import { useUI } from "../app/composables/UI";

describe("useUI.scrollToAnimated", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("reaches the target without scheduling another frame after its duration has elapsed", () => {
    const requestFrame = vi.fn();
    vi.stubGlobal("requestAnimationFrame", requestFrame);
    const element = { scrollTop: 0 } as HTMLElement;

    useUI().scrollToAnimated(element, 0, 100, 100, 0);

    expect(requestFrame).not.toHaveBeenCalled();
    expect(element.scrollTop).toBe(100);
  });

  it("moves directly to the target when the animation start point is invalid", () => {
    const requestFrame = vi.fn();
    vi.stubGlobal("requestAnimationFrame", requestFrame);
    const element = { scrollTop: 0 } as HTMLElement;

    useUI().scrollToAnimated(element, 0, 100, 100, 150);

    expect(element.scrollTop).toBe(100);
    expect(requestFrame).not.toHaveBeenCalled();
  });

  it("reaches the target when a frame is delayed beyond the duration", () => {
    vi.spyOn(Date, "now").mockReturnValue(100);
    vi.stubGlobal("requestAnimationFrame", (callback: FrameRequestCallback) => {
      callback(100);
      return 1;
    });
    const element = { scrollTop: 0 } as HTMLElement;

    useUI().scrollToAnimated(element, 0, 100, 100, 50, 0);

    expect(element.scrollTop).toBe(100);
  });

  it("animates upward to a smaller scroll position", () => {
    vi.spyOn(Date, "now").mockReturnValue(100);
    vi.stubGlobal("requestAnimationFrame", (callback: FrameRequestCallback) => {
      callback(100);
      return 1;
    });
    const element = { scrollTop: 100 } as HTMLElement;

    useUI().scrollToAnimated(element, 100, 0, 100, 50, 0);

    expect(element.scrollTop).toBe(0);
  });
});