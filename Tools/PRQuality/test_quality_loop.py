import argparse
import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
from unity_driver_linux import parse_results
from quality_loop import Blocked, eligible, is_landscape_video, media_url, reviewed, run, unity_result

HEAD = "a" * 40
VERSION = "6000.6.6f1"

class GateTest(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.path = Path(self.temp.name).resolve()
        (self.path / "pass.mp4").write_bytes(b"mock playable video")
        self.result = {"capture_scope": "game-view", "normal_video": "pass.mp4", "head_sha": HEAD, "editor_version": VERSION, "mode": "editor-play-mode",
                       "executed": True, "scenarios": [{"name": "scene smoke test", "result": "pass"}], "issues": []}

    def check(self, **updates):
        return unity_result({**self.result, **updates}, HEAD, VERSION, self.path, lambda _: True)

    def failed(self, video):
        return {"scenarios": [{"name": "rotation", "result": "fail"}],
                "issues": [{"id": "UNITY-1", "title": "UI", "steps": "Rotate", "expected": "Fit",
                            "actual": "Error", "video": video}]}

    def test_happy_path_requires_actual_editor_run_claim(self):
        self.assertEqual(self.check(), ([], str(self.path / "pass.mp4"), "game-view"))
        for updates in ({"executed": False}, {"mode": "static"}, {"head_sha": "b"*40},
                        {"editor_version": "2022.3"}, {"scenarios": []}):
            with self.assertRaises(Blocked):
                self.check(**updates)

    def test_failure_cannot_be_passed_without_a_video(self):
        with self.assertRaises(Blocked):
            self.check(**self.failed("missing.mp4"))

    def test_failure_cannot_be_passed_with_empty_or_invalid_video(self):
        (self.path / "fake.mp4").touch()
        with self.assertRaises(Blocked):
            self.check(**self.failed("fake.mp4"))
        (self.path / "fake.mp4").write_bytes(b"not a movie")
        with self.assertRaises(Blocked):
            unity_result({**self.result, **self.failed("fake.mp4")}, HEAD, VERSION, self.path, lambda _: False)

    def test_capture_cannot_escape_round_directory(self):
        with self.assertRaises(Blocked):
            self.check(**self.failed("../another-run.mp4"))

    def test_failure_remains_open_even_with_valid_video(self):
        (self.path / "mock.mp4").write_bytes(b"test injected a successful video probe")
        self.assertEqual(self.check(**self.failed("mock.mp4"))[0][0]["id"], "UNITY-1")

    def test_result_requires_pass_or_failure_scenarios_with_consistent_issues(self):
        with self.assertRaises(Blocked):
            self.check(scenarios=[{"name": "rotation", "result": "fail"}])
        with self.assertRaises(Blocked):
            self.check(scenarios=[{"name": "rotation", "result": "skipped"}])

    def test_success_requires_safe_normal_video(self):
        for updates in ({"normal_video": None}, {"normal_video": "absent.mp4"},
                        {"normal_video": "../other.mp4"}, {"capture_scope": "desktop"}):
            with self.assertRaises(Blocked):
                self.check(**updates)

    def test_recording_geometry(self):
        valid = {"width": 1280, "height": 720, "sample_aspect_ratio": "1:1"}
        self.assertTrue(is_landscape_video({"streams": [valid], "format": {"duration": "3.4"}}))
        for stream in ({"width": 720, "height": 1280},
                       {"width": 1024, "height": 640},
                       {**valid, "side_data_list": [{"rotation": 90}]},
                       {**valid, "sample_aspect_ratio": "2:1"}):
            self.assertFalse(is_landscape_video({"streams": [stream], "format": {"duration": "3.4"}}))
        self.assertFalse(is_landscape_video({"streams": [valid], "format": {"duration": "0"}}))

    def test_review_must_be_explicitly_clear(self):
        self.assertEqual(reviewed({"findings": []}), [])
        with self.assertRaises(Blocked):
            reviewed({})
        with self.assertRaises(Blocked):
            reviewed({"findings": [{"title": "Unknown"}]})

    def test_video_destination_allowlist(self):
        p = "https://github.com/HALsenna/TOKAI2/actions/runs/125/artifacts/15"
        self.assertEqual(media_url(p), p)
        for bad in (p + "?token=secret", p.replace("TOKAI2", "OTHER"),
                    p.replace("github.com", "evil.example"), p + "#other"):
            with self.assertRaises(Blocked):
                media_url(bad)

    def test_repair_only_updates_the_eligible_work_branch(self):
        p = {"head":{"repo":{"full_name":"HALsenna/TOKAI2"}, "ref":"codex/mobile", "sha":HEAD},
             "base":{"ref":"plan-main"},"state":"open","user":{"login":"HALsenna"},"draft":False,"title":"Mobile UI"}
        self.assertEqual(eligible(p), ("codex/mobile", HEAD))
        for patch in ({"draft": True}, {"state":"closed"}, {"title":"[TEST][DO NOT MERGE]"},
                      {"head":{**p["head"],"ref":"codex/promote-pr-19"}},
                      {"head":{**p["head"],"repo":{"full_name":"other/TOKAI2"}}},
                      {"head":{**p["head"],"ref":"main"}}):
            with self.assertRaises(Blocked):
                eligible({**p, **patch})

    def test_unity_xml_turns_failed_assertion_into_a_video_issue(self):
        f = self.path / "playmode.xml"
        f.write_text('<test-run><test-case fullname="Game.Rotation" result="Failed"/>'
                     '<test-case fullname="Game.Start" result="Passed"/></test-run>')
        scenarios, issues = parse_results(f)
        self.assertEqual([x["result"] for x in scenarios], ["fail", "pass"])
        self.assertEqual(issues[0]["video"], "editor-game-view.mp4")
        self.assertIn("Game.Rotation", issues[0]["steps"])

    def test_unity_xml_no_tests_or_skipped_cannot_be_success(self):
        f = self.path / "playmode.xml"
        for xml in ('<test-run/>', '<test-run><test-case fullname="Game.Rotation" result="Skipped"/></test-run>'):
            f.write_text(xml)
            with self.assertRaises(ValueError):
                parse_results(f)

    def test_loop_repeats_review_and_unity_on_the_repaired_commit(self):
        work = self.path / "work"
        settings = work / "ProjectSettings"
        settings.mkdir(parents=True)
        (settings / "ProjectVersion.txt").write_text("m_EditorVersion: 6000.6.6f1")
        driver = self.path / "driver"
        driver.touch()
        evidence = self.path / "evidence"
        current, changed, reviewed_shas, unity_shas = [HEAD], [False], [], []
        base, fixed = "b"*40, "c"*40
        pr = {"head": {"repo": {"full_name": "HALsenna/TOKAI2"}, "ref": "codex/mobile", "sha": HEAD},
              "base": {"ref": "plan-main", "sha": base}, "state": "open", "draft": False,
              "title": "Mobile", "user": {"login": "HALsenna"}}

        def fake(argv, cwd, **opts):
            if argv[0] == "gh":
                if "comments?per_page=100" in argv[-1]:
                    return "[]"
                return json.dumps(pr)
            if argv[0] == "git":
                action = argv[3]
                if action == "rev-parse": return current[0]
                if action == "status": return " M Assets/Game.cs" if changed[0] else ""
                if action == "branch": return "codex/mobile"
                if action == "remote": return "https://github.com/HALsenna/TOKAI2.git"
                if action == "fetch" or action == "add": return ""
                if action == "merge-base": return base
                if action == "diff": return "Assets/Game.cs" if "--name-only" in argv else ""
                if action == "commit":
                    current[0], changed[0] = fixed, False
                    return ""
            if argv[0] == "codex":
                target = Path(argv[argv.index("--output-last-message") + 1])
                if "read-only" in argv:
                    reviewed_shas.append(current[0])
                    finding = {"title": "Rotation", "where": "Assets/Game.cs", "reason": "overflow", "test": "rotate"}
                    result = {"findings": [finding] if current[0] == HEAD else []}
                else:
                    changed[0] = True
                    result = {"summary": "Fix rotation"}
                target.write_text(json.dumps(result))
                return ""
            if argv[0] == str(driver):
                unity_shas.append(argv[2])
                (Path(argv[4]) / "pass.mp4").write_bytes(b"mock playable clip")
                d = {"capture_scope": "game-view", "normal_video": "pass.mp4",
                     "head_sha": argv[2], "editor_version": argv[3], "mode": "editor-play-mode",
                     "executed": True, "scenarios":[{"name":"Test","result":"pass"}], "issues":[]}
                (Path(argv[4]) / "unity.json").write_text(json.dumps(d))
                return ""
            if argv[0] == "ffprobe":
                return json.dumps({"streams": [{"width": 1280, "height": 720}], "format": {"duration": "3"}})
            raise AssertionError(argv)

        args = argparse.Namespace(pr=6, worktree=str(work), evidence=str(evidence), unity_driver=str(driver),
                                  video_publisher=None, publish=False, publish_normal_video=False,
                                  verify_only=False, max_fixes=3)
        with patch("quality_loop.invoke", side_effect=fake):
            run(args)
        self.assertEqual(reviewed_shas, [HEAD, fixed])
        self.assertEqual(unity_shas, [HEAD, fixed])
        rows = [json.loads(line) for line in (evidence / "history.jsonl").read_text().splitlines()]
        self.assertEqual([r["event"] for r in rows], ["review","unity","fix","review","unity","ready"])
        self.assertEqual(rows[-1]["head"], fixed)
        self.assertTrue(Path(rows[-1]["normal_video"]).is_file())
        self.assertFalse(rows[-1]["normal_video_published"])

if __name__ == "__main__":
    unittest.main()
