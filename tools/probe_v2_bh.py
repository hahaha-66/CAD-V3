# -*- coding: utf-8 -*-
"""Read-only V2 BH probe on a temporary copy in isolated AutoCAD."""
import sys

sys.dont_write_bytecode = True

import argparse
import copy
import io
import json
import os
import shutil
import tempfile
import time

TOOLS_DIR = os.path.dirname(os.path.abspath(__file__))
if TOOLS_DIR not in sys.path:
    sys.path.insert(0, TOOLS_DIR)

import capture_v2_golden as golden
import verify_bh_live as live


def _json_write(path, payload):
    with io.open(path, "w", encoding="utf-8") as handle:
        handle.write(json.dumps(payload, ensure_ascii=False, indent=2))


def _run_one(args, source_root, fixture_path, mode, out_dir):
    run_root = tempfile.mkdtemp(prefix="v2_bh_probe_")
    runtime = None
    app = None
    original_esc = golden._esc_recovery
    original_connect = None
    original_connect_any = None
    close_info = {}
    payload = {
        "dwg": os.path.basename(fixture_path),
        "mode": mode,
        "ok": False,
        "errors": [],
    }
    try:
        runtime = golden._load_runtime(source_root, run_root)
        original_connect = runtime.acom.connect
        original_connect_any = runtime.acom.connect_any

        def _refuse(*_args, **_kwargs):
            raise RuntimeError("refusing existing AutoCAD")

        runtime.acom.connect = _refuse
        runtime.acom.connect_any = _refuse
        golden._esc_recovery = live._isolated_esc_recovery
        app, isolated = live._create_isolated_autocad(runtime)
        payload["isolated"] = isolated
        live._bind_runtime_to_isolated_app(runtime, app)

        def callback(doc, temp_path):
            ctx = golden._DocContext(
                runtime, app, doc, temp_path, payload["dwg"]
            )
            ctx.ensure_active()
            layer_states = golden._read_layer_states(ctx)
            guard = golden._guard_layers(layer_states)
            before = live._capture_bundle(
                ctx, runtime.clean_layer, u"before"
            )
            best_color, region_handles = (
                golden._scan_open_line_candidates(
                    ctx,
                    layer_states,
                    list(guard) + [runtime.clean_layer],
                    max_count=200,
                )
            )
            result = None
            error = u""
            if mode == "region":
                result = runtime.autobh.run(
                    closed_color=2,
                    target_colors=[(best_color, 0)]
                    if best_color is not None else None,
                    clean_layer=runtime.clean_layer,
                    region_handles=region_handles,
                )
            else:
                result = runtime.autobh.run(
                    closed_color=2,
                    target_colors=None,
                    clean_layer=runtime.clean_layer,
                    region_handles=None,
                )
            time.sleep(0.25)
            after = live._capture_bundle(
                ctx, runtime.clean_layer, u"after"
            )
            points_check = live._compare_dimension_points(
                before["dimension_points"], after["dimension_points"]
            )
            payload["best_color"] = best_color
            payload["region_count"] = len(region_handles)
            payload["result"] = copy.deepcopy(result)
            payload["dimension_points"] = points_check
            payload["before_closed"] = before["snapshot"]["closed_curves"]
            payload["after_closed"] = after["snapshot"]["closed_curves"]
            payload["focus_handle"] = live._focus_handle_report(
                before, after, after
            )
            return payload

        live._with_tracked_temp_doc(
            runtime,
            app,
            fixture_path,
            u"v2_bh_probe",
            callback,
            close_info,
        )
        payload["temp_close"] = close_info
        payload["ok"] = bool(
            not payload["errors"]
            and close_info.get("ok")
            and payload.get("result")
            and int(payload["result"].get("bad", 0) or 0) == 0
        )
    except Exception as exc:
        payload["errors"].append("%s" % (exc,))
    finally:
        if app is not None:
            shutdown = live._shutdown_isolated_autocad(app)
            payload["shutdown"] = shutdown
        if runtime is not None:
            if original_connect is not None:
                runtime.acom.connect = original_connect
            if original_connect_any is not None:
                runtime.acom.connect_any = original_connect_any
            golden._safe_remove_path(
                run_root, tempfile.gettempdir(), runtime.warnings
            )
        else:
            shutil.rmtree(run_root, ignore_errors=True)
        golden._esc_recovery = original_esc
    out_path = os.path.join(out_dir, "%s_%s.json" % (
        os.path.splitext(os.path.basename(fixture_path))[0], mode
    ))
    _json_write(out_path, payload)
    return payload


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument(
        "--source-root", default=live.DEFAULT_SOURCE_ROOT
    )
    parser.add_argument(
        "--fixture", required=True
    )
    parser.add_argument(
        "--mode", choices=("region", "whole"), default="whole"
    )
    parser.add_argument(
        "--out", default=os.path.join(
            live.PROJECT_ROOT, "tests", "golden", "v2_probe"
        )
    )
    args = parser.parse_args()
    if not os.path.isdir(args.out):
        os.makedirs(args.out)
    fixture = args.fixture
    if not os.path.isabs(fixture):
        fixture = os.path.join(live.DEFAULT_FIXTURE_DIR, fixture)
    payload = _run_one(
        args, os.path.abspath(args.source_root), fixture, args.mode, args.out
    )
    live._safe_print(
        "[PROBE] ok=%s mode=%s result=%r errors=%r"
        % (
            payload.get("ok"),
            payload.get("mode"),
            payload.get("result"),
            payload.get("errors"),
        )
    )
    return 0 if payload.get("ok") else 1


if __name__ == "__main__":
    sys.exit(main())
