#!/usr/bin/env python3
"""Run the disk / FDC CPU-visible audit: build fixtures, run the C# probe, compare with oracles.

The probe (Probe/Program.cs) is the only measurement instrument: every item below
is observed through real 68000 bus cycles (SCU decode -> Disk/DMA/FDC), never by
calling the disk registers directly.  Fixtures are declared by build_fixtures.py.

Oracle model in this file:
  Hatari  hatari/src/floppies/stx.c, fdc.c, floppy.c (STX descriptor rules, timings, RNF).
  Steem   steemsse-V4.2.0_R10/steem/disk_stx.cpp, fdc.cpp, floppy_disk.cpp.
  Primary DrCoolZic rev 1.4 (Atari Copy Protection), WD1772 datasheet (as cited in
          design/disk-drive-model.md and research/standard-parts-implementation.md).
"""
import hashlib, json, os, shutil, struct, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import build_fixtures as fx

FIX = os.path.join(HERE, "fixtures")
OUT = os.path.join(HERE, "out")
PROBE = os.path.join(HERE, "Probe", "bin", "Debug", "net11.0", "disk-fdc-probe")


def hx(b: bytes) -> str:
    return b.hex()


def standard_track_payload(seed: int, length: int = 512) -> bytes:
    """DiskLayout.StandardTrack's payload formula (DiskMedia.cs:133..)."""
    return bytes(((seed * 37 + i * 7 + (i // 128) * 3) % 0x80) for i in range(length))


class Suite:
    def __init__(self):
        self.meta = fx.build_all(FIX)
        self.cases = []          # manifest entries
        self.meta_by_id = {}
        self.observations = {}
        self.results = {}

    def add(self, case_id, case, fixture=None, **params):
        entry = {"id": case_id, "case": case}
        if fixture:
            entry["fixture"] = os.path.join(FIX, fixture)
        if params:
            entry["params"] = params
        self.cases.append(entry)

    def build_manifest(self):
        # ---- bus / DMA / PSG ----
        self.add("bus_decode_aliases", "bus_decode_aliases")
        self.add("bus_byte_access_faults", "bus_byte_faults")
        self.add("fdc_reaccess_16us", "fdc_reaccess")
        self.add("dma_pointer_alignment", "dma_pointer_alignment")
        self.add("dma_status_and_count", "dma_status_count")
        self.add("psg_porta_side0", "psg_side_select", "side_select.stx", side=0)
        self.add("psg_porta_side1", "psg_side_select", "side_select.stx", side=1)
        self.add("psg_drive_select_a", "psg_drive_select", "side_select.stx", drive_b=False)
        self.add("psg_drive_select_b", "psg_drive_select", "side_select.stx", drive_b=True)
        self.add("intrq_status_clear_and_new_command", "intrq_clear")

        # ---- Type I ----
        self.add("type1_step_u_direction", "type1_step_u_direction")
        for rate in range(4):
            self.add(f"type1_seek_rate_{rate}", "type1_seek_rate", rate=rate)
        self.add("type1_verify_retry_second_id", "type1_verify", "verify_retry.stx",
                 track_reg=0, data_reg=0, cmd=0x1F, timeout_ms=400)
        self.add("type1_verify_missing_track", "type1_verify", "blank_track0.stx",
                 track_reg=0, data_reg=0, cmd=0x1F, timeout_ms=1300)
        self.add("type1_motor_spinup_drop", "type1_motor")
        self.add("type1_motor_h1_keeps_on", "type1_motor", cmd=0x08)

        # ---- standard Type II/III ----
        self.add("read_sector_standard", "read_sector_dma", hex_limit=520, poll_ms=5, timeout_ms=500)
        self.add("read_sector_rnf_timing", "read_sector_dma", sector=12, hex_limit=16,
                 poll_ms=25, timeout_ms=1500)
        self.add("read_sector_missing_e0", "read_sector_dma", sector=12, cmd=0x88,
                 align_to_index=True, hex_limit=16, poll_ms=1, timeout_ms=1000)
        self.add("read_sector_missing_e1", "read_sector_dma", sector=12, cmd=0x8C,
                 align_to_index=True, hex_limit=16, poll_ms=1, timeout_ms=1000)
        self.add("dma_dropout_no_count", "read_sector_dma", sector=1, dma_count=0,
                 hex_limit=16, poll_ms=20, timeout_ms=400)
        self.add("read_address_standard", "read_address", id_offset=76, poll_ms=2, timeout_ms=60)
        self.add("read_track_standard", "read_track_dma", hex_limit=64, poll_ms=10, timeout_ms=600)
        self.add("write_sector_dma_roundtrip", "write_sector_dma", sector=3, pattern=0xA5,
                 align_to_index=True, poll_start_ms=300, timeout_ms=600)
        self.add("write_sector_write_protected", "write_sector_dma", sector=3,
                 write_protect=True, poll_start_ms=0, poll_ms=1, timeout_ms=200)
        self.add("write_sector_status_polling", "write_sector_dma", sector=3, pattern=0x5A,
                 align_to_index=True, poll_start_ms=0, poll_ms=0.05, timeout_ms=150)
        self.add("multi_sector_write_dma_count1", "write_sector_dma", sector=1, cmd=0xB8,
                 pattern=0x77, align_to_index=True, poll_start_ms=1500, poll_ms=10,
                 timeout_ms=1800)
        self.add("write_track_raw_bytes", "write_track_dma", kind="raw")
        self.add("write_track_f5_f6_f7_language", "write_track_dma", kind="f5")
        self.add("multi_sector_read_dma_count1", "multi_read_dma", sector=1,
                 dma_count=1, cmd=0x98, timeout_ms=3000, poll_ms=50)
        self.add("force_interrupt_busy_d8", "force_interrupt", before_cmd=0x88,
                 delay_ms=2, force_cmd=0xD8)
        self.add("force_interrupt_d4_index", "d4_index")

        # ---- copy-protection fixtures (data-based) ----
        self.add("cp_not_extra_track_80", "read_sector_dma", "extra_tracks.stx",
                 track=80, sector=1, seek_physical=True, hex_limit=520, poll_ms=10, timeout_ms=1200)
        self.add("cp_not_extra_track_81", "read_sector_dma", "extra_tracks.stx",
                 track=81, sector=1, seek_physical=True, hex_limit=520, poll_ms=10, timeout_ms=1200)
        self.add("cp_tnf_missing_track", "read_sector_dma", "missing_track.stx",
                 track=5, sector=1, hex_limit=16, poll_ms=25, timeout_ms=1500)
        self.add("cp_sft_shifted_track", "read_sector_dma", "shifted_track.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=800)
        self.add("cp_sft_shifted_track_read_track", "read_track_dma", "shifted_track.stx",
                 hex_limit=64, poll_ms=10, timeout_ms=600)
        self.add("cp_doi_data_over_index", "read_sector_dma", "data_over_index.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_ioi_id_over_index_read_sector", "read_sector_dma", "id_over_index.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_ioi_id_over_index_read_address", "read_address", "id_over_index.stx",
                 id_offset=6, poll_ms=5, timeout_ms=200)
        self.add("cp_ibi_beyond_index_read_sector", "read_sector_dma", "beyond_index.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_tlp_read_sector", "read_sector_dma", "tlp.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=800)
        self.add("cp_tlp_read_track", "read_track_dma", "tlp.stx",
                 hex_limit=64, poll_ms=10, timeout_ms=600)
        self.add("cp_nos_5_sectors_s1", "read_sector_dma", "nos5.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=800)
        self.add("cp_nos_5_sectors_s5", "read_sector_dma", "nos5.stx",
                 sector=5, hex_limit=520, poll_ms=10, timeout_ms=800)
        self.add("cp_nos_10_sectors_s10", "read_sector_dma", "nos10.stx",
                 sector=10, hex_limit=520, poll_ms=10, timeout_ms=800)
        self.add("cp_nos_10_read_track", "read_track_dma", "nos10.stx",
                 hex_limit=64, poll_ms=10, timeout_ms=600)
        self.add("cp_nos_11_sectors_s11", "read_sector_dma", "nos11.stx",
                 sector=11, hex_limit=520, poll_ms=10, timeout_ms=800)
        self.add("cp_nos_11_read_track", "read_track_dma", "nos11.stx",
                 hex_limit=64, poll_ms=10, timeout_ms=600)
        self.add("cp_ssz_128", "read_sector_dma", "ssz_sizes.stx", sector=1,
                 hex_limit=140, poll_ms=10, timeout_ms=800)
        self.add("cp_ssz_256", "read_sector_dma", "ssz_sizes.stx", sector=2,
                 hex_limit=270, poll_ms=10, timeout_ms=800)
        self.add("cp_ssz_512", "read_sector_dma", "ssz_sizes.stx", sector=3,
                 hex_limit=520, poll_ms=10, timeout_ms=800)
        self.add("cp_ssz_1024_image", "read_sector_dma", "ssz_sizes.stx", sector=4,
                 dma_count=2, hex_limit=1040, poll_ms=10, timeout_ms=800)
        self.add("cp_ssz_1024_external_payload", "read_sector_dma", "ssz1024_ext.stx",
                 sector=1, dma_count=2, hex_limit=1040, poll_ms=10, timeout_ms=800)
        self.add("cp_ssz_invalid_length_0xff", "read_sector_dma", "ssz_ff.stx",
                 sector=1, dma_count=2, hex_limit=1040, poll_ms=10, timeout_ms=800)
        self.add("cp_iif_bad_id_crc_image", "read_sector_dma", "bad_id_crc_image.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=1200)
        self.add("cp_iif_bad_id_crc_image_read_address", "read_address",
                 "bad_id_crc_image.stx", id_offset=76, poll_ms=10, timeout_ms=1300)
        self.add("cp_iif_bad_id_crc_flagged_read_sector", "read_sector_dma",
                 "bad_id_crc_flag.stx", sector=1, hex_limit=520, poll_ms=10, timeout_ms=1200)
        self.add("cp_iif_bad_id_crc_flagged_read_address", "read_address",
                 "bad_id_crc_flag.stx", id_offset=76, poll_ms=10, timeout_ms=1300)
        self.add("cp_iif_wrong_track_at_7", "read_sector_dma", "wrong_track.stx",
                 track=7, sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_iif_wrong_track_at_0", "read_sector_dma", "wrong_track.stx",
                 track=0, sector=1, hex_limit=16, poll_ms=25, timeout_ms=1300)
        self.add("cp_iif_wrong_side_read", "read_sector_dma", "wrong_side.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_dsn_duplicate_head_index", "read_sector_dma", "duplicates.stx",
                 sector=1, head_offset=0, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_dsn_duplicate_head_between", "read_sector_dma", "duplicates.stx",
                 sector=1, head_offset=700, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_dsn_rnf_retry", "read_sector_dma", "duplicates_rnf.stx",
                 sector=1, head_offset=0, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_sws_outer", "read_sector_dma", "sws.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_sws_inner", "read_sector_dma", "sws.stx",
                 sector=2, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_nsd_deleted_f8", "read_sector_dma", "nsd.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_nsd_deleted_f9", "read_sector_dma", "nsd.stx",
                 sector=2, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_nsd_normal_fa", "read_sector_dma", "nsd.stx",
                 sector=3, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_nsi_nonstd_idam_fc_sector", "read_sector_dma", "nsi.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_nsi_nonstd_idam_fc_address", "read_address", "nsi.stx",
                 id_offset=76, poll_ms=5, timeout_ms=300)
        self.add("cp_sni_no_id_read_sector", "read_sector_dma", "sni.stx",
                 sector=1, hex_limit=16, poll_ms=25, timeout_ms=1300)
        self.add("cp_sni_no_id_read_track", "read_track_dma", "sni.stx",
                 hex_limit=64, poll_ms=10, timeout_ms=600)
        self.add("cp_snd_no_data_read_address", "read_address", "snd.stx",
                 id_offset=76, poll_ms=5, timeout_ms=300)
        self.add("cp_snd_no_data_read_sector", "read_sector_dma", "snd.stx",
                 sector=3, hex_limit=16, poll_ms=25, timeout_ms=1300)
        self.add("cp_dce_bad_data_crc", "read_sector_dma", "dce.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_dtt_data_track_read_track", "read_track_dma", "dtt.stx",
                 hex_limit=64, poll_ms=10, timeout_ms=600)
        self.add("cp_hdg_hidden_gap_sector", "read_sector_dma", "hdg.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_hdg_hidden_gap_read_track", "read_track_dma", "hdg.stx",
                 hex_limit=64, poll_ms=10, timeout_ms=600)
        self.add("cp_hdt_track79_read_track", "read_track_dma", "hdt.stx",
                 track=79, seek_physical=True, hex_limit=64, poll_ms=10, timeout_ms=600)
        self.add("cp_idg_invalid_gap_sector", "read_sector_dma", "idg.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_idg_invalid_gap_read_track", "read_track_dma", "idg.stx",
                 hex_limit=64, poll_ms=10, timeout_ms=600)
        self.add("cp_iss_false_sync_sector1", "read_sector_dma", "iss.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_iss_false_sync_sector8", "read_sector_dma", "iss.stx",
                 sector=8, hex_limit=16, poll_ms=25, timeout_ms=1300)
        self.add("cp_iss_false_sync_read_track", "read_track_dma", "iss.stx",
                 hex_limit=64, poll_ms=10, timeout_ms=600)
        self.add("cp_put_partial_sector1", "read_sector_dma", "put.stx",
                 sector=1, hex_limit=520, poll_ms=10, timeout_ms=900)
        self.add("cp_put_partial_sector2", "read_sector_dma", "put.stx",
                 sector=2, hex_limit=16, poll_ms=25, timeout_ms=1300)
        self.add("cp_put_partial_read_track", "read_track_dma", "put.stx",
                 hex_limit=64, poll_ms=10, timeout_ms=600)
        self.add("cp_fzs_fuzzy_sector", "read_sector_dma", "fuzzy.stx",
                 sector=1, two_reads=True, hex_limit=512, poll_ms=10, timeout_ms=700)
        self.add("cp_lgs_long_readtime", "read_sector_dma", "lgs_shs.stx",
                 sector=1, align_to_index=True, hex_limit=520, poll_ms=1, timeout_ms=700)
        self.add("cp_shs_short_readtime", "read_sector_dma", "lgs_shs.stx",
                 sector=2, align_to_index=True, hex_limit=520, poll_ms=1, timeout_ms=700)
        self.add("cp_sbv_timing_table", "read_sector_dma", "sbv_timing.stx",
                 sector=1, align_to_index=True, hex_limit=520, poll_ms=1, timeout_ms=700)
        self.add("cp_lgt_long_track", "read_sector_dma", "long_track.stx",
                 sector=1, align_to_index=True, hex_limit=520, poll_ms=0.05, timeout_ms=700)
        self.add("cp_sht_short_track", "read_sector_dma", "short_track.stx",
                 sector=1, align_to_index=True, hex_limit=520, poll_ms=0.05, timeout_ms=700)

    def run_probe(self):
        os.makedirs(OUT, exist_ok=True)
        manifest_path = os.path.join(OUT, "manifest.json")
        out_path = os.path.join(OUT, "observations.json")
        with open(manifest_path, "w") as f:
            json.dump(self.cases, f, indent=1)
        env = os.environ.copy()
        env.setdefault("DOTNET_ROOT", "/opt/data/.dotnet")
        env["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
        if not os.path.exists(PROBE):
            subprocess.run(["dotnet", "build", "-v", "q",
                            os.path.join(HERE, "Probe", "Probe.csproj")],
                           check=True, env=env, cwd=os.path.join(HERE, "Probe"))
        r = subprocess.run([PROBE, manifest_path, out_path], capture_output=True, text=True, env=env)
        if r.returncode != 0:
            raise RuntimeError(f"probe failed rc={r.returncode}: {r.stderr}")
        rows = json.load(open(out_path))
        for row in rows:
            self.observations[row["id"]] = row

    def dump_compact(self):
        for c in self.cases:
            cid = c["id"]
            row = self.observations.get(cid, {})
            if not row.get("ok"):
                print(f"{cid}: PROBE ERROR {row.get('error')}")
                continue
            obs = row["obs"]
            shown = {}
            for k, v in obs.items():
                if isinstance(v, str) and len(v) > 96:
                    shown[k] = v[:64] + f"...[{len(v)}]"
                elif isinstance(v, list) and len(v) > 8:
                    shown[k] = f"[{len(v)} items:{v[:2]}...]"
                else:
                    shown[k] = v
            print(cid, json.dumps(shown, ensure_ascii=False))


def main():
    s = Suite()
    s.build_manifest()
    if "--no-run" not in sys.argv:
        s.run_probe()
        s.dump_compact()
    if "--no-report" not in sys.argv:
        import make_report
        make_report.write_report()


if __name__ == "__main__":
    main()
