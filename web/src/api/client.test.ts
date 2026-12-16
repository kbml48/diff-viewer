import { afterEach, describe, expect, it, vi } from "vitest";
import { fetchCommits } from "./client.ts";

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("fetchCommits", () => {
  it("reads the commits of /api/commits", async () => {
    const fetch = vi.fn().mockResolvedValue(Response.json([]));
    vi.stubGlobal("fetch", fetch);

    await expect(fetchCommits()).resolves.toEqual([]);
    expect(fetch).toHaveBeenCalledExactlyOnceWith("/api/commits");
  });

  it("fails when the server answers an error", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue(new Response(null, { status: 500 })),
    );

    await expect(fetchCommits()).rejects.toThrow(
      "GET /api/commits answered 500",
    );
  });
});
