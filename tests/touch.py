r"""Dedicated-client regression gate for issue #54.

On 0.4.9f5 with MelonLoader 0.7.5 and S1API 3.3.0, keep both client logs from
a clean 1.4.3 dedicated join with winter/tree on.
Repeat against the candidate with a disposable copy of the same save, matching
game/S1DS/API versions, at least twice with fresh clients. Keep the Unity log and
MelonLoader Latest.log from each candidate join separately. Manually verify the
tree's E prompt, a gift pickup, quest progress, authoritative save and reconnect;
this script tests the initialization regression, not those gameplay assertions.

python -I tests/touch.py --baseline-unity baseline.log --baseline-melon baseline-Latest.log \
  --candidate-version 1.4.4 \
  --candidate candidate1-unity.log candidate1-Latest.log \
  --candidate candidate2-unity.log candidate2-Latest.log

A baseline must reproduce the Awake exception, and each candidate must actually
initialize its client network and winter tree. A menu-only/empty log cannot pass.
"""
import argparse
import hashlib
import pathlib
import re
import sys
import unittest


def awake_errors(log):
    # The Unity stack has NullReferenceException followed by the qualified Awake
    # frame; separate exceptions may be preceded by timestamps or other frames.
    return len(re.findall(r"^.*NullReferenceException[^\n]*\n(?:[^\n]*\n){0,5}?"
                          r"[^\n]*InteractableObject\.Awake\s*\(",
                          log, re.MULTILINE))


def client_winter(melon):
    events = re.findall(r"\[White[ _]Christmas\]\s*([^\n]+)", melon)
    starts = [line for line in events if line.startswith("Winter begins: ")]
    return (events.count("net: ready, client") == 1 and "net: ready, host" not in events
            and len(starts) == 1 and "tree" in starts[0].split(": ", 1)[1].split(";")[0].split(", "))


def reached_tree(melon):
    if any(error in melon for error in ("tree: giving up", "tree failed in ", "tree: interaction disabled")):
        return False
    return (client_winter(melon)
            and re.search(r"\[White[ _]Christmas\] tree: stands, built from \S",
                          melon.partition("Winter begins: ")[2]) is not None)


def check_join(unity, melon, seen, version, *, baseline=False):
    # Reject renamed copies. Pairing each Unity log with its own client run is manual.
    fingerprints = {hashlib.sha256(log.encode()).digest() for log in (unity, melon)}
    fresh = len(fingerprints) == 2 and not seen.intersection(fingerprints)
    seen.update(fingerprints)
    started = (re.findall(r"Game Version:[ \t]*(\S+)", melon) == ["0.4.9f5"]
               and unity.count("Initialize engine version:") == 1
               and re.findall(r"MelonLoader v(\S+)", melon) == ["0.7.5"]
               and re.findall(r"S1API \(Forked by Bars\) v(\S+)", melon) == ["3.3.0"]
               and re.findall(r"White Christmas v(\S+)", melon) == [version])
    count = awake_errors(unity) + awake_errors(melon)
    reached = client_winter(melon) if baseline else reached_tree(melon)
    ok = fresh and started and reached and (count > 0 if baseline else count == 0)
    return ok, fresh, started, count, reached


class LogGateTests(unittest.TestCase):
    def test_detects_reported_error(self):
        stack = ("NullReferenceException: Object reference not set to an instance of an object.\n"
                 "  at ScheduleOne.Interaction.InteractableObject.Awake ()\n"
                 "  at UnityEngine.GameObject.AddComponent[T] ()\n")
        self.assertEqual(awake_errors(stack * 12), 12)

    def test_does_not_count_other_awakening(self):
        self.assertEqual(awake_errors("NullReferenceException: x\n"
                                     " at ScheduleOne.Player.Awake ()\n"), 0)

    unity = "Initialize engine version: 6000.0.58f2 (build)\nLoaded scene Main\n"
    melon = ("[11:01:05.003] MelonLoader v0.7.5 Open-Beta\n"
             "[11:01:05.004] Game Version: 0.4.9f5\n"
             "[11:01:05.005] S1API (Forked by Bars) v3.3.0\n"
             "[11:01:05.006] White Christmas v1.4.4\n"
             "[11:01:37.201] [White_Christmas] net: ready, client\n"
             "[11:01:37.221] [White Christmas] Winter begins: net, snow, tree, hands; winter=Auto\n"
             "[11:01:38.402] [White Christmas] tree: stands, built from Pine; "
             "240 bulbs, 47 baubles, 6 fountain renderers hidden\n")

    def test_requires_client_network_and_built_tree(self):
        for log in ("White Christmas loaded", self.melon.replace("client", "host"),
                    self.melon + "tree: interaction disabled",
                    self.melon.replace(", tree,", ","), self.melon.split("tree: stands")[0],
                    self.melon + "tree failed in start", self.melon + "tree failed in tick",
                    self.melon + "tree: giving up, there is no tree until the next load"):
            with self.subTest(log=log):
                self.assertFalse(reached_tree(log))
        self.assertTrue(reached_tree(self.melon))

    def test_rejects_missing_version_and_awake_failure(self):
        for field in ("0.4.9f5", "Game Version:", "0.7.5", "3.3.0", "1.4.4", "White_Christmas"):
            self.assertFalse(check_join(self.unity, self.melon.replace(field, "unknown"), set(), "1.4.4")[0])
        failure = "NullReferenceException: x\n at ScheduleOne.Interaction.InteractableObject.Awake ()\n"
        self.assertFalse(check_join(self.unity + failure, self.melon, set(), "1.4.4")[0])
        self.assertFalse(check_join(self.unity, self.melon + failure, set(), "1.4.4")[0])
        old = self.melon.replace("1.4.4", "1.4.3")
        self.assertFalse(check_join(self.unity, old, set(), "1.4.3", baseline=True)[0])
        self.assertTrue(check_join(self.unity + failure, old, set(), "1.4.3", baseline=True)[0])

    def test_requires_two_fresh_launches(self):
        second = self.melon.replace("11:", "12:")
        other = self.unity + "Unloading scene Main\n"
        for unity, melon in (("", second), ("  \n", second), (self.unity, second),
                             (other, self.melon), (other * 2, second), (other, second * 2)):
            with self.subTest(unity=unity, melon=melon):
                seen = set()
                self.assertTrue(check_join(self.unity, self.melon, seen, "1.4.4")[0])
                self.assertFalse(check_join(unity, melon, seen, "1.4.4")[0])
        seen = set()
        self.assertTrue(check_join(self.unity, self.melon, seen, "1.4.4")[0])
        self.assertTrue(check_join(other, second, seen, "1.4.4")[0])


def read(path):
    return pathlib.Path(path).read_text(encoding="utf-8-sig", errors="replace")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--baseline-unity", required=True)
    parser.add_argument("--baseline-melon", required=True)
    parser.add_argument("--candidate-version", required=True)
    parser.add_argument("--candidate", nargs=2, action="append", required=True,
                        metavar=("UNITY_LOG", "MELON_LOG"))
    args = parser.parse_args()
    seen = set()
    baseline, _, started, count, winter = check_join(
        read(args.baseline_unity), read(args.baseline_melon), seen, "1.4.3", baseline=True)
    print("baseline version and launch:", started, "- client winter:", winter, "- Awake traces:", count)
    passed = baseline and args.candidate_version != "1.4.3" and len(args.candidate) >= 2
    for unity, melon in args.candidate:
        ok, fresh, started, count, reached = check_join(read(unity), read(melon), seen, args.candidate_version)
        print("PASS" if ok else "FAIL", unity, "- distinct logs:", fresh,
              "- version and launch:", started, "- Awake traces:",
              count, "- client winter tree initialized:", reached)
        passed = passed and ok
    if not passed:
        print("Need a failing baseline and at least two valid, clean candidate joins.")
    return 0 if passed else 1


if __name__ == "__main__":
    if sys.argv[1:] == ["--self-test"]:
        unittest.main(argv=[sys.argv[0]])
    else:
        sys.exit(main())
