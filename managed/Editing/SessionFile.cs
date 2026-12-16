using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using CurveWarp.Geometry;

namespace CurveWarp.Editing;

public sealed record SessionDocument(Session State,int Selected=-1,Trace? Draft=null,Point? First=null,
    bool Drawing=false,bool Grid=false,bool Sources=false,bool Hidden=false);

// A versioned data format. Only the two expected entries are read, in memory.
// File names in the manifest are labels and are never resolved as paths.
public sealed class SessionFile
{
    private const int Version=1, MaxData=8*1024*1024, MaxManifest=4096;
    private sealed record Manifest(int Version,string OriginalName,int Width,int Height,int RasterWidth,
        int RasterHeight,string OriginalHash,string DataHash,string FeatureHash,string PreviewHash,double ErrorBound);
    private sealed record Configuration(GeometryChange[] Geometry,int[] Invisible,int? Selected,
        Trace? Draft,Point? First,bool Drawing,bool Grid,bool Sources,bool Hidden);
    private static readonly JsonSerializerOptions Options=new()
    {
        MaxDepth=20,IgnoreReadOnlyProperties=true,
        TypeInfoResolver=new DefaultJsonTypeInfoResolver
        {
            Modifiers={info=>
            {
                // Positional structs otherwise silently default missing
                // coordinates to zero. V1 writes even null fields explicitly.
                foreach (var property in info.Properties)
                    if (property.Set!=null) property.IsRequired=true;
            }}
        },
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,
        Converters={new JsonStringEnumConverter<Change>(allowIntegerValues:false),
            new JsonStringEnumConverter<Tangent>(allowIntegerValues:false)}
    };
    private readonly Manifest manifest;
    private readonly Configuration config;
    private SessionFile(Manifest header,Configuration data) => (manifest,config)=(header,data);
    public string OriginalName => manifest.OriginalName;
    public int Width => manifest.Width;
    public int Height => manifest.Height;
    private static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data));
    private static string FeatureHash(Session state) =>
        Hash(JsonSerializer.SerializeToUtf8Bytes(state.Features,Options));
    private static string Fingerprint(Photo photo) => photo.EncodedOriginal.IsDefaultOrEmpty
        ? Hash(photo.Original) : Hash(photo.EncodedOriginal.AsSpan());

    public bool Matches(Photo photo) => Width==photo.Width && Height==photo.Height &&
        manifest.RasterWidth==photo.RasterWidth && manifest.RasterHeight==photo.RasterHeight &&
        manifest.OriginalHash==Fingerprint(photo);

    private static void Require(bool valid,string message="Invalid Curve Warp session data.")
    {
        if (!valid) throw new InvalidDataException(message);
    }

    private static void CheckExtension(string path) =>
        Require(string.Equals(Path.GetExtension(path),".curvewarp",StringComparison.OrdinalIgnoreCase),
            "Choose a .curvewarp file.");

    public static void Save(string path,string originalName,SessionDocument document,
        CancellationToken token=default,bool replace=false)
    {
        token.ThrowIfCancellationRequested();
        CheckExtension(path);
        var session=document.State;
        var p=session.Photo;
        Require(document.Selected>=-1 && document.Selected<session.Features.Length);
        var config=new Configuration(session.Geometry.ToArray(),
            session.Features.Where(f=>!f.Visible).Select(f=>f.Id).ToArray(),
            document.Selected<0?null:session.Features[document.Selected].Id,document.Draft,
            document.First,document.Drawing,document.Grid,document.Sources,document.Hidden);
        var data=JsonSerializer.SerializeToUtf8Bytes(config,Options);
        Require(data.Length<=MaxData,"This session exceeds the v1 size limit.");
        var header=new Manifest(Version,Path.GetFileName(originalName),p.Width,p.Height,p.RasterWidth,
            p.RasterHeight,Fingerprint(p),Hash(data),FeatureHash(session),Hash(session.Pixels),session.ErrorBound);
        string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,Path.GetRandomFileName());
        using var file=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);
        try
        {
            using (var zip=new ZipArchive(file,ZipArchiveMode.Create,true))
            {
                using (var entry=zip.CreateEntry("manifest.json").Open())
                    JsonSerializer.Serialize(entry,header,Options);
                using var curves=zip.CreateEntry("curves.json").Open();
                curves.Write(data);
            }
            file.Flush(true);
            file.Position=0;
            var verified=Read(file);
            // Verify the serialized geometry against the live result before
            // replacing a previous save. No cached session is reused.
            verified.Restore(p,token);
            file.Dispose();
            token.ThrowIfCancellationRequested();
            File.Move(temp,path,replace);
        }
        catch
        {
            file.Dispose();
            File.Delete(temp);
            throw;
        }
    }

    public static SessionFile Open(string path)
    {
        CheckExtension(path);
        using var file=File.OpenRead(path);
        return Read(file);
    }

    private static SessionFile Read(Stream file)
    {
        Require(file.Length is >0 and <=MaxData+65536,"Invalid session archive size.");
        using var zip=new ZipArchive(file,ZipArchiveMode.Read,true);
        Require(zip.Entries.Count==2,"Unexpected or missing session entries.");
        byte[] Entry(string name,int limit)
        {
            var entry=zip.GetEntry(name) ?? throw new InvalidDataException("Missing "+name);
            Require(entry.Length>0 && entry.Length<=limit,"Invalid session entry size.");
            using var input=entry.Open();
            var bytes=new byte[(int)entry.Length];
            input.ReadExactly(bytes);
            Require(input.ReadByte()==-1,"Unexpected session data.");
            return bytes;
        }
        var metadata=Entry("manifest.json",MaxManifest);
        using (var json=JsonDocument.Parse(metadata,new JsonDocumentOptions { MaxDepth=20 }))
        {
            var root=json.RootElement;
            Require(root.ValueKind==JsonValueKind.Object && root.TryGetProperty("Version",out var number) &&
                number.ValueKind==JsonValueKind.Number && number.TryGetInt32(out int version) && version==Version,
                "Unsupported Curve Warp session version. This build reads version 1.");
        }
        var header=Parse<Manifest>(metadata);
        Require(header.Width>0 && header.Height>0 && header.RasterWidth is >0 and <=1024 &&
            header.RasterHeight is >0 and <=1024 && header.ErrorBound>=0 &&
            header.OriginalName.Length is >0 and <=255 && header.OriginalName is not ("." or "..") &&
            header.OriginalName.IndexOfAny(Path.GetInvalidFileNameChars())<0 &&
            header.OriginalHash.Length==64 && header.FeatureHash.Length==64 && header.PreviewHash.Length==64);
        var bytes=Entry("curves.json",MaxData);
        Require(Hash(bytes)==header.DataHash,"Session geometry is damaged.");
        var data=Parse<Configuration>(bytes);
        var result=new SessionFile(header,data);
        result.Validate();
        return result;
    }

    private static T Parse<T>(byte[] bytes) where T:class
    {
        try
        {
            var reader=new Utf8JsonReader(bytes,new JsonReaderOptions { MaxDepth=Options.MaxDepth });
            var names=new Stack<HashSet<string>>();
            while (reader.Read())
            {
                if (reader.TokenType==JsonTokenType.StartObject) names.Push(new());
                if (reader.TokenType==JsonTokenType.EndObject) names.Pop();
                if (reader.TokenType==JsonTokenType.PropertyName)
                    Require(names.Peek().Add(reader.GetString()!),"Duplicate session field.");
                if (reader.TokenType==JsonTokenType.Number)
                    Require(reader.TryGetDouble(out double value) && double.IsFinite(value),"Nonfinite session number.");
            }
            return JsonSerializer.Deserialize<T>(bytes,Options) ?? throw new InvalidDataException("Empty session.");
        }
        catch (JsonException ex) { throw new InvalidDataException("Malformed session JSON.",ex); }
    }

    private void Validate()
    {
        Require(config.Geometry.Length<=512 && config.Invisible.Length<=64,"Too many session records.");
        int parts=0;
        double extent=16.0*Math.Max(Width,Height);
        void CheckTrace(Trace path)
        {
            Require(path.Parts.Length is >0 and <=1024 && (parts+=path.Parts.Length)<=16384,
                "Too many curve segments.");
            Require(path.Modes.IsEmpty || path.Modes.Length==path.Parts.Length+1 &&
                path.Modes.All(m=>Enum.IsDefined(m)));
            Require(path.Knots.IsEmpty || path.Knots.Length==path.Parts.Length+1 &&
                path.Knots[0]==0 && path.Knots[^1]<=1024);
            for (int i=0;i<path.Parts.Length;i++)
            {
                var c=path.Parts[i];
                Require(i==0 || path.Parts[i-1].D==c.A,"Disconnected path.");
                Require(path.Knot(i+1)-path.Knot(i)>1e-10);
                Require(c.A.Length<=extent && c.B.Length<=extent && c.C.Length<=extent && c.D.Length<=extent);
            }
        }
        var active=new Dictionary<int,bool>();
        for (int n=0;n<config.Geometry.Length;n++)
        {
            var item=config.Geometry[n] ?? throw new InvalidDataException("Missing geometry record.");
            bool binding=item.Kind is Change.Binding or Change.Protection;
            Require(Enum.IsDefined(item.Kind) && (item.Trace!=null)==
                (binding || item.Kind is Change.Target or Change.Modes));
            if (item.Trace!=null) CheckTrace(item.Trace);
            if (binding)
            {
                Require(item.Id==n+1 && item.Trace!.Knots.IsEmpty && active.Count<64,"Invalid curve ID or capture.");
                active.Add(item.Id,item.Kind==Change.Protection);
            }
            else
            {
                Require(active.TryGetValue(item.Id,out bool guard) && (!guard || item.Kind==Change.Removal),
                    "Invalid curve reference.");
                if (item.Kind==Change.Removal) active.Remove(item.Id);
                if (item.Kind==Change.Conversion) active[item.Id]=true;
            }
            if (item.Kind==Change.Split) Require(item.Part is >=0 and <1024 && item.Value is >0 and <1);
            else Require(item.Part==null && (item.Value==null || item.Kind==Change.Radius && item.Value>0));
        }
        Require(config.Invisible.Distinct().Count()==config.Invisible.Length &&
            config.Invisible.All(active.ContainsKey) && (config.Selected==null || active.ContainsKey(config.Selected.Value)));
        if (config.Draft!=null) CheckTrace(config.Draft);
        if (config.Drawing && config.Draft!=null)
            Require(config.Draft.Knots.IsEmpty && config.Draft.Modes.IsEmpty &&
                config.First==config.Draft.Parts[0].A);
        Require(config.First==null || config.First.Value.Length<=extent);
        Require(config.Selected==null || !config.Drawing && config.Draft==null);
        Require(config.Draft==null || config.First!=null);
        Require(config.Drawing || config.Draft!=null || config.First==null);
    }

    public SessionDocument Restore(Photo photo,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        Require(Matches(photo),"This photograph does not match the original. Choose the unchanged original file.");
        var state=new Session(photo);
        int Index(int id)
        {
            for (int i=0;i<state.Features.Length;i++)
                if (state.Features[i].Id==id) return i;
            return -1;
        }
        foreach (var item in config.Geometry)
        {
            token.ThrowIfCancellationRequested();
            int i=Index(item.Id);
            int count=state.Geometry.Count;
            if (item.Kind==Change.Split)
                Require(item.Part<state.Features[i].Path.Parts.Length && state.Features[i].Path.Parts.Length<1024);
            state=item.Kind switch
            {
                Change.Binding or Change.Protection=>state.Bind(item.Trace!,item.Kind==Change.Protection,token),
                Change.Target=>state.SetTarget(i,item.Trace!,true,token),
                Change.Modes=>state.Edit(i,item.Trace!,token),
                Change.Split=>state.Insert(i,item.Part!.Value,item.Value!.Value),
                Change.Reset=>state.Reset(i,token),
                Change.Radius=>state.SetRadius(i,item.Value,token),
                Change.Conversion=>state.Protect(i,token),
                Change.Removal=>state.Delete(i,token),
                _=>throw new InvalidDataException("Unknown curve data.")
            };
            Require(state.Geometry.Count==count+1 && state.Geometry[^1].Kind==item.Kind,"Inconsistent curve data.");
        }
        foreach (int id in config.Invisible) state=state.ToggleVisibility(Index(id));
        token.ThrowIfCancellationRequested();
        Require(state.ErrorBound==manifest.ErrorBound && FeatureHash(state)==manifest.FeatureHash &&
            Hash(state.Pixels)==manifest.PreviewHash,
            "This editor could not reproduce the saved correction. The current session was kept.");
        return new(state,config.Selected is int selected?Index(selected):-1,config.Draft,config.First,
            config.Drawing,config.Grid,config.Sources,config.Hidden);
    }
}
