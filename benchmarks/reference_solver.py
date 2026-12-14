"""Standalone sparse LU comparison. Run with Python, NumPy and SciPy."""
import os
os.environ["OPENBLAS_NUM_THREADS"] = "1"

import platform
from time import perf_counter
import numpy as np
import scipy
from scipy import sparse
from scipy.sparse.linalg import splu


def stencil(size):
    return sparse.diags([-1, 2, -1], [-1, 0, 1], shape=(size, size))


def run(width, height, rows, ordering, fixture=None):
    start = perf_counter()
    x, y = width - 2, height - 2  # Fixed outer vertices are eliminated.
    n = x * y
    lap = sparse.kronsum(stencil(x), stencil(y), format="csc")
    rng = np.random.default_rng(42)
    # Disjoint triangles avoid redundant constraints in this timing fixture.
    candidates = np.arange(0, y - 1, 2)[:, None] * x + np.arange(0, x - 1, 2)
    base = rng.choice(candidates.ravel(), size=rows, replace=False)
    indices = base[:, None] + [0, 1, x + 1]
    weights = np.tile([0.5, 0.3, 0.2], rows)
    positions = np.repeat(np.arange(rows), 3), indices.ravel()
    c = sparse.coo_matrix((weights, positions), shape=(rows, n)).tocsc()
    matrix = sparse.bmat([[lap.T @ lap, c.T], [c, None]], format="csc")
    rhs = np.zeros((n + rows, 2), order="F")
    targets = rng.uniform(-10, 10, (rows, 2))
    assembled = perf_counter()
    lu = splu(matrix, permc_spec=ordering)
    factored = perf_counter()
    timings = []
    error = 0.0
    relative = 0.0
    for frame in range(1, 32):
        rhs[n:] = targets * frame / 31
        tick = perf_counter()
        result = lu.solve(rhs)
        timings.append(1000 * (perf_counter() - tick))
        residual = np.max(np.abs(c @ result[:n] - rhs[n:]))
        if not np.isfinite(residual) or residual > 1e-7:
            raise ArithmeticError(f"Constraint residual {residual}")
        error = max(error, residual)
        if fixture:
            scaled = np.max(np.abs(matrix @ result - rhs)) / max(1, np.max(np.abs(rhs)))
            if not np.isfinite(scaled) or scaled > 1e-7:
                raise ArithmeticError(f"System residual {scaled}")
            relative = max(relative, scaled)
    median, p95 = np.percentile(timings[1:], [50, 95])
    extra = ""
    if fixture:
        import psutil
        peak = psutil.Process().memory_info().peak_wset / 2**20
        extra = f",{relative:.3e},{peak:.1f},-"
        with open(fixture, "wb") as stream:
            np.array([width, height, rows], dtype="<i4").tofile(stream)
            base.astype("<i4").tofile(stream)
            targets.astype("<f8").tofile(stream)
            result.T.astype("<f8").tofile(stream)
    print(f"{width}x{height},{rows},{ordering},{n},{matrix.nnz},{lu.nnz},"
          f"{1000*(assembled-start):.2f},{1000*(factored-assembled):.2f},"
          f"{median:.3f},{p95:.3f},{error:.3e}{extra}", flush=True)


SHAPES = [(65, 44, 20), (129, 87, 100), (257, 172, 250)]

if __name__ == "__main__":
    print("#", platform.processor(), "SciPy", scipy.__version__, "NumPy", np.__version__)
    print("grid,rows,ordering,free,nnz,lu_nnz,assembly_ms,factor_ms,median_ms,p95_ms,max_error")
    for shape in SHAPES:
        for method in ("MMD_AT_PLUS_A", "COLAMD"):
            run(*shape, method)
