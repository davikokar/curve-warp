using CurveWarp.Geometry;

namespace CurveWarp.Deformation;

// Distances and radii are original pixels. This plan depends only on the
// source samples, never on a transient target or the preview raster.
internal sealed class InfluencePlan
{
    internal readonly record struct Band(int Start,int Count,double Radius);
    private readonly record struct Pull(int Vertex,int Sample,double T,double Weight);
    private readonly List<Pull> pulls=new();
    private readonly double[] strength;
    private readonly double[] total;
    public readonly bool[] Pinned;
    private const double Preference=.1;

    internal static double Smooth(double t) => t>=1 ? 0 : (1-t)*(1-t)*(1+2*t);

    public InfluencePlan(ConformingMesh mesh,BendingSystem original,Point[] samples,
        List<Band> bands,bool localOnly,CancellationToken token)
    {
        Pinned=new bool[mesh.Count];
        strength=new double[mesh.Count];
        total=new double[mesh.Count];
        var reach=new double[mesh.Count];
        if (localOnly)
        {
            foreach (var f in mesh.Faces())
            {
                Edge(f.A,f.B);
                Edge(f.B,f.C);
                Edge(f.C,f.A);
            }
        }
        void Edge(int i,int j)
        {
            double d=(mesh.Vertex(i)-mesh.Vertex(j)).Length;
            reach[i]=Math.Max(reach[i],d);
            reach[j]=Math.Max(reach[j],d);
        }
        for (int v=0;v<mesh.Count;v++)
        {
            if ((v&63)==0) token.ThrowIfCancellationRequested();
            if (original.Index(v)<0) { Pinned[v]=true; continue; }
            var p=mesh.Vertex(v);
            bool inside=!localOnly;
            foreach (var band in bands)
            {
                int first=band.Start;
                double best=double.PositiveInfinity,t=0;
                int nearest=first;
                for (int i=first;i<first+band.Count-1;i++)
                {
                    var d=samples[i+1]-samples[i];
                    var q=p-samples[i];
                    double length2=d.X*d.X+d.Y*d.Y;
                    double u=length2==0?0:Math.Clamp((d.X*q.X+d.Y*q.Y)/length2,0,1);
                    var e=q-d*u;
                    double distance2=e.X*e.X+e.Y*e.Y;
                    if (distance2<best) (best,t,nearest)=(distance2,u,i);
                }
                double w=Smooth(Math.Sqrt(best)/band.Radius);
                if (w<=0) continue;
                // Every incident face of a free vertex must fit inside a
                // source sample's disc. This also covers the rounded caps.
                double distance=Math.Min((p-samples[nearest]).Length,(p-samples[nearest+1]).Length);
                if (distance+reach[v]<=band.Radius) inside=true;
                pulls.Add(new(v,nearest,t,w));
                total[v]+=w;
                strength[v]=Math.Max(strength[v],w);
            }
            Pinned[v]=!inside;
            // The preference fades at an overlap with an unrestricted field.
            strength[v]=Preference*(localOnly ? 1 : strength[v]);
        }
    }

    public void AddDiagonal(BendingSystem energy,Dictionary<int,double>[] rows)
    {
        for (int v=0;v<Pinned.Length;v++)
        {
            int i=energy.Index(v);
            if (i>=0) rows[i][i]+=strength[v];
        }
    }

    public void AddLoads(BendingSystem energy,Point[] source,Point[] target,Point[] rhs)
    {
        foreach (var pull in pulls)
        {
            int v=pull.Vertex,i=energy.Index(v),j=pull.Sample;
            if (i<0) continue;
            var d=(target[j]-source[j])*(1-pull.T)+(target[j+1]-source[j+1])*pull.T;
            rhs[i]+=d*(strength[v]*pull.Weight/Math.Max(1,total[v]));
        }
    }
}
