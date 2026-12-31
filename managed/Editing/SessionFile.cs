using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using CurveWarp.Geometry;
using CurveWarp.Imaging;

namespace CurveWarp.Editing;

public sealed class SessionLimitException(string message) : IOException(message);

public sealed record SessionDocument(Session State,int Selected=-1,Trace? Draft=null,Point? First=null,
    bool Drawing=false,bool Grid=false,bool Sources=false,bool Hidden=false,
    Interpolation Method=Interpolation.CatmullRom,bool AntiAlias=true,string? DraftName=null);

// A versioned data format. Only the two expected entries are read, in memory.
// File names in the manifest are labels and are never resolved as paths.
public sealed class SessionFile
{
    private const int Version=4, MaxData=8*1024*1024, MaxManifest=4096;
    private const int MaxRecords=512, MaxActive=64, MaxTraceParts=1024, MaxParts=16384;
    private sealed record Manifest(int Version,string OriginalName,int Width,int Height,int RasterWidth,
        int RasterHeight,string OriginalHash,string DataHash,string FeatureHash,string PreviewHash,double ErrorBound);
    private sealed record Configuration(GeometryChange[] Geometry,int[] Invisible,int? Selected,
        Trace? Draft,Point? First,bool Drawing,bool Grid,bool Sources,bool Hidden);
    // Keep the strict v1 payload intact. The v2 wrapper requires both sampling fields.
    private sealed record Correction(Configuration Editor,string Interpolation,bool AntiAlias);
    private sealed record CurveName(int Id,string Name);
    private sealed record NamedCorrection(Correction Correction,CurveName[] Names,string? DraftName);
    private readonly CurveName[] names;
    private readonly string? draftName;
    private static string MethodName(Interpolation method)=>method switch
    {
        Interpolation.CatmullRom=>"catmull-rom",
        Interpolation.Bilinear=>"bilinear",
        Interpolation.Mitchell=>"mitchell",
        Interpolation.Lanczos3=>"lanczos3",
        _=>throw new InvalidDataException("Unsupported interpolation method.")
    };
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
    private readonly Interpolation method;
    private readonly bool antiAlias;
    public bool UsesLegacyDefaults => manifest.Version==1;
    private SessionFile(Manifest header,Correction data,NamedCorrection? named)
    {
        names=named?.Names ?? [];
        draftName=named?.DraftName;
        manifest=header;
        config=data.Editor;
        antiAlias=data.AntiAlias;
        foreach (var candidate in Enum.GetValues<Interpolation>())
            if (MethodName(candidate)==data.Interpolation) { method=candidate; return; }
        throw new InvalidDataException("Unsupported interpolation method in this session.");
    }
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

    // Desktop calls this before publishing an edit. Do not serialize the session
    // or replay a solver on every pointer move. In v2 even 16,384 cubics with
    // eight 25-character doubles, JSON keys, knots and modes fit below 8 MiB.
    // Keep independent byte and structure checks on the actual file.
    public static bool CheckCapacity(Session state,Trace? draft=null)
    {
        if (state.Geometry.Count>MaxRecords || state.Features.Length>MaxActive)
            throw new SessionLimitException("Session limit reached. Save the current session before starting a new one.");
        int parts=draft?.Parts.Length ?? 0;
        int longest=parts;
        foreach (var item in state.Geometry)
        {
            int count=item.Trace?.Parts.Length ?? 0;
            parts+=count;
            longest=Math.Max(longest,count);
        }
        // A split records a parameter instead of its resulting trace.
        foreach (var feature in state.Features)
            longest=Math.Max(longest,feature.Path.Parts.Length);
        if (longest>MaxTraceParts || parts>MaxParts)
            throw new SessionLimitException("Session segment limit reached. Save the current session or simplify the trace.");
        return state.Geometry.Count>=MaxRecords-12 || state.Features.Length>=MaxActive-1 ||
            longest>=MaxTraceParts-8 || parts>=MaxParts-256;
    }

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
        var correction=new Correction(config,MethodName(document.Method),document.AntiAlias);
        var names=session.Features.Where(f=>f.Name!=null).Select(f=>new CurveName(f.Id,f.Name!)).ToArray();
        bool states=config.Geometry.Any(item=>item.Kind>=Change.Unbind);
        bool named=states || names.Length>0 || document.DraftName!=null;
        var data=named ? JsonSerializer.SerializeToUtf8Bytes(new NamedCorrection(correction,names,document.DraftName),Options)
            : JsonSerializer.SerializeToUtf8Bytes(correction,Options);
        Require(data.Length<=MaxData,"This session exceeds the size limit.");
        var header=new Manifest(states ? Version : named ? 3 : 2,Path.GetFileName(originalName),p.Width,p.Height,p.RasterWidth,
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
            var restored=verified.Restore(p,token);
            Require(restored.Method==document.Method && restored.AntiAlias==document.AntiAlias,
                "Could not verify saved rendering settings.");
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
                number.ValueKind==JsonValueKind.Number && number.TryGetInt32(out int version) && version is 1 or 2 or 3 or Version,
                "Unsupported Curve Warp session version. This build reads versions 1 through 3.");
        }
        var header=Parse<Manifest>(metadata);
        Require(header.Width>0 && header.Height>0 && header.RasterWidth is >0 and <=1024 &&
            header.RasterHeight is >0 and <=1024 && header.ErrorBound>=0 &&
            header.OriginalName.Length is >0 and <=255 && header.OriginalName is not ("." or "..") &&
            header.OriginalName.IndexOfAny(Path.GetInvalidFileNameChars())<0 &&
            header.OriginalHash.Length==64 && header.FeatureHash.Length==64 && header.PreviewHash.Length==64);
        var bytes=Entry("curves.json",MaxData);
        Require(Hash(bytes)==header.DataHash,"Session data is damaged.");
        var named=header.Version>=3 ? Parse<NamedCorrection>(bytes) : null;
        var data=header.Version==1
            ? new Correction(Parse<Configuration>(bytes),MethodName(Interpolation.CatmullRom),true)
            : named?.Correction ?? Parse<Correction>(bytes);
        var result=new SessionFile(header,data,named);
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
        Require(config.Geometry.Length<=MaxRecords && config.Invisible.Length<=MaxActive,"Too many session records.");
        int parts=0;
        double extent=16.0*Math.Max(Width,Height);
        void CheckTrace(Trace path)
        {
            Require(path.Parts.Length is >0 and <=MaxTraceParts && (parts+=path.Parts.Length)<=MaxParts,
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
        var active=new Dictionary<int,Change>();
        for (int n=0;n<config.Geometry.Length;n++)
        {
            var item=config.Geometry[n] ?? throw new InvalidDataException("Missing geometry record.");
            bool binding=item.Kind is Change.Binding or Change.Protection;
            Require((manifest.Version>=4 || item.Kind<Change.Unbind) && Enum.IsDefined(item.Kind) && (item.Trace!=null)==
                (binding || item.Kind is Change.Target or Change.Modes or Change.Refine));
            if (item.Trace!=null) CheckTrace(item.Trace);
            if (binding)
            {
                Require(item.Id==n+1 && item.Trace!.Knots.IsEmpty && active.Count<MaxActive,"Invalid curve ID or capture.");
                active.Add(item.Id,item.Kind);
            }
            else
            {
                Require(active.TryGetValue(item.Id,out var role),"Invalid curve reference.");
                bool allowed=item.Kind switch
                {
                    Change.Removal=>true,
                    Change.Unbind=>role!=Change.Unbind,
                    Change.Rebind or Change.Refine=>role==Change.Unbind,
                    Change.Unlock=>role==Change.Protection,
                    _=>role==Change.Binding
                };
                Require(allowed,"Invalid curve state.");
                if (item.Kind==Change.Refine) Require(item.Trace!.Knots.IsEmpty);
                if (item.Kind==Change.Removal) active.Remove(item.Id);
                if (item.Kind==Change.Unbind) active[item.Id]=Change.Unbind;
                if (item.Kind==Change.Conversion) active[item.Id]=Change.Protection;
                if (item.Kind is Change.Unlock or Change.Rebind) active[item.Id]=Change.Binding;
            }
            if (item.Kind==Change.Split) Require(item.Part is >=0 and <1024 && item.Value is >0 and <1);
            else Require(item.Part==null && (item.Value==null || item.Kind==Change.Radius && item.Value>0));
        }
        Require(config.Invisible.Distinct().Count()==config.Invisible.Length &&
            config.Invisible.All(active.ContainsKey) && (config.Selected==null || active.ContainsKey(config.Selected.Value)));
        Require(names.Length<=active.Count && names.All(n=>n!=null && active.ContainsKey(n.Id) &&
            n.Name!=null && Feature.ValidName(n.Name)) && names.DistinctBy(n=>n.Id).Count()==names.Length &&
            (draftName==null || config.Draft!=null && Feature.ValidName(draftName)),"Invalid curve names.");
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
                Require(item.Part<state.Features[i].Path.Parts.Length && state.Features[i].Path.Parts.Length<MaxTraceParts);
            state=item.Kind switch
            {
                Change.Binding or Change.Protection=>state.Bind(item.Trace!,item.Kind==Change.Protection,token),
                Change.Target=>state.SetTarget(i,item.Trace!,true,token),
                Change.Modes=>state.ReplayModes(i,item.Trace!,token),
                Change.Split=>state.Insert(i,item.Part!.Value,item.Value!.Value),
                Change.Reset=>state.Reset(i,token),
                Change.Radius=>state.SetRadius(i,item.Value,token),
                Change.Conversion=>state.Protect(i,token),
                Change.Unbind=>state.Unbind(i,token),
                Change.Refine=>state.Refine(i,item.Trace!),
                Change.Rebind=>state.Rebind(i,token),
                Change.Unlock=>state.Unlock(i,token),
                Change.Removal=>state.Delete(i,token),
                _=>throw new InvalidDataException("Unknown curve data.")
            };
            Require(state.Geometry.Count==count+1 && state.Geometry[^1].Kind==item.Kind,"Inconsistent curve data.");
        }
        foreach (var entry in names) state=state.Rename(Index(entry.Id),entry.Name);
        foreach (int id in config.Invisible) state=state.ToggleVisibility(Index(id));
        token.ThrowIfCancellationRequested();
        Require(state.ErrorBound==manifest.ErrorBound && FeatureHash(state)==manifest.FeatureHash &&
            Hash(state.Pixels)==manifest.PreviewHash,
            "This editor could not reproduce the saved correction. The current session was kept.");
        return new(state,config.Selected is int selected?Index(selected):-1,config.Draft,config.First,
            config.Drawing,config.Grid,config.Sources,config.Hidden,method,antiAlias,draftName);
    }
}
