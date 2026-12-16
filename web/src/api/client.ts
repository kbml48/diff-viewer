import type { Commit, FileDiff, Summary } from "./types.ts";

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
// The path is repository content: encoded so that "&", "#" or "?" in it stay part of the value.
export const fetchDiff = (path: string) =>
  getJson<FileDiff>(`/api/diff?path=${encodeURIComponent(path)}`);
