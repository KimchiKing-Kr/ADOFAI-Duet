#!/usr/bin/env node
// Delivery check for a pull request (harness v2 spec §4.4, §5). One file, no dependencies, so a work repo can carry a
// copy as .github/harness-check.mjs for its CI.
// It runs the check the repo declares in its root CLAUDE.md (a line "Check: `<command>`", or "Delivery: no-check").
// The done record (.claude/done.md), its lint and the Stop hook that ran this at a turn's end were removed on 2026-11-10
// (decision 2026-11-10-done-record-removed): a pull request's description holds what was checked.
// Usage: node pr-check.mjs [repo dir]   (exit 0 pass, 1 fail)
import fs from "node:fs";
import path from "node:path";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

// The repo's declared check: { cmd } or { noCheck: true } or null when CLAUDE.md declares nothing.
export function declaredCheck(repo) {
  let text = "";
  try { text = fs.readFileSync(path.join(repo, "CLAUDE.md"), "utf8"); } catch { return null; }
  // An example inside a code fence is not the declaration, also in a fence left open to the end of the file.
  text = text.replace(/^\s*(```|~~~)[\s\S]*?^\s*\1.*$/gm, "").replace(/^\s*(```|~~~)[\s\S]*$/m, "");
  const noCheck = /^\s*[-*]?\s*Delivery:\s*no-check\b/im.test(text);
  const m = text.match(/^\s*[-*]?\s*Check:\s*`([^`]+)`/im);
  // Both lines: a first session added the Check but left the template's no-check line, and CI would run nothing.
  if (noCheck && m) return { conflict: true };
  if (noCheck) return { noCheck: true };
  return m ? { cmd: m[1].trim() } : null;
}

// Runs the declared check. Returns { ok, report } (report: text for a person or a model).
// fullOutput: a failed check reports its whole output, not the last 3000 characters (CI, where the log has room: a
// parallel `node --test` prints a failing file's own lines early, so the tail had only "test failed", claude-env #214).
export function checkRepo(repo, { timeoutMs = 240000, fullOutput = false } = {}) {
  const out = [];
  let ok = true;
  const decl = declaredCheck(repo);
  if (!decl) { ok = false; out.push('CLAUDE.md declares no check: add a line "Check: `<command>`" (or "Delivery: no-check").'); }
  else if (decl.conflict) { ok = false; out.push('CLAUDE.md has both a "Check:" line and "Delivery: no-check": delete the one that is wrong.'); }
  else if (decl.cmd) {
    const r = spawnSync(decl.cmd, { cwd: repo, shell: true, encoding: "utf8", timeout: timeoutMs, maxBuffer: 64 * 1024 * 1024 });
    const all = `${r.stdout || ""}${r.stderr || ""}`.trimEnd(), tail = fullOutput ? all : all.slice(-3000);
    if (r.status !== 0) { ok = false; out.push(`Check failed (${r.error?.code === "ETIMEDOUT" ? "timed out" : `exit ${r.status}`}): ${decl.cmd}\n${tail}`); }
    else out.push(`Check passed: ${decl.cmd}`);
  } else out.push("Delivery: no-check (declared in CLAUDE.md).");
  return { ok, report: out.join("\n") };
}

// Real paths: through a junction or symlink argv[1] differs from import.meta.url (see hooks/guard.mjs).
const isMain = () => { try { return fs.realpathSync(process.argv[1]) === fs.realpathSync(fileURLToPath(import.meta.url)); } catch { return false; } };
if (process.argv[1] && isMain()) {
  const a = process.argv.slice(2);
  const bi = a.indexOf("--base");
  if (bi >= 0) a.splice(bi, 2);   // accepted and ignored: only the removed record lint compared against a base
  const { ok, report } = checkRepo(path.resolve(a[0] || "."), { fullOutput: process.env.CI === "true" });
  console.log(report);
  process.exit(ok ? 0 : 1);
}
