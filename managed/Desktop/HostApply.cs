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

    private bool CanApply => applyPipe!=null && capture!=null && CompletedOutput==null &&
        !loading && !busy && !drawing && drag==null && pan==null && referenceDrag<0 &&
        !Canvas.Invalid && !Canvas.Compare && Canvas.Draft==null && Canvas.First==null &&
        Canvas.References==null && State is { Map.Identity:false } && Radius.Text==CurrentRadius;

    internal void EnableApply(Stream pipe,byte[] target)
    {
        if (capture==null || inspectionOnly) throw new InvalidOperationException();
        applyPipe=pipe;
        applyTarget=target;
        Title=$"Curve Warp — Photoshop · {capture.Photo.Width} × {capture.Photo.Height} px · RGB8 · M6d.3";
        HostApply.ToolTip="Apply the full-resolution correction to the background in Photoshop.";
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
        Discard.Content="Cancel render";
        await RunSessionWork("Checking full-resolution correction…",async token=>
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
        });
        Discard.Content="Cancel edit";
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
            BitConverter.ToInt32(target,32)!=w*3 || BitConverter.ToInt32(target,36)!=capture.Pixels.Length ||
            BitConverter.ToUInt32(target,40)==0 || BitConverter.ToInt32(target,44)!=24)
            throw new InvalidDataException("Invalid Photoshop render request.");
        PhotoExport.CheckMemory(w,h,available,cached:true);
        state.ValidateFinal(token);
        // Borrow the process-owned handle across retries. The last writer exits
        // before Photoshop reads the mapping. Each attempt starts at row zero.
        using var handle=new SafeFileHandle((nint)BitConverter.ToInt64(target,16),false);
        var address=RgbCapture.MapViewOfFile(handle,2,0,0,(nuint)capture.Pixels.Length);
        if (address==0) throw new IOException("Cannot map Photoshop output.");
        try
        {
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            int rows=PhotoExport.StripRows(w,h,8,false);
            var strip=new byte[checked(w*rows*3)];
            int written=0;
            for (int top=0;top<h;top+=rows)
            {
                token.ThrowIfCancellationRequested();
                int height=Math.Min(rows,h-top),count=height*w*3;
                PhotoExport.RenderStrip(state,capture.Pixels,strip,top,height,method,antiAlias,token);
                hash.AppendData(strip,0,count);
                Marshal.Copy(strip,0,address+written,count);
                written+=count;
                progress((int)(100L*written/capture.Pixels.Length));
            }
            token.ThrowIfCancellationRequested();
            if (written!=capture.Pixels.Length) throw new InvalidDataException("Incomplete Photoshop render.");
            var packet=new byte[81];
            packet[0]=(byte)'P';
            target.CopyTo(packet,1);
            hash.GetHashAndReset().CopyTo(packet,49);
            return packet;
        }
        finally { RgbCapture.UnmapViewOfFile(address); }
    }
}
