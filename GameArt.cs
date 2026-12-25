using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace RealmLink
{
    // Read the icon resource directly from an installed application, without launching it.
    internal static class GameArt
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string file, int index, out IntPtr large, IntPtr small, uint count);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHDefExtractIcon(string file, int index, uint flags, out IntPtr large, IntPtr small, uint size);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        internal static BitmapSource Load(Product game)
        {
            if (game == null) return null;
            try
            {
                string folder = Path.Combine(game.Root, game.Folder);
                var files = Library.Executables(folder)
                    .Select(f => new FileInfo(f))
                    .OrderByDescending(exe => Priority(exe.Name))
                    .ThenByDescending(exe => exe.Length).Take(5);
                foreach (var file in files)
                {
                    if (Priority(file.Name) == 0) continue;
                    IntPtr icon = IntPtr.Zero;
                    try
                    {
                        Paths.RequireLocal(file.FullName);
                        // Request enough pixels for a 36 DIP icon on a high-DPI display.
                        if (SHDefExtractIcon(file.FullName, 0, 0, out icon, IntPtr.Zero, 96) != 0 || icon == IntPtr.Zero)
                        {
                            if (icon != IntPtr.Zero) DestroyIcon(icon);
                            icon = IntPtr.Zero;
                            if (ExtractIconEx(file.FullName, 0, out icon, IntPtr.Zero, 1) != 1 || icon == IntPtr.Zero) continue;
                        }
                        var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        image.Freeze();
                        return image;
                    }
                    finally { if (icon != IntPtr.Zero) DestroyIcon(icon); }
                }
            }
            catch (Exception) { /* Initials remain usable if an executable has no readable icon. */ }
            return null;
        }

        private static int Priority(string name)
        {
            string key = name.ToLowerInvariant();
            if (key.Contains("crash") || key.Contains("report") || key.Contains("install") ||
                key.Contains("helper") || key.Contains("error") || key.Contains("update")) return 0;
            if (key == "cod.exe" || key == "overwatch.exe" || key.StartsWith("wow", StringComparison.Ordinal)) return 3;
            return key.Contains("launcher") ? 1 : 2;
        }
    }
}
