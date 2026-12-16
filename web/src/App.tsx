import { useEffect, useState } from "react";
import { fetchSummary } from "./api/client.ts";
import type { Summary } from "./api/types.ts";
import { Review } from "./Review.tsx";
import "./App.css";

type Load =
  | { state: "loading" }
  | { state: "loaded"; summary: Summary }
  | { state: "failed"; message: string };

export function App() {
  const [load, setLoad] = useState<Load>({ state: "loading" });

  useEffect(() => {
    fetchSummary().then(
      (summary) => {
        setLoad({ state: "loaded", summary });
      },
      (error: unknown) => {
        setLoad({ state: "failed", message: String(error) });
      },
    );
  }, []);

  if (load.state === "loaded") {
    return <Review summary={load.summary} />;
  }
  return (
    <main className="content">
      <h1>diffview</h1>
      {load.state === "loading" ? (
        <p>Loading the review…</p>
      ) : (
        <p role="alert">
          Cannot load the review ({load.message}). Check that the diffview
          command is still running, then reload the page.
        </p>
      )}
    </main>
  );
}
