"""Summarize complete, distinct, unmodified Street Brawl matches (8 bots x 5 x 3)."""
import argparse
import json
import math
import re
import statistics
import zipfile
from itertools import product
from pathlib import Path

COLUMNS = ("normal", "rare", "legendary", "enhanced", "zero", "one", "two")
TEAMS = ("rare", "legendary", "enhanced")


def parse(log, tiers):
    if "[SampleEnd] 120" not in log or "[CustomOffer]" in log:
        return None
    offers = {}
    for line in log.splitlines():
        if "[Offer] " not in line:
            continue
        fields = line.split("[Offer] ", 1)[1].split()
        if len(fields) != 7:
            return None
        key = tuple(map(int, fields[:3]))
        if key in offers:
            return None
        for card in fields[4:]:
            if not re.fullmatch(r"[0-9]+:[01]:[01]:[012]", card):
                return None
            if card.split(":")[0] not in tiers:
                raise ValueError("Unknown item " + card)
        offers[key] = tuple(fields[3:])
    if set(offers) != set(product(range(5), range(8), range(3))):
        return None
    return tuple(sorted(offers.items()))


def team_counts(match, teams, tiers):
    # Older samples without explicit team IDs contribute only to the percentages.
    # Compare team totals in the same hand, never a player's eventual purchases.
    hands = [[[[0] * 7 for _ in range(2)] for _ in range(3)] for _ in range(5)]
    for (r, slot, h), (_, *cards) in match:
        team = teams[r, slot] - 2 if teams else 0
        row = hands[r][h][team]
        for card in cards:
            item, rare, enhanced, bonus = card.split(":")
            row[2 if tiers[item] == 5 else int(rare)] += 1
            row[3] += int(enhanced)
            row[4 + int(bonus)] += 1
    return hands


def summarize(folder, archive=None):
    tiers = json.loads((folder / "idmap.json").read_text(encoding="utf-8-sig"))
    seen, heroes, matches = set(), set(), []
    skipped = confirmed = 0
    paired = {name: dict(active=0, different=0, one_sided=0) for name in TEAMS}
    for path in sorted(folder.glob("*.log")) + sorted((folder / "series").glob("*.log")):
        log = path.read_text(encoding="utf8", errors="replace")
        if "[Offer]" not in log:
            continue
        match = parse(log, tiers)
        if not match or match in seen:
            skipped += 1
            continue
        teams = {(int(r), int(s)): int(t) for r, s, t in re.findall(r"\[SampleTeam\] (\d+) (\d+) (\d+)", log)}
        if teams:
            if len(teams) != 40 or any(sum(teams[r, s] == t for s in range(8)) != 4
                                      for r, t in product(range(5), (2, 3))):
                raise ValueError(f"Team data incomplete or unbalanced: {path.name}")
            confirmed += 1
        seen.add(match)
        heroes.update(cards[0] for _, cards in match)
        rows = []
        for hands in team_counts(match, teams, tiers):
            rows.append([sum(column) for column in zip(*(team for pair in hands for team in pair))])
            if teams:
                for a, b in hands:
                    for k, name in enumerate(TEAMS, start=1):
                        paired[name]["active"] += int(a[k] + b[k] > 0)
                        paired[name]["different"] += int(a[k] != b[k])
                        paired[name]["one_sided"] += int(bool(a[k]) != bool(b[k]))
        matches.append(rows)
        if archive:
            # Keep only the test plugin records, never local paths, Steam IDs or server output.
            lines = re.findall(r"\[(?:SampleTeam|Offer|SampleEnd)\] [^\r\n]+", log)
            archive.writestr(f"match-{len(matches):03}.log", "\n".join(lines) + "\n")
    if len(matches) < 2:
        raise ValueError("Not enough complete matches")
    print(f"{len(matches)} matches, {len(heroes)} heroes, {skipped} skipped")
    print("Team comparisons", confirmed * 15, paired)
    print(" / ".join(COLUMNS))
    stats = []
    for r in range(6):
        rows = [m[r] if r < 5 else [sum(c) for c in zip(*m)] for m in matches]
        counts = [sum(c) for c in zip(*rows)]
        n = sum(counts[:3])
        assert n == sum(counts[4:]) == len(matches) * (72 if r < 5 else 360)
        # Cluster by whole match. Do not report precision for zero / sparse events.
        moe = [round(1.96 * statistics.stdev(c) * math.sqrt(len(matches)) * 100 / n, 3)
               if min(sum(c), n - sum(c)) >= 30 else None for c in zip(*rows)]
        stats.append(dict(round=r + 1 if r < 5 else "all", cards=n, counts=counts,
                          percent=[round(x * 100 / n, 4) for x in counts], margin95pp=moe))
        print(counts, moe)
    result = dict(matches=len(matches), heroes=len(heroes), confirmedTeamMatches=confirmed,
                  teamHands=confirmed * 15, paired=paired, columns=COLUMNS, rounds=stats)
    if archive:
        archive.writestr("idmap.json", json.dumps(tiers))
        archive.writestr("summary.json", json.dumps(result, indent=2) + "\n")
        archive.write(__file__, "summarize.py")
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--archive", type=Path, help="Save anonymized, replayable samples to a new zip")
    args = parser.parse_args()
    if args.archive:
        with zipfile.ZipFile(args.archive, "x", zipfile.ZIP_DEFLATED) as archive:
            summarize(args.folder, archive)
    else:
        summarize(args.folder)
