#!/usr/bin/env python3
"""
Sync lossless slimmed runtime sprites from ../yifuzhenwanyao-art/runtime/sprites
into Assets/Resources/DaoArt while deduplicating exact-pixel alias duplicates
in Assets/Resources/DaoArtCatalog.json (saving ~5.91 MB in client/MiniGame builds
without losing any of the 242 asset IDs or existing Animation/Prefab GUIDs).
"""

from __future__ import annotations

import argparse
import json
import shutil
from pathlib import Path


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--art-repo", default="../yifuzhenwanyao-art", help="Relative path to yifuzhenwanyao-art")
    parser.add_argument("--meta-source", default="", help="Optional path containing original DaoArt .png.meta files")
    parser.add_argument("--client-root", default=".", help="yifuzhenwanyao-client root")
    args = parser.parse_args()

    client = Path(args.client_root).resolve()
    art_repo = (client / args.art_repo).resolve() if not Path(args.art_repo).is_absolute() else Path(args.art_repo)
    report = json.loads((art_repo / "manifests" / "lfs-slimming-report.json").read_text(encoding="utf-8"))
    catalog_path = client / "Assets" / "Resources" / "DaoArtCatalog.json"
    catalog = json.loads(catalog_path.read_text(encoding="utf-8"))

    # Build alias map: alias stem -> canonical stem (never drop any actor walk frame!)
    actor_frames = set()
    for actor in catalog.get("actors", []):
        actor_frames.update(actor.get("frames", []))

    alias_to_canonical: dict[str, str] = {}
    for entry in report.get("runtimeDuplicateAliases", []):
        canonical = Path(entry["canonicalFile"]).stem
        for alias_file in entry["aliasFiles"]:
            alias_stem = Path(alias_file).stem
            if alias_stem not in actor_frames:
                alias_to_canonical[alias_stem] = canonical

    dst_art = client / "Assets" / "Resources" / "DaoArt"
    dst_art.mkdir(parents=True, exist_ok=True)
    src_sprites = art_repo / "runtime" / "sprites"
    meta_src = Path(args.meta_source) if args.meta_source else None

    copied = 0
    aliased = 0
    for row in catalog.get("assets", []):
        asset_id = row["id"]
        if asset_id in alias_to_canonical:
            canonical_id = alias_to_canonical[asset_id]
            row["resource"] = f"DaoArt/{canonical_id}"
            aliased += 1
            continue

        png_name = f"{asset_id}.png"
        src_png = src_sprites / png_name
        if not src_png.is_file():
            raise FileNotFoundError(f"Missing runtime sprite in art repo: {src_png}")
        shutil.copy2(src_png, dst_art / png_name)
        if meta_src:
            src_meta = meta_src / f"{png_name}.meta"
            if src_meta.is_file():
                shutil.copy2(src_meta, dst_art / f"{png_name}.meta")
        copied += 1

    catalog_path.write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Synced {copied} unique lossless runtime PNGs into Assets/Resources/DaoArt ({aliased} exact duplicates aliased in DaoArtCatalog.json).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
