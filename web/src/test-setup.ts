// Adds the DOM matchers (toBeInTheDocument…) to Vitest's expect
import "@testing-library/jest-dom/vitest";
import { act, cleanup } from "@testing-library/react";
import { afterEach } from "vitest";

// Vitest globals are off, so Testing Library cannot register its automatic cleanup
afterEach(cleanup);

// jsdom has no matchMedia. This one answers every query with the simulated screen width: wide by
// default, so that the tests keep the layout above 768 px unless they ask for a narrow screen.
let narrow = false;
const listeners = new Set<() => void>();
window.matchMedia = (query: string) =>
  ({
    media: query,
    get matches() {
      return narrow;
    },
    addEventListener: (_type: string, listener: () => void) => {
      listeners.add(listener);
    },
    removeEventListener: (_type: string, listener: () => void) => {
      listeners.delete(listener);
    },
  }) as unknown as MediaQueryList;

// Simulates a rotation or a resized window: the media queries change and notify their listeners.
export function setNarrowScreen(value: boolean) {
  narrow = value;
  act(() => {
    for (const listener of listeners) listener();
  });
}

afterEach(() => {
  narrow = false;
  listeners.clear();
});
