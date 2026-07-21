using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using EpubConverter.Core.Models;

namespace EpubConverter.Core.Services;

public class EpubBuilderService
{
    public async Task BuildAsync(
        ProjectState state,
        Dictionary<int, string> resolvedTexts,
        Dictionary<int, byte[]> pageImages,   // page → PNG bytes (in-order images)
        string outputPath,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        await Task.Run(() => Build(state, resolvedTexts, pageImages, outputPath, progress, ct), ct);
    }

    private static void Build(
        ProjectState state,
        Dictionary<int, string> resolvedTexts,
        Dictionary<int, byte[]> pageImages,
        string outputPath,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        if (File.Exists(outputPath)) File.Delete(outputPath);
        using var zip = ZipFile.Open(outputPath, ZipArchiveMode.Create);

        // mimetype — must be first and uncompressed
        var mime = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);
        using (var w = new StreamWriter(mime.Open())) w.Write("application/epub+zip");

        WriteText(zip, "META-INF/container.xml", ContainerXml());

        var chapters = state.TreeItems.Count > 0
            ? state.TreeItems
            : new List<ChapterItem> { new() { Type = "chapter", Title = state.Title, Page = 0 } };

        // Collect images from ImagesMeta ordered by page
        var orderedImages = state.ImagesMeta
            .OrderBy(img => img.Page)
            .ThenBy(img => img.Index)
            .ToList();

        // Map image index → epub path
        var imgEpubPaths = new Dictionary<int, string>(); // ImageMeta list index → epub image path
        var idToPath     = new Dictionary<string, string>(); // ImageMeta.Id → epub image path (para tokens en línea)
        for (int k = 0; k < orderedImages.Count; k++)
        {
            var img = orderedImages[k];
            var epubPath = $"images/img{k:D4}.png";
            imgEpubPaths[k] = epubPath;
            if (!string.IsNullOrEmpty(img.Id)) idToPath[img.Id] = epubPath;

            byte[]? bytes = null;

            // External file takes priority
            if (!string.IsNullOrEmpty(img.FilePath) && File.Exists(img.FilePath))
                bytes = File.ReadAllBytes(img.FilePath);
            else if (pageImages.TryGetValue(img.Page, out var pgBytes))
                bytes = pgBytes;

            if (bytes != null)
            {
                var imgEntry = zip.CreateEntry($"OEBPS/{epubPath}");
                using var ds = imgEntry.Open();
                ds.Write(bytes, 0, bytes.Length);
            }
        }

        // Cover image
        string? coverEpubPath = null;
        if (!string.IsNullOrEmpty(state.CoverPath) && File.Exists(state.CoverPath))
        {
            var ext = Path.GetExtension(state.CoverPath).TrimStart('.').ToLower();
            coverEpubPath = $"images/cover.{ext}";
            var covEntry = zip.CreateEntry($"OEBPS/{coverEpubPath}");
            using var ds = covEntry.Open();
            using var src = File.OpenRead(state.CoverPath);
            src.CopyTo(ds);
        }

        WriteText(zip, "OEBPS/content.opf",  ContentOpf(state, chapters, imgEpubPaths, orderedImages, coverEpubPath));
        WriteText(zip, "OEBPS/toc.ncx",      TocNcx(state, chapters));
        WriteText(zip, "OEBPS/nav.xhtml",     NavXhtml(state, chapters));
        WriteText(zip, "OEBPS/css/style.css", StyleCss());

        int total = chapters.Count;
        for (int i = 0; i < chapters.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var ch       = chapters[i];
            var nextPage = i + 1 < chapters.Count ? chapters[i + 1].Page : int.MaxValue;

            // Text for this chapter
            var sb = new StringBuilder();
            for (int p = ch.Page; p < nextPage && p < 10000; p++)
                if (resolvedTexts.TryGetValue(p, out var txt) && !string.IsNullOrWhiteSpace(txt))
                    sb.AppendLine(txt).AppendLine();

            // Images that belong to pages in this chapter range, in order
            var chImages = new List<(int Order, string Id, string ImgPath)>();
            for (int k = 0; k < orderedImages.Count; k++)
            {
                var img = orderedImages[k];
                if (img.Page >= ch.Page && img.Page < nextPage && imgEpubPaths.ContainsKey(k))
                    chImages.Add((k, img.Id ?? "", imgEpubPaths[k]));
            }

            WriteText(zip, $"OEBPS/ch{i:D4}.xhtml",
                ChapterXhtml(ch.Title, sb.ToString(), chImages.Count > 0 ? chImages : null, idToPath));

            progress?.Report((double)(i + 1) / total);
        }
    }

    // ── XHTML helpers ──────────────────────────────────────────────────────

    private static string ChapterXhtml(string title, string body,
        List<(int Order, string Id, string ImgPath)>? images,
        Dictionary<string, string> idToPath)
    {
        var paras    = new StringBuilder();
        var consumed = new HashSet<string>(); // Ids ya colocados en línea (para no duplicarlos al final)

        foreach (var line in body.Split('\n'))
        {
            var t = line.Trim();
            if (t.Length == 0) continue;

            // Token de imagen en su propia línea: se resuelve como bloque, nunca pasa por Esc()
            var m = Regex.Match(t, @"^<img:([^>]+)>$");
            if (m.Success)
            {
                var id = m.Groups[1].Value;
                if (idToPath.TryGetValue(id, out var p))
                {
                    paras.AppendLine($"""  <div class="image-wrap"><img src="{p}" alt="ilustración"/></div>""");
                    consumed.Add(id);
                }
                continue; // Id inexistente/borrado → la línea simplemente desaparece
            }

            paras.AppendLine($"  <p>{EscapeWithMarkup(t)}</p>");
        }

        // Append remaining images after text (las que no se colocaron en línea)
        if (images != null)
            foreach (var (_, id, path) in images.OrderBy(x => x.Order))
                if (string.IsNullOrEmpty(id) || !consumed.Contains(id))
                    paras.AppendLine($"""  <div class="image-wrap"><img src="{path}" alt="ilustración"/></div>""");

        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE html>
            <html xmlns="http://www.w3.org/1999/xhtml">
            <head><meta charset="UTF-8"/><title>{Esc(title)}</title>
            <link rel="stylesheet" href="css/style.css"/></head>
            <body>
            <h1>{Esc(title)}</h1>
            {paras}
            </body></html>
            """;
    }

    // Escape text but preserve intentional <b>, <i>, <note> markup
    private static string EscapeWithMarkup(string text)
    {
        // Descartar tokens de imagen sueltos a media línea (los válidos se resuelven antes, en línea propia)
        text = Regex.Replace(text, @"<img:[^>]+>", "");
        var e = Esc(text);
        return e
            .Replace("&lt;b&gt;",     "<strong>")
            .Replace("&lt;/b&gt;",    "</strong>")
            .Replace("&lt;i&gt;",     "<em>")
            .Replace("&lt;/i&gt;",    "</em>")
            .Replace("&lt;note&gt;",  "<aside class=\"note\">")
            .Replace("&lt;/note&gt;", "</aside>");
    }

    // ── OPF / NAV ──────────────────────────────────────────────────────────

    private static string ContainerXml() => """
        <?xml version="1.0" encoding="UTF-8"?>
        <container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container">
          <rootfiles>
            <rootfile full-path="OEBPS/content.opf" media-type="application/oebps-package+xml"/>
          </rootfiles>
        </container>
        """;

    private static string ContentOpf(ProjectState s, List<ChapterItem> chapters,
        Dictionary<int, string> imgPaths, List<ImageMeta> orderedImages, string? coverEpubPath)
    {
        var items = new StringBuilder();
        var spine = new StringBuilder();

        items.AppendLine("""    <item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav"/>""");
        items.AppendLine("""    <item id="css" href="css/style.css" media-type="text/css"/>""");

        for (int i = 0; i < chapters.Count; i++)
        {
            items.AppendLine($"""    <item id="ch{i:D4}" href="ch{i:D4}.xhtml" media-type="application/xhtml+xml"/>""");
            spine.AppendLine($"""    <itemref idref="ch{i:D4}"/>""");
        }

        // Add all images to manifest
        for (int k = 0; k < orderedImages.Count; k++)
            if (imgPaths.TryGetValue(k, out var path))
                items.AppendLine($"""    <item id="img{k:D4}" href="{path}" media-type="image/png"/>""");

        // Cover
        if (!string.IsNullOrEmpty(coverEpubPath))
        {
            var ext  = Path.GetExtension(coverEpubPath).TrimStart('.').ToLower();
            var mime = ext == "png" ? "image/png" : "image/jpeg";
            items.AppendLine($"""    <item id="cover-img" href="{coverEpubPath}" media-type="{mime}" properties="cover-image"/>""");
        }

        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <package xmlns="http://www.idpf.org/2007/opf" version="3.0" unique-identifier="uid">
              <metadata xmlns:dc="http://purl.org/dc/elements/1.1/">
                <dc:identifier id="uid">{Guid.NewGuid()}</dc:identifier>
                <dc:title>{Esc(s.Title)}</dc:title>
                <dc:creator>{Esc(s.Author)}</dc:creator>
                <dc:language>{s.Language}</dc:language>
                <dc:description>{Esc(s.Description)}</dc:description>
                <meta property="dcterms:modified">{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}</meta>
              </metadata>
              <manifest>
            {items}  </manifest>
              <spine>
            {spine}  </spine>
            </package>
            """;
    }

    private static string TocNcx(ProjectState s, List<ChapterItem> chapters)
    {
        var nav = new StringBuilder();
        for (int i = 0; i < chapters.Count; i++)
            nav.AppendLine($"""
                  <navPoint id="np{i}" playOrder="{i + 1}">
                    <navLabel><text>{Esc(chapters[i].Title)}</text></navLabel>
                    <content src="ch{i:D4}.xhtml"/>
                  </navPoint>
                """);

        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1">
              <head><meta name="dtb:uid" content="epub-uid"/></head>
              <docTitle><text>{Esc(s.Title)}</text></docTitle>
              <navMap>
            {nav}  </navMap>
            </ncx>
            """;
    }

    private static string NavXhtml(ProjectState s, List<ChapterItem> chapters)
    {
        var li = new StringBuilder();
        for (int i = 0; i < chapters.Count; i++)
            li.AppendLine($"""      <li><a href="ch{i:D4}.xhtml">{Esc(chapters[i].Title)}</a></li>""");

        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE html>
            <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops">
            <head><meta charset="UTF-8"/><title>{Esc(s.Title)}</title>
            <link rel="stylesheet" href="css/style.css"/></head>
            <body>
              <nav epub:type="toc"><ol>
            {li}  </ol></nav>
            </body></html>
            """;
    }

    private static string StyleCss() => """
        body  { font-family: Georgia, serif; margin: 2em; line-height: 1.6; color: #222; }
        h1    { font-size: 1.6em; margin-top: 2em; }
        p     { text-indent: 1.2em; margin: 0.2em 0; }
        .image-wrap { text-align: center; margin: 1.5em 0; }
        .image-wrap img { max-width: 100%; height: auto; }
        aside.note { border-left: 3px solid #888; padding-left: 0.8em; color: #555; font-style: italic; }
        """;

    // ── Utilities ──────────────────────────────────────────────────────────

    private static void WriteText(ZipArchive zip, string path, string content)
    {
        var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using var w = new StreamWriter(entry.Open(), Encoding.UTF8);
        w.Write(content);
    }

    private static string Esc(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
}
