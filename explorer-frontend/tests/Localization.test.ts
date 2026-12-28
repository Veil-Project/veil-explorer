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

  describe("locale translations", () => {
    afterEach(() => vi.unstubAllGlobals());

    it("matches the English keys and interpolation placeholders in each new language", async () => {
      vi.stubGlobal("defineI18nLocale", (loader: unknown) => loader);
      const [en, es, fr, de, pt, zh, ja] = await Promise.all([
        import("../i18n/localization/en"),
        import("../i18n/localization/es"),
        import("../i18n/localization/fr"),
        import("../i18n/localization/de"),
        import("../i18n/localization/pt"),
        import("../i18n/localization/zh"),
        import("../i18n/localization/ja"),
      ]);

      const flatten = (value: object, prefix = ""): Record<string, string> =>
        Object.fromEntries(Object.entries(value).flatMap(([key, item]) => {
          const path = prefix ? `${prefix}.${key}` : key;
          return typeof item === "string" ? [[path, item]] : Object.entries(flatten(item, path));
        }));

      const reference = flatten(await en.default("en"));
      for (const locale of [es, fr, de, pt, zh, ja]) {
        const translations = flatten(await locale.default("en"));
        expect(Object.keys(translations).sort()).toEqual(Object.keys(reference).sort());
        for (const [key, text] of Object.entries(reference)) {
          expect(translations[key]).toBeTruthy();
          expect(translations[key]!.match(/\{[^}]+\}/g)?.sort() ?? [])
            .toEqual(text.match(/\{[^}]+\}/g)?.sort() ?? []);
        }
      }
    });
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