using System.Runtime.CompilerServices;

namespace CurveWarp.Imaging;

// Straight color triplet followed by alpha. Accumulate associated color in
// double precision without normalizing alpha or quantizing individual taps.
internal struct AlphaSum<T> where T : unmanaged
{
    private double first,second,third,coverage;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(ReadOnlySpan<T> samples,int index,double weight)
    {
        double a=weight*RgbSample<T>.Read(samples[index+3]);
        coverage+=a;
        first+=a*RgbSample<T>.Read(samples[index]);
        second+=a*RgbSample<T>.Read(samples[index+1]);
        third+=a*RgbSample<T>.Read(samples[index+2]);
    }

    public readonly void Write(Span<T> pixel,double weightSum)
    {
        // Signed kernels can undershoot zero or overshoot full coverage.
        // Divide by the original sum so a constant edge color stays constant.
        T alpha=RgbSample<T>.Round(coverage/weightSum);
        if (RgbSample<T>.Read(alpha)==0)
        {
            pixel.Clear();
            return;
        }
        pixel[0]=RgbSample<T>.Round(first/coverage);
        pixel[1]=RgbSample<T>.Round(second/coverage);
        pixel[2]=RgbSample<T>.Round(third/coverage);
        pixel[3]=alpha;
    }
}
