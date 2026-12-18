import { useSyncExternalStore } from "react";

// Below this width the page is laid out for a phone. Same query as the @media rule of App.css, so that
// the CSS and the components switch together.
export const NARROW_SCREEN = "(max-width: 767.98px)";

function subscribe(onChange: () => void) {
  const query = window.matchMedia(NARROW_SCREEN);
  query.addEventListener("change", onChange);
  return () => {
    query.removeEventListener("change", onChange);
  };
}

const isNarrow = () => window.matchMedia(NARROW_SCREEN).matches;

// Whether the screen is narrow now: follows a rotation or a resized window without a reload.
export function useNarrowScreen(): boolean {
  return useSyncExternalStore(subscribe, isNarrow);
}
