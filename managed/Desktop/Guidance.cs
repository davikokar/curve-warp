using System.IO;
using CurveWarp.Deformation;

namespace CurveWarp.Desktop;

internal enum Work { Open,Load,Save,Export,Apply }

internal static class Guidance
{
    internal static string Edit(Exception error,bool currentOrder=false)
    {
        if (error is ConstraintConflictException conflict)
        {
            // Structural changes can renumber curves before the solve fails.
            var numbers=conflict.CurveNumbers;
            string where=currentOrder && numbers.Count>0
                ? (numbers.Count==1?"Curve ":"Curves ")+string.Join(", ",numbers)+" at this point. " : "";
            return where+(conflict.FixedEdge
                ? "The image edge is fixed. Keep the target on the border or move the source inward."
                : "Targets cannot be satisfied together. Align shared points, check protection or increase the radius.");
        }
        return error switch
        {
            CurveAccuracyException=>"Cannot match within half a preview pixel. Try a longer segment or a gentler bend.",
            OutOfMemoryException=>"Insufficient memory. Close other images or applications and retry.",
            _ when error.Message.StartsWith("Protection budget")=>"The protected curve would move too far. Reduce the target movement.",
            _ when error.Message.StartsWith("Foldover")=>"The image folds. Try a smaller move or leave more room near the fixed edges.",
            _=>error.Message
        };
    }

    internal static string Failure(Work work,Exception error)
    {
        var e=error.GetBaseException();
        string action=work switch
        {
            Work.Save=>"Session not saved. Edits retained.",
            Work.Export=>"Export failed. Edits retained.",
            Work.Apply=>"Apply failed. No output submitted.",
            Work.Load=>"Session not loaded. Current workspace unchanged.",
            _=>"Photo not opened. Current workspace unchanged."
        };
        bool writing=work is Work.Save or Work.Export;
        string reason=e switch
        {
            OutOfMemoryException or ConstraintConflictException or CurveAccuracyException=>Edit(e),
            _ when e.Message.Contains("memory",StringComparison.OrdinalIgnoreCase)=>
                e.Message+(e.Message.Contains("Close other")?"":" Free memory and retry."),
            UnauthorizedAccessException=>writing?"Choose a folder you can write to.":"Check read access to the file.",
            FileNotFoundException or DirectoryNotFoundException=>writing?
                "Choose an existing destination folder.":"Locate the original file and try again.",
            IOException when work==Work.Apply=>"Check the Photoshop connection. If disconnected, reopen the filter from Photoshop.",
            IOException when writing=>e.Message+" Check free space and choose a new file name.",
            _ when work==Work.Load=>e.Message+" Check the session and its unchanged original.",
            _ when work==Work.Open=>e.Message+" Try a supported RGB copy.",
            _=>Edit(e)
        };
        return action+" "+reason;
    }

    internal static string Monitor(Exception e,bool fallback) =>
        (fallback?"Using sRGB for the monitor. ":"Unmanaged display. ")+
        "Check the display profile. Export and Apply use source colors. "+e.GetBaseException().Message;
}
