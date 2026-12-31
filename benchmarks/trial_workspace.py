"""Per-process scratch space for benchmarks run from the checkout root."""
import atexit
import os
from pathlib import Path
import tempfile


def trial_folder(prefix: str) -> Path:
    root = Path("build").resolve()
    root.mkdir(exist_ok=True)
    if not prefix or Path(prefix).name != prefix:
        raise ValueError("Expected a directory name prefix")
    if os.getenv("CURVE_WARP_KEEP_TRIALS") == "1":
        return Path(tempfile.mkdtemp(dir=root, prefix=prefix))

    # Hold the directory through the last subprocess and image comparison.
    # Register only this run's directory, never a pattern matching earlier runs.
    work = tempfile.TemporaryDirectory(dir=root, prefix=prefix)
    atexit.register(work.cleanup)
    return Path(work.name)
