import type { Commit, CommitFile, Trailer } from "./api/types.ts";

// Messages, trailers and paths are repository content: rendered as text, never as HTML.

// 7 characters, like the short shas of the findings (ShortShaLength in src/Diffview/Analyses/).
const shortSha = (sha: string) => sha.slice(0, 7);

// Git trailer keys are case-insensitive: `risk:` is the contract's `Risk:` trailer too.
const isRisk = (trailer: Trailer) => trailer.key.toLowerCase() === "risk";

function FileButton({
  file,
  onOpenFile,
}: {
  file: CommitFile;
  onOpenFile: (path: string) => void;
}) {
  return (
    <button
      type="button"
      className="commit-file"
      onClick={() => {
        onOpenFile(file.path);
      }}
    >
      {/* The spaces keep the accessible name readable: "a.ts +1 −0", not "a.ts+1−0" */}
      <code>{file.path}</code> <span className="added">+{file.additions}</span>{" "}
      <span className="deleted">−{file.deletions}</span>
    </button>
  );
}

// Content of the Commits tab: the commits of the branch in the order of the API (oldest first). A file
// opens in the Diff tab through `onOpenFile`, given by the page that owns the tabs.
export function CommitList({
  commits,
  onOpenFile,
}: {
  commits: Commit[];
  onOpenFile: (path: string) => void;
}) {
  if (commits.length === 0) return <p>No commits on this branch.</p>;
  return (
    <ol className="commits" aria-label="Commits">
      {commits.map((commit) => (
        <li key={commit.sha} className="commit">
          <h3>
            <code>{shortSha(commit.sha)}</code> {commit.title}
          </h3>
          {commit.body && <p className="commit-body">{commit.body}</p>}
          {commit.trailers.length > 0 && (
            <dl className="trailers">
              {commit.trailers.map((trailer, index) => (
                <div
                  key={index}
                  className={
                    isRisk(trailer) ? "trailer trailer--risk" : "trailer"
                  }
                >
                  <dt>{trailer.key}</dt>
                  <dd>{trailer.value}</dd>
                </div>
              ))}
            </dl>
          )}
          {commit.files.length > 0 && (
            <ul className="commit-files" aria-label="Files changed">
              {commit.files.map((file) => (
                <li key={file.path}>
                  <FileButton file={file} onOpenFile={onOpenFile} />
                </li>
              ))}
            </ul>
          )}
        </li>
      ))}
    </ol>
  );
}

// Beside a file: the commits of the branch that touch it, oldest first.
export function FileCommits({
  commits,
  path,
}: {
  commits: Commit[];
  path: string;
}) {
  const touching = commits.filter((commit) =>
    commit.files.some((file) => file.path === path),
  );
  return (
    <section aria-label={`Commits touching ${path}`}>
      <h3>Commits touching this file</h3>
      {touching.length === 0 ? (
        <p>No commit of the branch touches this file.</p>
      ) : (
        <ul className="file-commits">
          {touching.map((commit) => (
            <li key={commit.sha}>
              <code>{shortSha(commit.sha)}</code> {commit.title}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}
