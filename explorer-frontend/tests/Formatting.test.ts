import { afterEach, describe, expect, it, vi } from "vitest";
import { useFormatting } from "../app/composables/Formatting";

vi.mock("../app/composables/Localization", () => ({
  useLocalization: () => ({
    getClientLocaleIgnoreCheck: () => "en-US",
  }),
}));

describe("useFormatting", () => {
  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it("formats UTC seconds as local date, time, and date-time", () => {
    vi.stubGlobal("useI18n", () => ({ fallbackLocale: { value: "en-US" } }));
    const formatting = useFormatting();
    const date = new Date(1_700_000_000_000);

    expect(formatting.formatDateLocal(1_700_000_000)).toBe(date.toLocaleDateString("en-US"));
    expect(formatting.formatTimeLocal(1_700_000_000)).toBe(date.toLocaleTimeString("en-US"));
    expect(formatting.formatDateTimeLocal(1_700_000_000)).toBe(
      `${date.toLocaleDateString("en-US")} ${date.toLocaleTimeString("en-US")}`,
    );
  });

  it.each([
    ["formatDateLocal", "toLocaleDateString"],
    ["formatDateTimeLocal", "toLocaleDateString"],
    ["formatTimeLocal", "toLocaleTimeString"],
  ] as const)("falls back to the configured locale when %s locale formatting fails", (method, formatter) => {
    vi.stubGlobal("useI18n", () => ({ fallbackLocale: { value: "fr-FR" } }));
    vi.stubGlobal("process", { server: true });
    const formatting = useFormatting();
    vi.spyOn(Date.prototype, formatter).mockImplementationOnce(() => {
      throw new RangeError("unsupported locale");
    });
    vi.spyOn(console, "log").mockImplementation(() => {});

    const result = formatting[method](1_700_000_000);

    const date = new Date(1_700_000_000_000);
    const expected = method === "formatDateLocal"
      ? date.toLocaleDateString("fr-FR")
      : method === "formatTimeLocal"
        ? date.toLocaleTimeString("fr-FR")
        : `${date.toLocaleDateString("fr-FR")} ${date.toLocaleTimeString("fr-FR")}`;
    expect(result).toBe(expected);
  });
});