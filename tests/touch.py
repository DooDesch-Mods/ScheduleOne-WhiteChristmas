"""Dedicated-client regression gate for issue #54.

After a clean 1.4.3 dedicated join with winter/tree on, keep Unity's client log.
Repeat against the candidate with a disposable copy of the same save, matching
game/S1DS/API versions, at least twice with fresh clients. Keep the Unity log and
MelonLoader Latest.log from each candidate join separately. Manually verify the
tree's E prompt, a gift pickup, quest progress, authoritative save and reconnect;
this script tests the initialization regression, not those gameplay assertions.

python -I tests/touch.py --baseline-unity baseline.log \
  --candidate candidate1-unity.log candidate1-Latest.log \
  --candidate candidate2-unity.log candidate2-Latest.log

A baseline must reproduce the Awake exception, and each candidate must actually
initialize its client network and winter tree. A menu-only/empty log cannot pass.
"""
import argparse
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


def reached_tree(melon):
    return ("net: ready, client" in melon
            and any(re.search(r"(?:^|[, :])tree(?:[,; ]|$)", line)
                    for line in melon.splitlines() if "Winter begins:" in line)
            and "tree failed in start" not in melon)


class LogGateTests(unittest.TestCase):
    def test_detects_reported_error(self):
        stack = ("NullReferenceException: Object reference not set to an instance of an object.\n"
                 "  at ScheduleOne.Interaction.InteractableObject.Awake ()\n"
                 "  at UnityEngine.GameObject.AddComponent[T] ()\n")
        self.assertEqual(awake_errors(stack * 12), 12)

    def test_does_not_count_other_awakening(self):
        self.assertEqual(awake_errors("NullReferenceException: x\n"
                                     " at ScheduleOne.Player.Awake ()\n"), 0)

    def test_requires_client_network_and_tree(self):
        self.assertFalse(reached_tree("White Christmas loaded"))
        self.assertFalse(reached_tree("net: ready, host\nWinter begins: tree; options"))
        self.assertFalse(reached_tree("net: ready, client\nWinter begins: snow; options"))
        self.assertFalse(reached_tree("net: ready, client\nWinter begins: tree; options\n"
                                      "tree failed in start"))
        self.assertTrue(reached_tree("net: ready, client\nWinter begins: snow, tree; options"))


def read(path):
    return pathlib.Path(path).read_text(encoding="utf-8-sig", errors="replace")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--baseline-unity", required=True)
    parser.add_argument("--candidate", nargs=2, action="append", required=True,
                        metavar=("UNITY_LOG", "MELON_LOG"))
    args = parser.parse_args()
    baseline = awake_errors(read(args.baseline_unity))
    print("baseline Awake exceptions:", baseline)
    passed = baseline > 0 and len(args.candidate) >= 2
    for unity, melon in args.candidate:
        count = awake_errors(read(unity))
        reached = reached_tree(read(melon))
        ok = count == 0 and reached
        print("PASS" if ok else "FAIL", unity, "- Awake exceptions:",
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
