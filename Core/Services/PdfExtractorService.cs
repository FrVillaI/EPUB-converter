using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Media.Imaging;
using Docnet.Core;
using Docnet.Core.Models;
using UglyToad.PdfPig;
using EpubConverter.Core.Models;

namespace EpubConverter.Core.Services;

public class PdfExtractorService : IDisposable
{
    private PdfDocument? _pigDoc;
    private readonly string _pdfPath;
    private bool _disposed;

    public int PageCount { get; private init; }

    public PdfExtractorService(string pdfPath)
    {
        _pdfPath = pdfPath;
        _pigDoc = PdfDocument.Open(pdfPath);
        PageCount = _pigDoc.NumberOfPages;
    }

    // Bug 3: reconstruct text by Y-position groups so paragraphs have newlines
    public string ExtractText(int pageIndex)
    {
        if (_pigDoc == null || pageIndex < 0 || pageIndex >= PageCount)
            return "";
        try
        {
            var page = _pigDoc.GetPage(pageIndex + 1);
            var words = page.GetWords()
                .OrderByDescending(w => w.BoundingBox.Bottom)
                .ThenBy(w => w.BoundingBox.Left)
                .ToList();

            if (words.Count == 0) return "";

            var sb = new StringBuilder();
            double lastY = words[0].BoundingBox.Bottom;
            double lastRight = -1;
            double lineH = Math.Max(words[0].BoundingBox.Height, 4);

            foreach (var word in words)
            {
                double dy = Math.Abs(word.BoundingBox.Bottom - lastY);
                double wH = Math.Max(word.BoundingBox.Height, 4);

                if (dy > lineH * 0.4)
                {
                    sb.AppendLine();
                    if (dy > lineH * 1.5) sb.AppendLine(); // blank line = paragraph
                }
                else if (lastRight >= 0)
                {
                    sb.Append(' ');
                }

                sb.Append(word.Text);
                lastY = word.BoundingBox.Bottom;
                lastRight = word.BoundingBox.Right;
                lineH = wH;
            }

            return sb.ToString().Trim();
        }
        catch
        {
            return "";
        }
    }

    public bool IsPageScanned(int pageIndex, int textThreshold = 20)
    {
        var text = ExtractText(pageIndex);
        return text.Count(char.IsLetterOrDigit) < textThreshold;
    }

    // Bug 2: alpha-blend Docnet output over white background
    public Bitmap? RenderPageToBitmap(int pageIndex, float scale = 1.0f)
    {
        if (pageIndex < 0 || pageIndex >= PageCount) return null;
        try
        {
            using var lib = DocLib.Instance;
            using var docReader = lib.GetDocReader(_pdfPath, new PageDimensions(scale));
            using var pageReader = docReader.GetPageReader(pageIndex);

            var raw = pageReader.GetImage();
            int width  = pageReader.GetPageWidth();
            int height = pageReader.GetPageHeight();

            var rgba = new byte[raw.Length];
            for (int i = 0; i < raw.Length; i += 4)
            {
                byte b = raw[i + 0];
                byte g = raw[i + 1];
                byte r = raw[i + 2];
                byte a = raw[i + 3];

                if (a == 255)
                {
                    rgba[i]     = r;
                    rgba[i + 1] = g;
                    rgba[i + 2] = b;
                    rgba[i + 3] = 255;
                }
                else if (a == 0)
                {
                    // transparent → white
                    rgba[i]     = 255;
                    rgba[i + 1] = 255;
                    rgba[i + 2] = 255;
                    rgba[i + 3] = 255;
                }
                else
                {
                    // blend over white
                    rgba[i]     = (byte)(r * a / 255 + 255 * (255 - a) / 255);
                    rgba[i + 1] = (byte)(g * a / 255 + 255 * (255 - a) / 255);
                    rgba[i + 2] = (byte)(b * a / 255 + 255 * (255 - a) / 255);
                    rgba[i + 3] = 255;
                }
            }

            var wb = new WriteableBitmap(
                new Avalonia.PixelSize(width, height),
                new Avalonia.Vector(96, 96),
                Avalonia.Platform.PixelFormat.Rgba8888,
                Avalonia.Platform.AlphaFormat.Opaque);

            using (var fb = wb.Lock())
                Marshal.Copy(rgba, 0, fb.Address, rgba.Length);

            return wb;
        }
        catch
        {
            return null;
        }
    }

    public List<(string Text, int Page)> ExtractAllLinesWithPages(Dictionary<int, string>? ocrTexts = null)
    {
        var lines = new List<(string, int)>();
        for (int i = 0; i < PageCount; i++)
        {
            string text = (ocrTexts != null && ocrTexts.TryGetValue(i, out var ocrText))
                ? ocrText
                : ExtractText(i);
            foreach (var line in text.Split('\n'))
            {
                var stripped = line.Trim();
                if (!string.IsNullOrEmpty(stripped))
                    lines.Add((stripped, i));
            }
        }
        return lines;
    }

    public List<ImageMeta> ListImagesMetadata()
    {
        if (_pigDoc == null) return new();
        var images = new List<ImageMeta>();
        for (int p = 0; p < PageCount; p++)
        {
            try
            {
                var page = _pigDoc.GetPage(p + 1);
                int idx = 0;
                foreach (var img in page.GetImages())
                {
                    idx++;
                    images.Add(new ImageMeta
                    {
                        Id    = Guid.NewGuid().ToString("N")[..8],
                        Page  = p,
                        Index = idx,
                        Width  = (int)img.Bounds.Width,
                        Height = (int)img.Bounds.Height,
                        Ext    = "png",
                        SizeKb = 0,
                    });
                }
            }
            catch { /* skip page */ }
        }
        return images;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pigDoc?.Dispose();
        _pigDoc = null;
    }
}
