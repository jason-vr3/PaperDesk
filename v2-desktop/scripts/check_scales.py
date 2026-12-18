"""Exercise v2 at common display scales without changing the Windows display."""

from pathlib import Path
import os
import subprocess
import sys


def main():
    root = Path(__file__).resolve().parents[1]
    for scale in ("1", "1.25", "1.5", "1.75", "2"):
        print(f"UI: {float(scale):.0%}", flush=True)
        env = dict(
            os.environ,
            QT_QPA_PLATFORM="offscreen",
            QT_FONT_DPI="96",
            QT_SCALE_FACTOR=scale,
            EXPECTED_DPR=scale,
        )
        env.pop("QT_SCREEN_SCALE_FACTORS", None)
        subprocess.run(
            [sys.executable, "-m", "unittest", "tests.test_layout"], cwd=root, env=env, check=True
        )


if __name__ == "__main__":
    main()
