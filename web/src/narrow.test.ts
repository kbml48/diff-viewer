import { readFileSync } from "node:fs";
import { join } from "node:path";
import { renderHook } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { NARROW_SCREEN, useNarrowScreen } from "./narrow.ts";
import { setNarrowScreen } from "./test-setup.ts";

afterEach(() => {
  vi.restoreAllMocks();
});

describe("useNarrowScreen", () => {
  it("uses the breakpoint of App.css", () => {
    // jsdom applies no CSS, so the test reads the rule itself.
    const css = readFileSync(join(import.meta.dirname, "App.css"), "utf8");
    expect(css).toContain(`@media ${NARROW_SCREEN} {`);
  });

  it("follows the width of the screen", () => {
    const matchMedia = vi.spyOn(window, "matchMedia");
    const { result } = renderHook(() => useNarrowScreen());
    expect(matchMedia).toHaveBeenCalledWith(NARROW_SCREEN);
    expect(result.current).toBe(false);

    setNarrowScreen(true);
    expect(result.current).toBe(true);
    setNarrowScreen(false);
    expect(result.current).toBe(false);
  });
});
