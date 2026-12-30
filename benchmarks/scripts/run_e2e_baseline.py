"""Run the single-call E2E-plan baseline (see e2e_baseline.py) with the benchmark's own metrics.

Usage (from repository root):
    python benchmarks/scripts/run_e2e_baseline.py --model gh/gpt-4o-mini --trials-per-theme 3
"""

import argparse
import asyncio
import json
import os
import statistics
import sys

_SCRIPTS_DIR = os.path.dirname(os.path.abspath(__file__))
_BACKEND_DIR = os.path.join(os.path.dirname(os.path.dirname(_SCRIPTS_DIR)), "detective-backend")
for _d in (_SCRIPTS_DIR, _BACKEND_DIR):
    if _d not in sys.path:
        sys.path.insert(0, _d)

from benchmark_runner import BENCHMARK_THEMES, calc_wilson_ci, evaluate_single_trial  # noqa: E402
from llm_service import CaseGeneratorService  # noqa: E402

CONFIG_NAME = "Config 1b: E2E-plan Single Call (Huot et al., 2025)"
CONFIG_NAME_POSTPROC = "Config 1c: E2E-plan + Henssge Post-Processing (N=30)"


async def run(model: str, trials_per_theme: int, output: str, delay: float, post_process: bool = False) -> None:
    service = CaseGeneratorService(model=model)
    cfg_name = CONFIG_NAME_POSTPROC if post_process else CONFIG_NAME
    results = []
    for theme in BENCHMARK_THEMES:
        for i in range(trials_per_theme):
            res = await evaluate_single_trial(service=service, theme=theme, enable_post_processing=post_process,
                                              enable_patch_repair=False, mode="monolithic_plan", max_retries=0)
            res["config_name"] = cfg_name
            res["model"] = model
            results.append(res)
            err = (res.get("error") or "").split("\n")[0]
            print(f"[{theme}] #{i + 1}: json={res['json_valid']} logic={res['logic_valid']} "
                  f"viol={res['violation_types']} {res['latency_sec']}s {err}", flush=True)
            with open(output, "w", encoding="utf-8") as fh:
                json.dump(results, fh, ensure_ascii=False, indent=2)
            if delay:
                await asyncio.sleep(delay)

    n = len(results)
    k_json = sum(r["json_valid"] for r in results)
    k_logic = sum(r["logic_valid"] for r in results)
    lat = sorted(r["latency_sec"] for r in results)
    p95_idx = min(len(lat) - 1, int(round(0.95 * (len(lat) - 1)))) if lat else 0
    toks = [r["token_usage"]["total_tokens"] for r in results if isinstance(r.get("token_usage"), dict) and r["token_usage"].get("total_tokens")]
    tok_summary = f"tokens mean={statistics.mean(toks):.1f} median={statistics.median(toks):.1f} (n={len(toks)})" if toks else "tokens N/A"
    print(f"\n{cfg_name}: N={n} schema {k_json}/{n} {calc_wilson_ci(k_json, n)} "
          f"logic {k_logic}/{n} {calc_wilson_ci(k_logic, n)} P50 {statistics.median(lat):.2f}s P95 {lat[p95_idx]:.2f}s {tok_summary}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model", default="gh/gpt-4o-mini")
    parser.add_argument("--trials-per-theme", type=int, default=3)
    parser.add_argument("--delay", type=float, default=3.0)
    parser.add_argument("--post-process", action="store_true", help="Apply Henssge TOD window post-processing after JSON parsing.")
    parser.add_argument("--output", default=os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "results", "e2e_plan_baseline_results.json"))
    args = parser.parse_args()
    asyncio.run(run(args.model, args.trials_per_theme, args.output, args.delay, post_process=args.post_process))


if __name__ == "__main__":
    main()
