using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using CurveWarp.Editing;
using CurveWarp.Imaging;
using Microsoft.Win32.SafeHandles;

namespace CurveWarp.Desktop;

public partial class Editor
{
    private Stream? applyPipe;
    private byte[]? applyTarget;
    private uint attempt;
    internal byte[]? CompletedOutput { get; private set; }

    private string? ApplyBlockedReason =>
        applyPipe==null || capture==null || CompletedOutput!=null ? "No Photoshop output is available." :
        RadiusPending ? RadiusHint :
        Canvas.Invalid ? "Correct the rejected geometry or press Esc to return to a valid edit." :
        Canvas.Compare ? "Release the original comparison to apply the correction." :
        !Idle ? "Finish the current operation before applying." :
        Canvas.References!=null ? "Confirm the reference line with Enter or cancel with Esc." :
        drawing && Canvas.First!=null ? "Finish the trace with Enter, then bind it or protect it." :
        Canvas.Draft!=null || Canvas.First!=null ? "Bind or protect the trace, or discard it with Esc." :
        State is not { Map.Identity:false } ? "Bind a curve and move or straighten its target to change the photo." :
        drawing ? "Finish drawing or press Esc before applying." : null;

    private bool CanApply => ApplyBlockedReason==null;

    internal void EnableApply(Stream pipe,byte[] target,bool extended=false,bool layers=false)
    {
        if (capture==null || inspectionOnly) throw new InvalidOperationException();
        applyPipe=pipe;
        applyTarget=target;
        string destination=capture.Photo.HasAlpha ? "Active layer with transparency" : "Background";
        string protocol=layers ? "M6e" : extended ? "M6d.4" : "M6d.3";
        Title=$"Curve Warp M9.3.1 — Photoshop · {destination} · {capture.Photo.Width} × {capture.Photo.Height} px · {capture.Photo.Format} · {protocol} host";
        MethodPicker.ToolTip="Used at 100% and above and when applying to Photoshop. The fast preview stays bilinear.";
        AntiAlias.ToolTip="Reduce moiré at 100% and above and when applying to Photoshop.";
        HostApply.Click+=async (_,_)=>await ApplyToHost();
        Refresh("Bind a curve and move its target to enable Apply. Discard returns without changes.");
    }

    internal async Task ApplyToHost()
    {
        if (!CanApply || State is not { } state || capture==null || applyPipe==null || applyTarget==null) return;
        var method=Method;
        bool aa=AntiAlias.IsChecked==true;
        var prep=PendingPreparation;
        StopPreparation();
        await RunSessionWork(Work.Apply,"Checking full-resolution correction…",async token=>
        {
            await Task.WhenAll(Pending,InspectionPending,prep ?? Task.CompletedTask).WaitAsync(token);
            token.ThrowIfCancellationRequested();
            // The private pipe orders attempts, including cancelled ones. Only a completed
            // attempt can publish its descriptor and digest after the window closes.
            var target=(byte[])applyTarget.Clone();
            BitConverter.TryWriteBytes(target.AsSpan(40),checked(++attempt));
            await applyPipe.WriteAsync("B"u8.ToArray());
            IProgress<int> progress=new Progress<int>(percent=>{
                if (sessionWork?.Token==token && !token.IsCancellationRequested)
                    Status.Text=$"Rendering for Photoshop · {percent}% · Esc cancels";
            });
            var packet=await Task.Run(()=>HostRender.Write(capture,state,target,method,aa,
                PhotoExport.Available(),progress.Report,token),token);
            token.ThrowIfCancellationRequested();
            if (State!=state || Canvas.Invalid || Method!=method || AntiAlias.IsChecked!=aa)
                throw new InvalidOperationException("The edit changed. Review it and apply again.");
            CompletedOutput=packet;
            return "Returning the correction to Photoshop…";
        },cancelLabel:"Cancel render");
        if (CompletedOutput!=null) Close();
    }
}

internal static class HostRender
{
    internal static byte[] Write(RgbCapture capture,Session state,byte[] target,Interpolation method,
        bool antiAlias,long available,Action<int> progress,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var photo=capture.Photo;
        int w=photo.Width,h=photo.Height;
        if (state.Photo!=photo || state.Map.Identity || target.Length!=48 ||
            BitConverter.ToInt32(target,24)!=w || BitConverter.ToInt32(target,28)!=h ||
            BitConverter.ToInt32(target,32)!=w*photo.Channels*(photo.Depth/8) || BitConverter.ToInt32(target,36)!=capture.ByteCount ||
            BitConverter.ToUInt32(target,40)==0 || BitConverter.ToInt32(target,44)!=photo.Depth*photo.Channels)
            throw new InvalidDataException("Invalid Photoshop render request.");
        PhotoExport.CheckMemory(w,h,available,photo.Depth,alpha:photo.HasAlpha,cached:true);
        state.ValidateFinal(token);
        // Borrow the process-owned handle across retries. The last writer exits
        // before Photoshop reads the mapping. Each attempt starts at row zero.
        using var handle=new SafeFileHandle((nint)BitConverter.ToInt64(target,16),false);
        var address=RgbCapture.MapViewOfFile(handle,2,0,0,(nuint)capture.ByteCount);
        if (address==0) throw new IOException("Cannot map Photoshop output.");
        try
        {
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            int rows=PhotoExport.StripRows(w,h,photo.Depth,photo.HasAlpha);
            var strip=new byte[checked(w*rows*photo.Channels*(photo.Depth/8))];
            var band=photo.Depth==16 ? new ushort[w*rows*photo.Channels] : null;
            int written=0;
            for (int top=0;top<h;top+=rows)
            {
                token.ThrowIfCancellationRequested();
                int height=Math.Min(rows,h-top),count=height*w*photo.Channels;
                if (band==null)
                {
                    PhotoExport.RenderStrip(state,capture.Pixels,strip,top,height,method,antiAlias,token);
                    if (photo.HasAlpha) RgbCapture.SwapRedBlue(strip.AsSpan(0,count));
                }
                else
                {
                    PhotoExport.RenderStrip(state,(ushort[])capture.Samples,band,top,height,method,antiAlias,token);
                    var host=MemoryMarshal.Cast<byte,ushort>(strip.AsSpan());
                    for (int i=0;i<count;i++) host[i]=RgbCapture.Pack(band[i]);
                    count*=2;
                }
                hash.AppendData(strip,0,count);
                Marshal.Copy(strip,0,address+written,count);
                written+=count;
                progress((int)(100L*written/capture.ByteCount));
            }
            token.ThrowIfCancellationRequested();
            if (written!=capture.ByteCount) throw new InvalidDataException("Incomplete Photoshop render.");
            var packet=new byte[81];
            packet[0]=(byte)'P';
            target.CopyTo(packet,1);
            hash.GetHashAndReset().CopyTo(packet,49);
            return packet;
        }
        finally { RgbCapture.UnmapViewOfFile(address); }
    }
}
