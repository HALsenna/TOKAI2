#!/usr/bin/env python3
"""Trusted Linux Unity Play Mode driver: displays only the Editor on a private virtual display."""
import datetime as dt
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import time
import xml.etree.ElementTree as ET

def parse_results(path):
    case_list = list(ET.parse(path).getroot().iter("test-case"))
    if not case_list:
        raise ValueError("No Unity Play Mode tests ran")
    scenarios, issues = [], []
    for case in case_list:
        name = case.get("fullname") or case.get("name")
        result = case.get("result")
        if not name or result not in {"Passed", "Failed"}:
            raise ValueError("Do not treat skipped, inconclusive or unnamed tests as an Editor pass")
        scenarios.append({"name": name, "result": "pass" if result == "Passed" else "fail"})
        if result == "Failed":
            code = "UNITY-" + hashlib.sha256(name.encode()).hexdigest()[:10].upper()
            issues.append({"id": code, "title": name,
                           "steps": f"Open Unity Play Mode Test Runner and run {name}",
                           "expected": "The Play Mode assertion passes",
                           "actual": "Unity Test Runner reported a failure. See the attached Editor recording.",
                           "video": "editor-game-view.mp4"})
    return scenarios, issues

def end(p, recorder=False):
    if p is None or p.poll() is not None:
        return
    if recorder:
        try:
            p.communicate(input=b"q\n", timeout=8)
            return
        except (OSError, subprocess.TimeoutExpired):
            pass
    p.terminate()
    try:
        p.wait(8)
    except subprocess.TimeoutExpired:
        p.kill()
        p.wait()

def run(work, sha, version, out):
    unity = Path(os.environ["TOKAI_UNITY_EDITOR"]).resolve(strict=True)
    for cmd in ("Xvfb", "ffmpeg", "xdpyinfo", "openbox"):
        if not shutil.which(cmd):
            raise ValueError(f"Missing required command: {cmd}")
    if subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=work, text=True).strip() != sha:
        raise ValueError("Unity worktree HEAD does not match the requested commit")
    # Run on a dedicated Linux account/VM. In particular, don't source a session's display or API tokens.
    env = {k: v for k, v in os.environ.items()
           if k in {"HOME", "PATH", "LANG", "LC_ALL", "USER", "LOGNAME", "TMPDIR", "XDG_RUNTIME_DIR", "TZ"}}
    env["TZ"] = "UTC"
    xml = out / "playmode.xml"
    log = out / "unity-editor.log"
    movie = out / "editor-game-view.mp4"
    server = window_manager = editor = recorder = None
    try:
        with tempfile.TemporaryFile() as endpoint:
            server = subprocess.Popen(["Xvfb", "-displayfd", str(endpoint.fileno()), "-screen", "0",
                                       "1280x720x24", "-nolisten", "tcp", "-noreset"],
                                      pass_fds=(endpoint.fileno(),), env=env)
            for _ in range(100):
                endpoint.seek(0)
                ident = endpoint.read().decode().strip()
                if ident.isdigit() and server.poll() is None:
                    break
                time.sleep(0.1)
            else:
                raise RuntimeError("Private X display did not start")
        env["DISPLAY"] = ":" + ident
        subprocess.run(["xdpyinfo"], env=env, check=True, stdout=subprocess.DEVNULL, timeout=10)
        window_manager = subprocess.Popen(["openbox"], env=env, stdout=subprocess.DEVNULL,
                                          stderr=subprocess.DEVNULL)
        with (out / "recording.log").open("wb") as record_log:
            recorder = subprocess.Popen(["ffmpeg", "-hide_banner", "-nostats", "-loglevel", "warning",
                                         "-f", "x11grab", "-framerate", "12", "-video_size", "1280x720",
                                         "-i", env["DISPLAY"] + ".0", "-an", "-c:v", "libx264",
                                         "-preset", "veryfast", "-pix_fmt", "yuv420p", "-crf", "27",
                                         "-movflags", "+faststart", str(movie)], stdin=subprocess.PIPE,
                                        stdout=record_log, stderr=subprocess.STDOUT, env=env)
            # Graphical Editor mode, not -nographics or a standalone player.
            started = dt.datetime.now(dt.timezone.utc).isoformat()
            editor = subprocess.Popen([str(unity), "-projectPath", str(work), "-runTests",
                                       "-testPlatform", "PlayMode", "-testResults", str(xml),
                                       "-logFile", str(log)], env=env, cwd=work, stdin=subprocess.DEVNULL,
                                      stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            deadline = time.monotonic() + 1800
            while time.monotonic() < deadline:
                if recorder.poll() is not None:
                    raise RuntimeError("Recording exited before Unity produced evidence")
                try:
                    ET.parse(xml)
                except (OSError, ET.ParseError):
                    if editor.poll() is not None:
                        raise RuntimeError("Unity exited before writing test results; inspect unity-editor.log")
                    time.sleep(1)
                else:
                    break
            else:
                raise RuntimeError("Unity Play Mode timed out; inspect unity-editor.log")
            end(recorder, True)
            end(editor)
        scenarios, issues = parse_results(xml)
        content = log.read_text(encoding="utf-8", errors="replace")
        if not re.search(r"Initialize engine version:\s*" + re.escape(version) + r"(?:\s|$)", content):
            raise RuntimeError("The actual launched Editor version could not be verified in the log")
        if not movie.is_file() or movie.stat().st_size < 4096:
            raise RuntimeError("Unity ran, but a usable Editor recording was not produced")
        (out / "unity.json").write_text(json.dumps({"head_sha": sha, "editor_version": version, "started": started,
             "mode": "editor-play-mode", "executed": True, "scenarios": scenarios, "issues": issues,
             "capture_scope": "isolated-unity-editor",
             "normal_video": movie.name if any(s["result"] == "pass" for s in scenarios) else None},
             indent=2), encoding="utf-8")
    finally:
        end(recorder, True)
        end(editor)
        end(window_manager)
        end(server)

if __name__ == "__main__":
    try:
        if len(sys.argv) != 5:
            raise ValueError("usage: unity_driver_linux.py WORKTREE SHA EDITOR_VERSION ROUND_DIR")
        run(Path(sys.argv[1]), sys.argv[2], sys.argv[3], Path(sys.argv[4]))
    except (ValueError, RuntimeError, OSError, KeyError, subprocess.SubprocessError) as exc:
        print(str(exc), file=sys.stderr)
        sys.exit(2)
