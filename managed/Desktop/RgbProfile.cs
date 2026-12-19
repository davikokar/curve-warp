using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Windows.Media.Media3D;

namespace CurveWarp.Desktop;

// ICC v2/v4 matrix-shaper profiles. Colorants are already adapted to the
// D50 profile connection space. Matrix3D multiplies row vectors on the left.
internal sealed record RgbProfile(Matrix3D Matrix,Func<double,double>[] Curves,string Name)
{
    private static double SrgbCurve(double x) => x<=.04045 ? x/12.92 : Math.Pow((x+.055)/1.055,2.4);
    internal static readonly RgbProfile Srgb=new(
        new(.4360747,.2225045,.0139322,0, .3850649,.7168786,.0971045,0,
            .1430804,.0606169,.7141733,0, 0,0,0,1),
        [SrgbCurve,SrgbCurve,SrgbCurve],"sRGB");

    private static InvalidDataException Invalid() => new("Invalid RGB ICC profile.");
    private static int UInt(ReadOnlySpan<byte> data)
    {
        int value=BinaryPrimitives.ReadInt32BigEndian(data);
        return value>=0 ? value : throw Invalid();
    }
    private static double Fixed(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadInt32BigEndian(data)/65536d;
    private static int Short(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadUInt16BigEndian(data);

    internal static RgbProfile Parse(byte[] data)
    {
        if (data.Length<132 || UInt(data)!=data.Length || !data.AsSpan(36,4).SequenceEqual("acsp"u8) ||
            !data.AsSpan(16,4).SequenceEqual("RGB "u8)) throw Invalid();
        if (data[8] is not (2 or 4) || !data.AsSpan(20,4).SequenceEqual("XYZ "u8) ||
            Encoding.ASCII.GetString(data,12,4) is not ("mntr" or "scnr" or "spac"))
            throw new NotSupportedException("Display requires a v2 or v4 RGB matrix profile with XYZ colorants.");
        int count=UInt(data.AsSpan(128));
        if (count>4096 || count>(data.Length-132)/12) throw Invalid();
        var tags=new Dictionary<string,ReadOnlyMemory<byte>>();
        for (int i=0;i<count;i++)
        {
            var entry=data.AsSpan(132+i*12,12);
            string id=Encoding.ASCII.GetString(entry[..4]);
            if (id[..3] is "A2B" or "B2A" or "D2B" or "B2D")
                throw new NotSupportedException("LUT-based ICC profiles are unsupported for display.");
            int start=UInt(entry[4..]),length=UInt(entry[8..]);
            if (start<132+count*12 || start>data.Length-length || length<8 ||
                !tags.TryAdd(id,data.AsMemory(start,length))) throw Invalid();
        }
        ReadOnlySpan<byte> Tag(string id) => tags.TryGetValue(id,out var tag) ? tag.Span : throw Invalid();
        Vector3D Column(string id)
        {
            var tag=Tag(id);
            if (tag.Length<20 || !tag.StartsWith("XYZ "u8)) throw Invalid();
            return new(Fixed(tag[8..]),Fixed(tag[12..]),Fixed(tag[16..]));
        }
        var r=Column("rXYZ");
        var g=Column("gXYZ");
        var b=Column("bXYZ");
        var matrix=new Matrix3D(r.X,r.Y,r.Z,0,g.X,g.Y,g.Z,0,b.X,b.Y,b.Z,0,0,0,0,1);
        if (Math.Abs(matrix.Determinant)<1e-8) throw Invalid();
        var curves=new[]{Curve(Tag("rTRC")),Curve(Tag("gTRC")),Curve(Tag("bTRC"))};
        string name="Embedded RGB";
        if (tags.TryGetValue("desc",out var desc)) name=Description(desc.Span) ?? name;
        return new(matrix,curves,name);
    }

    private static string? Description(ReadOnlySpan<byte> d)
    {
        string? text=null;
        if (d.Length>=12 && d.StartsWith("desc"u8) && UInt(d[8..]) is int n && n>1 && n<=d.Length-12)
            text=Encoding.ASCII.GetString(d.Slice(12,Math.Min(n,96)));
        if (d.Length>=28 && d.StartsWith("mluc"u8))
        {
            int length=UInt(d[20..]),start=UInt(d[24..]);
            if (start<=d.Length-length) text=Encoding.BigEndianUnicode.GetString(d.Slice(start,Math.Min(length,192)));
        }
        text=text?.TrimEnd('\0',' ');
        return string.IsNullOrEmpty(text) || text.Any(char.IsControl) ? null : text;
    }

    private static Func<double,double> Curve(ReadOnlySpan<byte> tag)
    {
        if (tag.Length<12) throw Invalid();
        if (tag.StartsWith("curv"u8))
        {
            int count=UInt(tag[8..]);
            if (count>65536 || tag.Length<12+2*count) throw Invalid();
            if (count==0) return x=>x;
            if (count==1)
            {
                double gamma=Short(tag[12..])/256d;
                if (gamma<=0) throw Invalid();
                return x=>Math.Pow(x,gamma);
            }
            var points=new double[count];
            for (int i=0;i<count;i++)
            {
                points[i]=Short(tag[(12+i*2)..])/65535d;
                if (i>0 && points[i]<points[i-1]) throw Invalid();
            }
            if (points[^1]<=points[0]) throw Invalid();
            return x=>{
                double t=x*(count-1);
                int i=Math.Min((int)t,count-2);
                return points[i]+(points[i+1]-points[i])*(t-i);
            };
        }
        if (!tag.StartsWith("para"u8)) throw Invalid();
        int type=Short(tag[8..]);
        int size=type switch { 0=>1,1=>3,2=>4,3=>5,4=>7,_=>throw Invalid() };
        if (tag.Length<12+4*size) throw Invalid();
        double[] p=[1,1,0,0,0,0,0];
        for (int i=0;i<size;i++) p[i]=Fixed(tag[(12+i*4)..]);
        if (p[0]<=0 || p[1]<=0) throw Invalid();
        double cut=type<=2 ? -p[2]/p[1] : p[4];
        double Evaluate(double x) => Math.Clamp(x>=cut
            ? Math.Pow(Math.Max(0,p[1]*x+p[2]),p[0])+(type==2 ? p[3] : p[5])
            : type==2 ? p[3] : p[3]*x+p[6],0,1);
        if (Evaluate(1)<=Evaluate(0) || (type>=3 && (p[3]<0 ||
            cut>0 && cut<=1 && Evaluate(cut)+1e-4<Evaluate(Math.BitDecrement(cut))))) throw Invalid();
        return Evaluate;
    }
}
