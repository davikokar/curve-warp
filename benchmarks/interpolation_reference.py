"""Independent encoded RGB kernel probes at the engine inverse coordinates."""
import numpy as np


def weights(distance, method):
    d = np.abs(distance)
    if method == "Bilinear":
        return np.maximum(0, 1-d)
    if method == "Lanczos3":
        return np.sinc(d)*np.sinc(d/3)
    if method == "Mitchell":
        b = c = 1/3
        return np.where(d < 1,
                        (12-9*b-6*c)*d**3 + (-18+12*b+6*c)*d**2 + 6-2*b,
                        (-b-6*c)*d**3 + (6*b+30*c)*d**2 - (12*b+48*c)*d + 8*b+24*c)/6
    return np.where(d < 1, 1.5*d**3 - 2.5*d**2 + 1, -.5*d**3 + 2.5*d**2 - 4*d + 2)


def check_samples(path, rgb, out):
    h, w = rgb.shape[:2]
    probes = np.fromfile(str(path)+".samples", dtype="i4,i4,f8,f8")
    x, y = np.clip(probes["f2"], 0, w-1), np.clip(probes["f3"], 0, h-1)
    for method, radius in [("CatmullRom",2),("Bilinear",1),("Mitchell",2),("Lanczos3",3)]:
        if method != "CatmullRom":
            out = np.fromfile(str(path)+"."+method, rgb.dtype).reshape(rgb.shape)
        offsets = np.arange(1-radius, radius+1)
        i, j = x.astype(int)[:,None]+offsets, y.astype(int)[:,None]+offsets
        wx, wy = weights(x[:,None]-i,method), weights(y[:,None]-j,method)
        wx /= wx.sum(axis=1,keepdims=True)
        wy /= wy.sum(axis=1,keepdims=True)
        samples = rgb[j.clip(0,h-1)[:,:,None], i.clip(0,w-1)[:,None,:]]
        if samples.shape[-1] == 4:
            alpha = samples[..., 3].astype(float)
            coverage = np.einsum("ni,nj,nij->n", wy, wx, alpha)
            color = np.einsum("ni,nj,nij,nijc->nc", wy, wx, alpha, samples[..., :3])
            visible = np.rint(coverage) > 0
            color[visible] /= coverage[visible, None]
            color[~visible] = 0
            expected = np.column_stack((color, coverage))
        else:
            expected = np.einsum("ni,nj,nijc->nc", wy, wx, samples)
        # Test displacement before extending edge samples. A moving pixel
        # can clamp back onto its own center and still needs Mitchell filtering.
        fixed = (abs(probes["f2"]-probes["f0"])<1e-9) & (abs(probes["f3"]-probes["f1"])<1e-9)
        expected[fixed] = rgb[probes["f1"][fixed], probes["f0"][fixed]]
        delta = np.abs(out[probes["f1"], probes["f0"]]-expected.clip(0,np.iinfo(rgb.dtype).max))
        print(path.name, method, len(probes), "probes, maximum channel error", delta.max(), flush=True)
        assert delta.max() <= .50001
        if path.name == "edge.png":
            print(method, "step undershoot / overshoot", 32-int(out.min()), int(out.max())-224)
