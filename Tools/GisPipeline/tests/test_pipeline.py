"""Reproducibility + edge-equality + round-trip tests for the tile pipeline.

These are the tests PLAN.md section 4 requires:
  - "The pipeline must be reproducible: the same locked inputs and tool
    versions produce equivalent decoded tile values and metadata."
  - "Shared-edge ownership and quantization must produce identical edge
    samples."

They run against the *cached* source raster (out/cache/*.tif), which the
fetch step already downloaded from the live EMODnet WCS service and
persisted to disk -- so these tests are deterministic and offline-runnable
without hitting the network again, per the pipeline's re-runnable-offline
requirement. If the cache is empty, run `python -m gis_pipeline.encode --all`
first (that step does need network access).

Run with:
    cd Tools/GisPipeline && /path/to/python -m unittest discover -s tests -v
"""
from __future__ import annotations

import shutil
import tempfile
import unittest
from pathlib import Path

from gis_pipeline.config import GIS_PIPELINE_ROOT, PipelineConfig
from gis_pipeline.decode import check_shared_edges, decode_tile, load_region_tiles, validate_tile_structure
from gis_pipeline.encode import build_tile, encode_region, fetch_source_raster
from gis_pipeline.tile_format import encode_tile

TILES_DIR = GIS_PIPELINE_ROOT / "out" / "tiles"


def _require_cache_or_skip(test, region_id: str):
    cache_dir = GIS_PIPELINE_ROOT / "out" / "cache"
    if not cache_dir.exists() or not any(cache_dir.glob("*.tif")):
        test.skipTest(
            "No cached source raster in out/cache/. Run "
            "`python -m gis_pipeline.encode --all` first (requires network)."
        )


class TestSingleTileReproducibility(unittest.TestCase):
    """Encoding the same locked input twice must produce byte-identical tiles."""

    @classmethod
    def setUpClass(cls):
        cls.config = PipelineConfig()
        _require_cache_or_skip(cls, "lorient")
        cls.resolved = cls.config.resolve("lorient")
        # Uses the on-disk cache written by a prior `encode` run; no network call
        # happens here as long as the cache for this bbox already exists.
        cls.raster = fetch_source_raster(cls.resolved)

    def test_build_tile_twice_is_byte_identical(self):
        tile_a = build_tile(self.resolved, self.raster, tx=0, ty=0)
        tile_b = build_tile(self.resolved, self.raster, tx=0, ty=0)
        bytes_a = encode_tile(tile_a)
        bytes_b = encode_tile(tile_b)
        self.assertEqual(len(bytes_a), len(bytes_b))
        self.assertEqual(bytes_a, bytes_b, "Two independent encodes of the same tile diverged")

    def test_build_tile_twice_multiple_tiles(self):
        for tx, ty in [(0, 0), (1, 2), (3, 3)]:
            bytes_a = encode_tile(build_tile(self.resolved, self.raster, tx, ty))
            bytes_b = encode_tile(build_tile(self.resolved, self.raster, tx, ty))
            self.assertEqual(bytes_a, bytes_b, f"Tile ({tx},{ty}) not reproducible")


class TestFullRegionReproducibility(unittest.TestCase):
    """Running the full region encode pipeline twice into separate output
    directories must yield byte-identical tile files and manifests (modulo
    nothing -- manifests are also expected to match, since they contain no
    timestamps)."""

    @classmethod
    def setUpClass(cls):
        cls.config = PipelineConfig()
        _require_cache_or_skip(cls, "brest")

    def test_full_region_encode_is_reproducible(self):
        tmp_a = Path(tempfile.mkdtemp(prefix="gis_repro_a_"))
        tmp_b = Path(tempfile.mkdtemp(prefix="gis_repro_b_"))
        try:
            encode_region(self.config, "brest", out_dir=tmp_a)
            encode_region(self.config, "brest", out_dir=tmp_b)

            files_a = sorted((tmp_a / "brest" / "0").glob("*.bin"))
            files_b = sorted((tmp_b / "brest" / "0").glob("*.bin"))
            names_a = [f.name for f in files_a]
            names_b = [f.name for f in files_b]
            self.assertEqual(names_a, names_b)
            self.assertGreater(len(files_a), 0)

            for fa, fb in zip(files_a, files_b):
                self.assertEqual(
                    fa.read_bytes(), fb.read_bytes(), f"{fa.name} tile bytes differ between runs"
                )

            # manifest.json is compared with the run-specific absolute output
            # path stripped out first: that field legitimately differs
            # because the two runs were told to write to different temp
            # directories, which is a test artifact, not a pipeline
            # nondeterminism. Every other field (hashes, bounds, dataset
            # version, tile grid, attribution) must match exactly.
            import json as _json

            manifest_a = _json.loads((tmp_a / "brest" / "0" / "manifest.json").read_text())
            manifest_b = _json.loads((tmp_b / "brest" / "0" / "manifest.json").read_text())
            for rec in manifest_a["tiles"]:
                rec.pop("path", None)
            for rec in manifest_b["tiles"]:
                rec.pop("path", None)
            self.assertEqual(manifest_a, manifest_b)
        finally:
            shutil.rmtree(tmp_a, ignore_errors=True)
            shutil.rmtree(tmp_b, ignore_errors=True)


class TestDecodeEncodeRoundTrip(unittest.TestCase):
    """decode(encode(tile)) round-trips, and re-encoding the decoded Tile
    reproduces the exact original bytes (proves the decoder is not lossy and
    the format is self-consistent)."""

    def setUp(self):
        _require_cache_or_skip(self, "lorient")
        config = PipelineConfig()
        resolved = config.resolve("lorient")
        raster = fetch_source_raster(resolved)
        self.tile = build_tile(resolved, raster, tx=1, ty=1)

    def test_round_trip_bytes_identical(self):
        original_bytes = encode_tile(self.tile)
        decoded = decode_tile(original_bytes)
        validate_tile_structure(decoded)
        re_encoded = encode_tile(decoded)
        self.assertEqual(original_bytes, re_encoded)

    def test_decoded_header_matches_source(self):
        original_bytes = encode_tile(self.tile)
        decoded = decode_tile(original_bytes)
        self.assertEqual(decoded.header.region_id, "lorient")
        self.assertEqual(decoded.header.tile_x, 1)
        self.assertEqual(decoded.header.tile_y, 1)
        self.assertEqual(decoded.header.core_cells, 256)
        self.assertEqual(decoded.header.apron_cells, 1)

    def test_corrupted_tile_is_rejected(self):
        original_bytes = bytearray(encode_tile(self.tile))
        # Flip a byte inside the elevation payload (well past the header).
        original_bytes[-50] ^= 0xFF
        with self.assertRaises(ValueError):
            decode_tile(bytes(original_bytes))


class TestSharedEdgeEquality(unittest.TestCase):
    """Decoded edge samples on shared tile edges must be exactly equal, for
    every generated region (uses the real, already-encoded tiles in
    out/tiles/, which were produced from the live EMODnet fetch)."""

    def test_lorient_shared_edges(self):
        if not (TILES_DIR / "lorient" / "0" / "manifest.json").exists():
            self.skipTest("out/tiles/lorient/0/manifest.json missing; run encode.py --region lorient first")
        tiles = load_region_tiles("lorient", lod=0)
        checked, mismatches = check_shared_edges(tiles)
        self.assertGreater(checked, 0)
        self.assertEqual(mismatches, [], f"Shared-edge mismatches: {mismatches}")

    def test_brest_shared_edges(self):
        if not (TILES_DIR / "brest" / "0" / "manifest.json").exists():
            self.skipTest("out/tiles/brest/0/manifest.json missing; run encode.py --region brest first")
        tiles = load_region_tiles("brest", lod=0)
        checked, mismatches = check_shared_edges(tiles)
        self.assertGreater(checked, 0)
        self.assertEqual(mismatches, [], f"Shared-edge mismatches: {mismatches}")


if __name__ == "__main__":
    unittest.main()
