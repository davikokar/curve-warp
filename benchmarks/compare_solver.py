"""Windows comparison. Run each measurement in a fresh process."""
from pathlib import Path
import os
import subprocess
import sys
import tempfile
from reference_solver import SHAPES, run

if __name__ == "__main__":
    if len(sys.argv) > 1:
        index, ordering, path = sys.argv[1:]
        run(*SHAPES[int(index)], ordering, path)
    else:
        dll = Path("managed/Trials/bin") / os.getenv("CURVE_WARP_OUTPUT", "") / "Release/net10.0/CurveWarp.Trials.dll"
        print("grid,rows,ordering,free,nnz,lu_nnz,assembly_ms,factor_ms,median_ms,"
              "p95_ms,max_error,scaled_error,peak_MiB,reference_diff", flush=True)
        with tempfile.TemporaryDirectory() as tmp:
            fixture = Path(tmp) / "fixture.bin"
            for i in range(len(SHAPES)):
                for order in ("MMD_AT_PLUS_A", "COLAMD"):
                    subprocess.run([sys.executable, __file__, str(i), order, fixture], check=True)
                for order in ("plus", "ata"):
                    subprocess.run(["dotnet", dll, "bench", fixture, order], check=True)
