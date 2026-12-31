using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GitVault;

// Ask Windows for the registered type icon without opening CAD or remote-only files.
public sealed class ShellIcons : IValueConverter
{
    static readonly Dictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);
    public static ImageSource? Folder => Icon("", true);

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is FileRow row ? (row.IsFolder ? Folder : Icon(Path.GetExtension(row.Name), false)) : null;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();

    static ImageSource? Icon(string extension, bool folder)
    {
        string key = folder ? "folder" : "file" + extension;
        if (Cache.TryGetValue(key, out var image)) return image;
        const uint icon = 0x100, small = 1, useAttributes = 0x10;
        if (SHGetFileInfoW(key, folder ? 0x10u : 0x80u, out var info,
                (uint)Marshal.SizeOf<ShellInfo>(), icon | small | useAttributes) == 0 || info.Handle == 0)
            return null;
        try {
            var bitmap = Imaging.CreateBitmapSourceFromHIcon(info.Handle, Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            bitmap.Freeze();
            return Cache[key] = bitmap;
        } finally { DestroyIcon(info.Handle); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShellInfo
    {
        public nint Handle;
        public int Index;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern nuint SHGetFileInfoW(string path, uint attributes, out ShellInfo info, uint size, uint flags);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(nint handle);
}
