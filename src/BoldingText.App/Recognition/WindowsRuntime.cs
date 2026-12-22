using System.Runtime.InteropServices;

namespace BoldingText.App.Recognition;

/// <summary>
/// Calls into the parts of Windows that text recognition needs. .NET has no built-in way for this, and Microsoft's
/// package for it is not open source and would add 24 MB to the app. So the few functions are called by their position
/// in the interface. Positions and identifiers come from the metadata of the Windows SDK (10.0.17763) and never change.
/// </summary>
internal static unsafe class WindowsRuntime
{
    private const int MultiThreaded = 1;

    /// <summary>Every interface starts with three functions of COM and three of Windows Runtime.</summary>
    private const int FirstOwnFunction = 6;

    /// <summary>An object of Windows. Released when disposed.</summary>
    internal sealed class Reference(nint pointer) : IDisposable
    {
        private nint _pointer = pointer;

        /// <exception cref="ObjectDisposedException">It has been released already.</exception>
        public nint Pointer => _pointer != 0 ? _pointer : throw new ObjectDisposedException(nameof(Reference));

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _pointer, 0) is not 0 and var pointer)
            {
                Marshal.Release(pointer);
            }
        }
    }

    /// <summary>Prepares the current thread. It is no error if another mode was chosen before.</summary>
    public static void Initialize() => _ = RoInitialize(MultiThreaded);

    /// <summary>Gets the functions of a class that need no object.</summary>
    public static Reference GetFactory(string className, Guid interfaceId)
    {
        Marshal.ThrowExceptionForHR(WindowsCreateString(className, className.Length, out var name));
        try
        {
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(name, in interfaceId, out var factory));
            return new Reference(factory);
        }
        finally
        {
            _ = WindowsDeleteString(name);
        }
    }

    public static Reference As(Reference source, Guid interfaceId)
    {
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(source.Pointer, in interfaceId, out var result));
        GC.KeepAlive(source);
        return new Reference(result);
    }

    /// <summary>Reads an object; null if there is none.</summary>
    /// <param name="source">The object to ask.</param>
    /// <param name="index">Position of the function in the interface, counted from 0.</param>
    public static Reference? GetObject(Reference source, int index)
    {
        nint result;
        var function = (delegate* unmanaged[Stdcall]<nint, nint*, int>)Find(source, index);
        Marshal.ThrowExceptionForHR(function(source.Pointer, &result));
        GC.KeepAlive(source);
        return result == 0 ? null : new Reference(result);
    }

    /// <summary>Reads a value; <typeparamref name="T"/> has to be exactly what the function writes.</summary>
    public static T GetValue<T>(Reference source, int index)
        where T : unmanaged
    {
        T result;
        var function = (delegate* unmanaged[Stdcall]<nint, T*, int>)Find(source, index);
        Marshal.ThrowExceptionForHR(function(source.Pointer, &result));
        GC.KeepAlive(source);
        return result;
    }

    public static string GetText(Reference source, int index)
    {
        var text = GetValue<nint>(source, index);
        try
        {
            var characters = WindowsGetStringRawBuffer(text, out var length);
            return length == 0 ? string.Empty : new string((char*)characters, 0, (int)length);
        }
        finally
        {
            _ = WindowsDeleteString(text);
        }
    }

    /// <summary>Calls a function that takes a number and returns an object.</summary>
    public static Reference? GetObject(Reference source, int index, uint argument)
    {
        nint result;
        var function = (delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Find(source, index);
        Marshal.ThrowExceptionForHR(function(source.Pointer, argument, &result));
        GC.KeepAlive(source);
        return result == 0 ? null : new Reference(result);
    }

    /// <summary>Calls a function that takes an object and returns another.</summary>
    public static Reference? GetObject(Reference source, int index, Reference argument)
    {
        nint result;
        var function = (delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Find(source, index);
        Marshal.ThrowExceptionForHR(function(source.Pointer, argument.Pointer, &result));
        GC.KeepAlive(source);
        GC.KeepAlive(argument);
        return result == 0 ? null : new Reference(result);
    }

    public static void SetValue(Reference source, int index, uint value)
    {
        var function = (delegate* unmanaged[Stdcall]<nint, uint, int>)Find(source, index);
        Marshal.ThrowExceptionForHR(function(source.Pointer, value));
        GC.KeepAlive(source);
    }

    /// <summary>Ends an operation nobody waits for any more: IAsyncInfo.Cancel.</summary>
    public static void Cancel(Reference info)
    {
        var function = (delegate* unmanaged[Stdcall]<nint, int>)Find(info, 3);
        _ = function(info.Pointer);
        GC.KeepAlive(info);
    }

    /// <summary>The elements of an IVectorView.</summary>
    public static IEnumerable<Reference> GetItems(Reference list)
    {
        const int getAt = 0;
        const int getSize = 1;
        var count = GetValue<uint>(list, getSize);
        for (var i = 0u; i < count; i++)
        {
            if (GetObject(list, getAt, i) is { } item)
            {
                yield return item;
            }
        }
    }

    /// <summary>A picture that Windows can work with: ISoftwareBitmapStatics.CreateCopyFromBuffer.</summary>
    public static Reference CreateBitmap(byte[] pixels, int width, int height)
    {
        const int bgra8 = 87;
        const int createCopyFromBuffer = 3;
        using var bufferFactory = GetFactory(
            "Windows.Storage.Streams.Buffer", new Guid("71af914d-c10f-484b-bc50-14bc623b3a27"));
        using var buffer = GetObject(bufferFactory, 0, (uint)pixels.Length) ?? throw new InvalidOperationException();
        SetValue(buffer, 2, (uint)pixels.Length);

        // IBufferByteAccess is plain COM: its only function comes directly after the first three.
        using (var access = As(buffer, new Guid("905a0fef-bc53-11df-8c49-001e4fc686da")))
        {
            nint bytes;
            var getBytes = (delegate* unmanaged[Stdcall]<nint, nint*, int>)(*(void***)access.Pointer)[3];
            Marshal.ThrowExceptionForHR(getBytes(access.Pointer, &bytes));
            Marshal.Copy(pixels, 0, bytes, pixels.Length);
        }

        using var bitmaps = GetFactory(
            "Windows.Graphics.Imaging.SoftwareBitmap", new Guid("df0385db-672f-4a9d-806e-c2442f343e86"));
        nint bitmap;
        var create = (delegate* unmanaged[Stdcall]<nint, nint, int, int, int, nint*, int>)Find(bitmaps, createCopyFromBuffer);
        Marshal.ThrowExceptionForHR(create(bitmaps.Pointer, buffer.Pointer, bgra8, width, height, &bitmap));
        return new Reference(bitmap);
    }

    private static void* Find(Reference source, int index) => (*(void***)source.Pointer)[FirstOwnFunction + index];

    [DllImport("combase.dll")]
    private static extern int RoInitialize(int mode);

    [DllImport("combase.dll")]
    private static extern int RoGetActivationFactory(nint className, in Guid interfaceId, out nint factory);

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string text, int length, out nint result);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(nint text);

    [DllImport("combase.dll")]
    private static extern nint WindowsGetStringRawBuffer(nint text, out uint length);
}
