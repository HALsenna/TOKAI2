#!/usr/bin/env python3
"""Run the TOKAI2 PR queue once. Intended for a timer on an isolated, licensed Linux worker."""
import argparse
from datetime import datetime, timezone
import fcntl
import json
from pathlib import Path
import subprocess
import sys
import tempfile
from quality_loop import Blocked, REPO, eligible, invoke

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--state", type=Path, required=True)
    p.add_argument("--unity-driver", type=Path, required=True)
    p.add_argument("--video-publisher", type=Path)
    p.add_argument("--publish", action="store_true")
    p.add_argument("--publish-normal-video", action="store_true",
                   help="also publish a checked Game View clip (requires --publish and explicit approval)")
    p.add_argument("--limit", type=int, choices=range(1, 11), default=2)
    a = p.parse_args()
    if a.publish_normal_video and not a.publish:
        p.error("--publish-normal-video requires --publish")
    if a.publish and not a.video_publisher:
        p.error("--publish requires --video-publisher")
    root = a.state.resolve()
    root.mkdir(parents=True, exist_ok=True)
    with (root / "queue.lock").open("w") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            print("Another queue run is active")
            return 0
        return process(a, root)

def process(a, root):
    results = json.loads(invoke(["gh", "api", "--paginate", "--slurp",
                                 f"repos/{REPO}/pulls?state=open&per_page=100"], root))
    chosen = []
    for pr in sorted((x for pg in results for x in pg), key=lambda p: p["number"]):
        n = pr["number"]
        try:
            branch, head = eligible(pr, verify_only=True)
        except Blocked as ex:
            print(f"#{n}: {ex}")
            continue
        state = root / "prs" / str(n) / head
        if (state / "result.json").exists():
            continue  # Keep blocked runs for triage; remove only this result file to retry.
        chosen.append((n, branch, head, state))
    stopped = False
    for n, branch, head, state in chosen[:a.limit]:
        state.mkdir(parents=True, exist_ok=True)
        when = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
        run = state / when
        run.mkdir()
        evidence = run / "evidence"
        with tempfile.TemporaryDirectory(prefix=f"tokai2-pr-{n}-") as tmp:
            work = Path(tmp) / "project"
            try:
                invoke(["git", "clone", "--no-tags", "--single-branch", "--branch", branch,
                        "--", f"https://github.com/{REPO}.git", str(work)], Path(tmp), timeout=600)
                invoke(["git", "lfs", "pull", "origin"], work, timeout=600)
                cmd = [sys.executable, str(Path(__file__).resolve().with_name("quality_loop.py")), "--pr",
                       str(n), "--worktree", str(work), "--evidence", str(evidence),
                       "--unity-driver", str(a.unity_driver.resolve(strict=True))]
                if branch.startswith("codex/promote-pr-"):
                    cmd += ["--verify-only"]
                if a.publish:
                    cmd += ["--publish", "--video-publisher", str(a.video_publisher.resolve(strict=True))]
                if a.publish_normal_video:
                    cmd += ["--publish-normal-video"]
                with (run / "worker.log").open("w", encoding="utf-8") as log:
                    status = subprocess.run(cmd, cwd=root, stdout=log, stderr=subprocess.STDOUT).returncode
                # Preserve proposed changes even when Codex cannot reach a clean result or publishing is disabled.
                if invoke(["git", "rev-parse", "HEAD"], work) != head:
                    patch = invoke(["git", "format-patch", "--stdout", f"{head}..HEAD"], work, strip=False)
                    (run / "proposed-changes.patch").write_text(patch + "\n", encoding="utf-8")
                pending = invoke(["git", "diff", "HEAD", "--binary"], work, strip=False)
                if pending:
                    (run / "uncommitted.patch").write_text(pending + "\n", encoding="utf-8")
            except (Blocked, OSError, ValueError, subprocess.TimeoutExpired) as ex:
                status = 2
                with (run / "worker.log").open("a", encoding="utf-8") as log:
                    print(f"BLOCKED: {ex}", file=log)
        outcome = {"run": when, "head": head, "exit": status, "publish_requested": a.publish}
        temp = state / "result.tmp"
        temp.write_text(json.dumps(outcome, indent=2) + "\n", encoding="utf-8")
        temp.replace(state / "result.json")
        print(f"#{n} {head[:12]}: {'READY' if not status else 'BLOCKED'}; {run}")
        stopped = stopped or status != 0
    return 2 if stopped else 0

if __name__ == "__main__":
    try:
        sys.exit(main())
    except (Blocked, OSError, ValueError, subprocess.TimeoutExpired) as exc:
        print(f"BLOCKED: {exc}", file=sys.stderr)
        sys.exit(2)
