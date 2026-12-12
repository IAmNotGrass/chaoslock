"""Extract the current shop catalog from a text export of scripts/abilities.vdata."""

import argparse
import hashlib
from pathlib import Path
import re


def shop_items(vdata):
    entries = re.split(r"(?m)^\t(\w+) =\s*\n\t\{", vdata)
    for name, entry in zip(entries[1::2], entries[2::2]):
        if (
            re.search(r'^\t\tm_eAbilityType = "EAbilityType_Item"', entry, re.M)
            and re.search(r'^\t\tm_iItemTier = "EModTier_[1-5]"', entry, re.M)
            and re.search(r"^\t\tm_strShopIconLarge = panorama:", entry, re.M)
            and not re.search(r"^\t\tm_b(?:Disabled|InDevelopment) = true", entry, re.M)
        ):
            # Include custom fields and nested classes. Some passives are created
            # only by a kill, hit, active ability or aura reaching another player.
            structure = [
                line.rstrip() for line in entry.splitlines()
                if re.match(r'^\s*(?:_class|_my_subclass_name|m_\w*[Mm]odifier\w*)\s*=', line)
            ]
            yield name, hashlib.sha256("\n".join(structure).encode()).hexdigest()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("vdata", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--update-baseline", action="store_true",
                        help="accept the current definitions after reviewing the affected items")
    args = parser.parse_args()
    items = sorted(shop_items(args.vdata.read_text(encoding="utf-8-sig")))
    definitions = dict(items)
    if not items or len(items) != len(definitions):
        parser.error("Unexpected catalog format or duplicate item names")
    args.output.write_text("\n".join(definitions) + "\n", encoding="utf-8")
    print(f"{len(items)} shop items")
    baseline = Path(__file__).with_name("modifier-structure.sha256")
    if args.update_baseline:
        baseline.write_text("".join(f"{name} {digest}\n" for name, digest in items), encoding="utf-8")
    else:
        known = dict(line.split() for line in baseline.read_text(encoding="utf-8").splitlines())
        changed = sorted(key for key in known.keys() | definitions.keys() if known.get(key) != definitions.get(key))
        if changed:
            parser.exit(1, "Review added, removed or changed item definitions:\n" + "\n".join(changed) + "\n")
