"""The mod's items reach the inventory and work: a snowball is scooped and thrown, Santa's bell is rung, a yellow ball
is thrown, fireworks and a letter lie in the bar. Needs a Debug build and a loaded save in winter."""
import time

SQUARE = (38, 1.5, 22)
ITEMS = "wc_snowball wc_snowball_yellow wc_bell wc_sparkler wc_rocket wc_letter_doodesch"


def scoop_and_throw(cli, check, when):
    """cli runs s1.py with the given words and returns its output; check reports PASS or FAIL."""
    def run(command, wait=0.0):
        out = cli("run", command)
        time.sleep(wait)
        return out

    def log(): return cli("log", "-n", 100000)

    known = run("wc item " + ITEMS)
    check(f"{when}: the game knows the items", "[wc]" in known and "unknown" not in known, known)
    run("clearinventory", 1)
    cli("tp", *SQUARE)
    time.sleep(2)

    first = run("wc hands scoop", 3)
    check(f"{when}: hands are free", "can use them True" in first, first)
    held = run("wc hands")
    check(f"{when}: the scooped snowball is in the inventory", "held wc_snowball " in held, held)
    run("wc hands throw", 3)
    after = run("wc hands")
    check(f"{when}: the snowball is thrown", "held wc_snowball " in held and "held nothing" in after, after)

    run("give wc_bell 1", 1)
    run("wc hold wc_bell", 2)
    before = len(log())
    rung = run("wc light", 4)
    new = log()[before:]
    check(f"{when}: Santa's bell is in the hand and rings", "in the hand: wc_bell" in rung and "rings the bell" in new,
          rung + " | " + " ".join(l for l in new.splitlines() if "santa" in l))

    run("clearinventory", 2)
    run("give wc_snowball_yellow 1", 1)
    run("wc hold wc_snowball_yellow", 2)
    yellow = run("wc hands")
    run("wc hands throw", 3)
    after = run("wc hands")
    check(f"{when}: the yellow snowball is held and thrown", "held wc_snowball_yellow" in yellow and "held nothing" in after,
          yellow + " | " + after)

    run("clearinventory", 1)
    for item in ("wc_sparkler", "wc_rocket", "wc_letter_doodesch"):
        run(f"give {item} 1", 1)
    bar = run("wc bag")
    check(f"{when}: fireworks and a letter are in the inventory",
          all(f"{item} x1" in bar for item in ("wc_sparkler", "wc_rocket", "wc_letter_doodesch")), bar)
    run("clearinventory", 1)
