using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MoonUI.Core.Interop;

namespace MoonUI.Services;

public static class WindowsIconService
{
    private const int MaxCacheEntries = 250;
    private static readonly ConcurrentDictionary<string, ImageSource> ExtensionCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, ImageSource> ExactPathCache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? GetIcon(string path, SearchItemKind kind)
    {
        try
        {
            if (kind == SearchItemKind.Calendar)
            {
                return ExtensionCache.GetOrAdd("__calendar__", _ => ExtractLegacyIcon("calendar.ics", NativeMethods.FileAttributeNormal, useAttributes: true)!);
            }

            if (kind == SearchItemKind.Calculator)
            {
                return ExtensionCache.GetOrAdd("__calculator__", _ => CreateCalculatorIcon());
            }

            if (kind == SearchItemKind.Url)
            {
                return ExtensionCache.GetOrAdd("__url__", _ => CreateUrlIcon());
            }

            if (kind == SearchItemKind.System)
            {
                return ExtensionCache.GetOrAdd("__system__", _ => CreateSystemIcon());
            }

            if (kind == SearchItemKind.Folder)
            {
                return ExtensionCache.GetOrAdd("__folder__", _ =>
                    ExtractShellItemImage(path) ?? ExtractLegacyIcon(path, NativeMethods.FileAttributeDirectory, useAttributes: true)!);
            }

            string ext = Path.GetExtension(path);

            if (kind == SearchItemKind.App ||
                ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".ico", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
            {
                if (ExactPathCache.Count > MaxCacheEntries)
                {
                    ExactPathCache.Clear();
                }

                return ExactPathCache.GetOrAdd(path, p =>
                    ExtractShellItemImage(p) ?? ExtractLegacyIcon(p, NativeMethods.FileAttributeNormal, useAttributes: false)!);
            }

            string cacheKey = string.IsNullOrEmpty(ext) ? "__no_extension__" : ext;
            return ExtensionCache.GetOrAdd(cacheKey, _ =>
                ExtractShellItemImage(path) ?? ExtractLegacyIcon(path, NativeMethods.FileAttributeNormal, useAttributes: true)!);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Icon-Ladefehler ({path}): {ex.Message}");
            return null;
        }
    }

    private static ImageSource? ExtractShellItemImage(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return null;

        try
        {
            var factoryGuid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
            NativeMethods.SHCreateItemFromParsingName(path, IntPtr.Zero, factoryGuid, out var factory);

            var size = new NativeMethods.NativeSize { Width = 32, Height = 32 };
            int hr = factory.GetImage(size, NativeMethods.ShellItemImageFlags.IconOnly | NativeMethods.ShellItemImageFlags.BiggerSizeOk, out IntPtr bitmapHandle);

            if (hr != 0 || bitmapHandle == IntPtr.Zero)
            {
                hr = factory.GetImage(size, NativeMethods.ShellItemImageFlags.ResizeToFit, out bitmapHandle);
            }

            if (hr == 0 && bitmapHandle != IntPtr.Zero)
            {
                try
                {
                    var source = Imaging.CreateBitmapSourceFromHBitmap(
                        bitmapHandle,
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromWidthAndHeight(24, 24));
                    source.Freeze();
                    return source;
                }
                finally
                {
                    NativeMethods.DeleteObject(bitmapHandle);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"ShellItemImage-Fallback ({path}): {ex.Message}");
        }

        return null;
    }

    private static ImageSource? ExtractLegacyIcon(string path, uint attributes, bool useAttributes)
    {
        var shellFileInfo = new NativeMethods.ShellFileInfo();
        uint flags = NativeMethods.ShellIconFlag | NativeMethods.ShellLargeIconFlag | (useAttributes ? NativeMethods.ShellUseFileAttributesFlag : 0);

        IntPtr result = NativeMethods.SHGetFileInfo(path, attributes, ref shellFileInfo, (uint)Marshal.SizeOf(shellFileInfo), flags);
        if (result == IntPtr.Zero || shellFileInfo.IconHandle == IntPtr.Zero) return null;

        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(
                shellFileInfo.IconHandle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(24, 24));
            source.Freeze();
            return source;
        }
        finally
        {
            NativeMethods.DestroyIcon(shellFileInfo.IconHandle);
        }
    }

    private static ImageSource CreateCalculatorIcon()
    {
        var group = new DrawingGroup();
        var bg = new GeometryDrawing(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF27AE60")), null, new RectangleGeometry(new Rect(0, 0, 24, 24), 4, 4));
        group.Children.Add(bg);

        // Plus/Minus/Gleich Zeichen
        var glyphBrush = Brushes.White;
        var p1 = new GeometryDrawing(glyphBrush, null, new RectangleGeometry(new Rect(5, 7, 5, 2)));
        var p2 = new GeometryDrawing(glyphBrush, null, new RectangleGeometry(new Rect(6.5, 5.5, 2, 5)));
        var m1 = new GeometryDrawing(glyphBrush, null, new RectangleGeometry(new Rect(14, 7.5, 5, 2)));
        var eq1 = new GeometryDrawing(glyphBrush, null, new RectangleGeometry(new Rect(6, 14, 12, 2)));
        var eq2 = new GeometryDrawing(glyphBrush, null, new RectangleGeometry(new Rect(6, 18, 12, 2)));

        group.Children.Add(p1);
        group.Children.Add(p2);
        group.Children.Add(m1);
        group.Children.Add(eq1);
        group.Children.Add(eq2);

        var img = new DrawingImage(group);
        img.Freeze();
        return img;
    }

    private static ImageSource CreateUrlIcon()
    {
        var group = new DrawingGroup();
        var bg = new GeometryDrawing(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FF2980B9")), null, new RectangleGeometry(new Rect(0, 0, 24, 24), 4, 4));
        group.Children.Add(bg);

        var stroke = new Pen(Brushes.White, 1.6);
        var circle = new GeometryDrawing(null, stroke, new EllipseGeometry(new Point(12, 12), 7, 7));
        var vEllipse = new GeometryDrawing(null, stroke, new EllipseGeometry(new Point(12, 12), 3.5, 7));
        var line = new GeometryDrawing(null, stroke, new LineGeometry(new Point(5, 12), new Point(19, 12)));

        group.Children.Add(circle);
        group.Children.Add(vEllipse);
        group.Children.Add(line);

        var img = new DrawingImage(group);
        img.Freeze();
        return img;
    }

    private static ImageSource CreateSystemIcon()
    {
        var group = new DrawingGroup();
        var bg = new GeometryDrawing(new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFE67E22")), null, new RectangleGeometry(new Rect(0, 0, 24, 24), 4, 4));
        group.Children.Add(bg);

        var stroke = new Pen(Brushes.White, 2);
        var circle = new GeometryDrawing(null, stroke, new EllipseGeometry(new Point(12, 12), 4, 4));
        var outer1 = new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(11, 4, 2, 16)));
        var outer2 = new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(4, 11, 16, 2)));

        group.Children.Add(outer1);
        group.Children.Add(outer2);
        group.Children.Add(circle);

        var img = new DrawingImage(group);
        img.Freeze();
        return img;
    }
}
