using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BridgeOne;

/// <summary>
/// Das echte Logo einer installierten App, so wie Windows es im Startmenü zeigt. BridgeOne liefert selbst keine fremden Logos mit.
/// Tile: Das Bild ist schon eine fertige Kachel. Light: Das Zeichen ist hell und braucht einen dunklen Grund.
/// </summary>
sealed record AppLogo(ImageSource Image, bool Tile, bool Light)
{
    public static readonly AppLogo? Claude = Load(@"shell:AppsFolder\Claude_pzs8sxrjxfjjc!Claude", ClaudeApp.ClassicExe);
    public static readonly AppLogo? ChatGpt = Load(@"shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App", @"shell:AppsFolder\OpenAI.ChatGPT-Desktop_2p2nqsd0c76g0!ChatGPT");

    const int Size = 256;

    static AppLogo? Load(params string[] sources)
    {
        foreach (var source in sources)
            try { if (Read(source) is { } logo) return logo; }
            catch (Exception e) when (e is COMException or ArgumentException or InvalidCastException) { }
        return null; // App nicht installiert: Das Fenster zeigt ein neutrales Symbol
    }

    static AppLogo? Read(string source)
    {
        var id = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(source, 0, ref id, out var item) != 0) return null;
        if (item.GetImage(new Extent { Width = Size, Height = Size }, 4 /* nur das Symbol, keine Vorschau */, out var bitmap) != 0) return null;
        var pixels = new byte[Size * Size * 4];
        var screen = GetDC(0);
        try
        {
            var info = new BitmapInfo { HeaderSize = 40, Width = Size, Height = -Size, Planes = 1, Bits = 32 };
            if (GetDIBits(screen, bitmap, 0, Size, pixels, ref info, 0) != Size) return null;
        }
        finally { ReleaseDC(0, screen); DeleteObject(bitmap); }

        long light = 0, alpha = 0;
        for (var i = 0; i < pixels.Length; i += 4) { light += pixels[i] + pixels[i + 1] + pixels[i + 2]; alpha += pixels[i + 3]; } // Farben sind schon mit Alpha gewichtet
        if (alpha == 0) return null;
        // Eine Kachel füllt die Mitte aller vier Ränder aus, ein freistehendes Zeichen nicht.
        bool Solid(int x, int y) => pixels[(y * Size + x) * 4 + 3] > 200;
        var tile = Solid(Size / 4, 4) && Solid(Size * 3 / 4, 4) && Solid(4, Size / 4) && Solid(Size - 5, Size * 3 / 4) && Solid(Size / 4, Size - 5);
        var image = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Pbgra32, null, pixels, Size * 4);
        image.Freeze();
        return new AppLogo(image, tile, light > alpha * 3 / 2);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(Extent size, int flags, out nint bitmap); }

    [StructLayout(LayoutKind.Sequential)] struct Extent { public int Width, Height; }
    [StructLayout(LayoutKind.Sequential)] struct BitmapInfo { public int HeaderSize, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important, Color; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint context, ref Guid id, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
    [DllImport("user32.dll")] static extern nint GetDC(nint window);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte[] bits, ref BitmapInfo info, uint usage);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint handle);
}
