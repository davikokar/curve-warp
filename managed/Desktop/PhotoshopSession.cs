using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32.SafeHandles;

namespace CurveWarp.Desktop;

internal static class PhotoshopSession
{
    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe,out uint pid);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window,out uint pid);

    internal static async void Run(Application app,string[] args)
    {
        try
        {
            if (args.Length!=3 || !Guid.TryParseExact(args[1],"B",out var id) ||
                !uint.TryParse(args[2],out uint host) || host==0) throw new InvalidDataException();
            using var pipe=new NamedPipeClientStream(".","CurveWarp-"+id.ToString("B"),
                PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification);
            using var startup=new CancellationTokenSource(TimeSpan.FromSeconds(12));
            await pipe.ConnectAsync(10000,startup.Token);
            if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle,out uint server) || server!=host)
                throw new InvalidDataException();

            // CW02 appends a read-only capture descriptor to the CW01 layout.
            byte[] data=new byte[32];
            await pipe.ReadExactlyAsync(data,startup.Token);
            int width=BitConverter.ToInt32(data,4),height=BitConverter.ToInt32(data,8);
            int planes=BitConverter.ToInt32(data,12),depth=BitConverter.ToInt32(data,16);
            nint owner=(nint)BitConverter.ToInt64(data,24);
            bool capture=data.AsSpan(0,4).SequenceEqual("CW02"u8);
            if ((!capture && !data.AsSpan(0,4).SequenceEqual("CW01"u8)) || width<=0 || height<=0 ||
                planes is <1 or >32767 || depth is not (8 or 16) || BitConverter.ToUInt32(data,20)!=host ||
                GetWindowThreadProcessId(owner,out uint pid)==0 || pid!=host)
                throw new InvalidDataException();

            Editor editor;
            if (capture)
            {
                if (planes!=3 || depth!=8) throw new InvalidDataException();
                byte[] descriptor=new byte[56];
                await pipe.ReadExactlyAsync(descriptor,startup.Token);
                var input=await Task.Run(()=>RgbCapture.Read(width,height,descriptor,startup.Token),startup.Token);
                editor=new Editor(input);
            }
            else editor=new Editor($"{width} × {height} px · {planes} active channels · {depth} bits/channel");
            new WindowInteropHelper(editor).Owner=owner;
            var closed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            editor.Closed+=(_,_)=>closed.TrySetResult();
            editor.Show();
            editor.Activate();
            await pipe.WriteAsync(capture ? "CW02R"u8.ToArray() : "CW01R"u8.ToArray(),startup.Token);
            byte[] command=new byte[1];
            var incoming=pipe.ReadAsync(command.AsMemory()).AsTask();
            if (await Task.WhenAny(closed.Task,incoming)==incoming)
            {
                if (await incoming!=1 || command[0]!='X') throw new InvalidDataException();
                if (editor.IsVisible) editor.Close();
            }
            await pipe.WriteAsync("C"u8.ToArray());
            app.Shutdown(0);
        }
        catch (Exception error)
        {
            // The native owner reports the failure. Never fall back to standalone editing.
            app.Shutdown(error.HResult==0 ? 1 : error.HResult);
        }
    }
}
