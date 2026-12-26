import { afterEach, describe, expect, it, vi } from "vitest";
import { useLocalization } from "../app/composables/Localization";

describe("useLocalization", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("uses the first non-quality accept-language value without checking availability", () => {
    vi.stubGlobal("useRequestHeaders", () => ({
      "accept-language": "q=0.8,fr-CA,fr;q=0.9",
    }));
    vi.stubGlobal("useI18n", () => ({
      availableLocales: ["en"],
      fallbackLocale: { value: "en" },
    }));

    expect(useLocalization().getClientLocaleIgnoreCheck()).toBe("fr-CA");
  });

  it("uses English when the accept-language header is wildcard", () => {
    vi.stubGlobal("useRequestHeaders", () => ({ "accept-language": "*" }));
    vi.stubGlobal("useI18n", () => ({
      availableLocales: ["en"],
      fallbackLocale: { value: "en" },
    }));

    expect(useLocalization().getClientLocaleIgnoreCheck()).toBe("en-US");
  });

  it("selects an available language after checking the preferred region", () => {
    vi.stubGlobal("useRequestHeaders", () => ({
      "accept-language": "fr-CA,fr;q=0.9,en;q=0.8",
    }));
    vi.stubGlobal("useI18n", () => ({
      availableLocales: ["fr"],
      fallbackLocale: { value: "en" },
    }));

    expect(useLocalization().getClientLocale()).toBe("fr");
  });

  it("uses the configured fallback when no requested language is available", () => {
    vi.stubGlobal("useRequestHeaders", () => ({
      "accept-language": "de-DE,de;q=0.9",
    }));
    vi.stubGlobal("useI18n", () => ({
      availableLocales: ["ru"],
      fallbackLocale: { value: "ru" },
    }));

    expect(useLocalization().getClientLocale()).toBe("ru");
  });
});