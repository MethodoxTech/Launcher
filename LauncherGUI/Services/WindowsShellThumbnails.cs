using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;

namespace LauncherGUI.Services
{
    /// <summary>A picture as rows of premultiplied BGRA pixels, top row first.</summary>
    public sealed record PixelImage(int Width, int Height, byte[] Pixels);

    /// <summary>
    /// The pictures Explorer shows for a path - a photo's or a video's thumbnail, a PDF's first page, a program's icon - through IShellItemImageFactory. Shell thumbnail handlers expect a single-threaded apartment, so every request is served by one STA thread of this class's own.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static partial class WindowsShellThumbnails
    {
        #region Public
        /// <summary>The shell's picture of <paramref name="path"/> fitted in a <paramref name="size"/> square; null when the shell has none.</summary>
        public static Task<PixelImage?> GetAsync(string path, int size)
        {
            TaskCompletionSource<PixelImage?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            EnsureWorker();
            Requests.Add(() =>
            {
                try
                {
                    completion.SetResult(GetImage(path, size));
                }
                catch (Exception exception)
                {
                    completion.SetException(exception);
                }
            });
            return completion.Task;
        }
        #endregion

        #region Worker
        private static readonly BlockingCollection<Action> Requests = [];
        private static Thread? _worker;
        private static readonly object WorkerLock = new();
        private static void EnsureWorker()
        {
            lock (WorkerLock)
            {
                if (_worker != null)
                    return;
                _worker = new Thread(() =>
                {
                    foreach (Action request in Requests.GetConsumingEnumerable())
                        request();
                })
                {
                    IsBackground = true,
                    Name = "Shell thumbnails"
                };
                _worker.SetApartmentState(ApartmentState.STA);
                _worker.Start();
            }
        }
        #endregion

        #region Shell
        private static readonly StrategyBasedComWrappers Wrappers = new();
        private static readonly Guid ImageFactoryId = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");
        /// <summary>SIIGBF_RESIZETOFIT: a thumbnail where the item has one and its icon otherwise, scaled to fit.</summary>
        private const int ResizeToFit = 0x0;

        private static PixelImage? GetImage(string path, int size)
        {
            int created = SHCreateItemFromParsingName(Path.GetFullPath(path), IntPtr.Zero, in ImageFactoryId, out IntPtr pointer);
            if (created != 0 || pointer == IntPtr.Zero)
                return null;
            object wrapper = Wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.UniqueInstance);
            Marshal.Release(pointer);
            try
            {
                IShellItemImageFactory factory = (IShellItemImageFactory)wrapper;
                int result = factory.GetImage(new NativeSize { Width = size, Height = size }, ResizeToFit, out IntPtr bitmap);
                if (result != 0 || bitmap == IntPtr.Zero)
                    return null;
                try
                {
                    return ReadBitmap(bitmap);
                }
                finally
                {
                    DeleteObject(bitmap);
                }
            }
            finally
            {
                if (wrapper is ComObject comObject)
                    comObject.FinalRelease();
            }
        }

        private static PixelImage? ReadBitmap(IntPtr bitmap)
        {
            NativeBitmap header = default;
            if (GetObjectW(bitmap, Marshal.SizeOf<NativeBitmap>(), ref header) == 0 || header.Width <= 0 || header.Height <= 0)
                return null;
            int width = header.Width;
            int height = header.Height;
            BitmapInfoHeader info = new()
            {
                Size = Marshal.SizeOf<BitmapInfoHeader>(),
                Width = width,
                // A negative height asks for the top row first.
                Height = -height,
                Planes = 1,
                BitCount = 32,
                Compression = 0
            };
            byte[] pixels = new byte[width * height * 4];
            IntPtr screen = GetDC(IntPtr.Zero);
            try
            {
                int lines = GetDIBits(screen, bitmap, 0, (uint)height, pixels, ref info, 0);
                if (lines == 0)
                    return null;
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screen);
            }
            // A thumbnail of a picture without transparency comes back with every alpha at zero; it is opaque, not invisible.
            bool anyAlpha = false;
            for (int index = 3; index < pixels.Length; index += 4)
            {
                if (pixels[index] != 0)
                {
                    anyAlpha = true;
                    break;
                }
            }
            if (!anyAlpha)
            {
                for (int index = 3; index < pixels.Length; index += 4)
                    pixels[index] = 255;
            }
            return new PixelImage(width, height, pixels);
        }
        #endregion

        #region Interop
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeSize
        {
            public int Width;
            public int Height;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeBitmap
        {
            public int Type;
            public int Width;
            public int Height;
            public int WidthBytes;
            public ushort Planes;
            public ushort BitsPixel;
            public IntPtr Bits;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfoHeader
        {
            public int Size;
            public int Width;
            public int Height;
            public ushort Planes;
            public ushort BitCount;
            public uint Compression;
            public uint SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public uint ClrUsed;
            public uint ClrImportant;
        }

        [GeneratedComInterface]
        [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
        internal partial interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(NativeSize size, int flags, out IntPtr bitmap);
        }

        [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int SHCreateItemFromParsingName(string path, IntPtr bindContext, in Guid interfaceId, out IntPtr item);

        [LibraryImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool DeleteObject(IntPtr handle);

        [LibraryImport("gdi32.dll")]
        private static partial int GetObjectW(IntPtr handle, int size, ref NativeBitmap bitmap);

        [LibraryImport("gdi32.dll")]
        private static partial int GetDIBits(IntPtr deviceContext, IntPtr bitmap, uint start, uint lines, [Out] byte[] bits, ref BitmapInfoHeader info, uint usage);

        [LibraryImport("user32.dll")]
        private static partial IntPtr GetDC(IntPtr window);

        [LibraryImport("user32.dll")]
        private static partial int ReleaseDC(IntPtr window, IntPtr deviceContext);
        #endregion
    }
}
