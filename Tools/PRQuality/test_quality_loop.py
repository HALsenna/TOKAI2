import tempfile
import unittest
from pathlib import Path
from unity_driver_linux import parse_results
from quality_loop import Blocked, eligible, media_url, reviewed, unity_result

HEAD = "a" * 40
VERSION = "6000.6.6f1"

class GateTest(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.path = Path(self.temp.name).resolve()
        self.result = {"head_sha": HEAD, "editor_version": VERSION, "mode": "editor-play-mode",
                       "executed": True, "scenarios": [{"name": "scene smoke test", "result": "pass"}], "issues": []}

    def check(self, **updates):
        return unity_result({**self.result, **updates}, HEAD, VERSION, self.path, lambda _: True)

    def failed(self, video):
        return {"scenarios": [{"name": "rotation", "result": "fail"}],
                "issues": [{"id": "UNITY-1", "title": "UI", "steps": "Rotate", "expected": "Fit",
                            "actual": "Error", "video": video}]}

    def test_happy_path_requires_actual_editor_run_claim(self):
        self.assertEqual(self.check(), [])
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
        self.assertEqual(self.check(**self.failed("mock.mp4"))[0]["id"], "UNITY-1")

    def test_result_requires_pass_or_failure_scenarios_with_consistent_issues(self):
        with self.assertRaises(Blocked):
            self.check(scenarios=[{"name": "rotation", "result": "fail"}])
        with self.assertRaises(Blocked):
            self.check(scenarios=[{"name": "rotation", "result": "skipped"}])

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

if __name__ == "__main__":
    unittest.main()
