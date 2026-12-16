import type { Commit, Summary } from "./types.ts";

// The server answers same-origin: the page and the API come from the same diffview process.
async function getJson<T>(path: string): Promise<T> {
  const response = await fetch(path);
  if (!response.ok) {
    throw new Error(`GET ${path} answered ${String(response.status)}`);
  }
  return (await response.json()) as T;
}

export const fetchSummary = () => getJson<Summary>("/api/summary");
export const fetchCommits = () => getJson<Commit[]>("/api/commits");
