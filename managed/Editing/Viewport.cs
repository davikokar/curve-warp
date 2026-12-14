using CurveWarp.Geometry;

namespace CurveWarp.Editing;

public readonly record struct Viewport(double Scale, Point Origin)
{
    public Point Screen(Point image) => Origin+image*Scale;
    public Point Image(Point screen) => (screen-Origin)*(1/Scale);
    public Viewport Pan(Point delta) => new(Scale,Origin+delta);
    public Viewport Zoom(Point pivot,double scale)
    {
        scale = Math.Clamp(scale,1e-5,80);
        return new(scale,pivot-Image(pivot)*scale);
    }

    public static Viewport Fit(Point canvas,Point photo)
    {
        double scale = Math.Max(1e-5,Math.Min((canvas.X-32)/photo.X,(canvas.Y-32)/photo.Y));
        return new(scale,(canvas-photo*scale)*.5);
    }
}
