using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using EpubConverter.Core.Models;

namespace EpubConverter.Core.Services;

public static class ProjectManagerService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static void Save(string path, ProjectState state)
    {
        if (path.EndsWith(".epubproj", StringComparison.OrdinalIgnoreCase))
            SaveZip(path, state);
        else
            SaveJson(path, state);
    }

    private static void SaveZip(string path, ProjectState state)
    {
        // ZipArchiveMode.Create requires the file to NOT exist
        if (File.Exists(path)) File.Delete(path);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);

        var json = JsonSerializer.Serialize(state, JsonOpts);
        var jsonEntry = zip.CreateEntry("project.json", CompressionLevel.Optimal);
        using (var w = new StreamWriter(jsonEntry.Open()))
            w.Write(json);

        // Embed PDF — prefer disk file, fall back to in-memory bytes
        byte[]? pdfBytes = null;
        if (state.PdfPath != null && File.Exists(state.PdfPath))
            pdfBytes = File.ReadAllBytes(state.PdfPath);
        else if (state.PdfData is { Length: > 0 })
            pdfBytes = state.PdfData;

        if (pdfBytes != null)
        {
            var pdfEntry = zip.CreateEntry("pdf/document.pdf", CompressionLevel.NoCompression);
            using var ps = pdfEntry.Open();
            ps.Write(pdfBytes);
        }
    }

    private static void SaveJson(string path, ProjectState state)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(state, JsonOpts));
    }

    public static ProjectState Load(string path)
    {
        if (path.EndsWith(".epubproj", StringComparison.OrdinalIgnoreCase))
        {
            try { return LoadZip(path); }
            catch { /* fall through */ }
        }
        return LoadJson(path);
    }

    private static ProjectState LoadZip(string path)
    {
        using var zip = ZipFile.OpenRead(path);

        var jsonEntry = zip.GetEntry("project.json")
            ?? throw new InvalidDataException("Proyecto inválido: falta project.json");

        ProjectState state;
        using (var reader = new StreamReader(jsonEntry.Open()))
        {
            var json = reader.ReadToEnd();
            state = JsonSerializer.Deserialize<ProjectState>(json, JsonOpts)
                ?? new ProjectState();
        }

        var pdfEntry = zip.GetEntry("pdf/document.pdf");
        if (pdfEntry != null)
        {
            using var ms = new MemoryStream();
            pdfEntry.Open().CopyTo(ms);
            state.PdfData = ms.ToArray();

            // Write to temp so the PDF path points to a real file
            string tempPath = Path.Combine(Path.GetTempPath(), $"epubproj_{Guid.NewGuid():N}.pdf");
            File.WriteAllBytes(tempPath, state.PdfData);
            state.PdfPath = tempPath;
            state.EmbeddedPdfName = "document.pdf";
        }

        return state;
    }

    private static ProjectState LoadJson(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<ProjectState>(json, JsonOpts) ?? new ProjectState();
    }

    public static bool VerifyPdf(ProjectState state)
    {
        if (string.IsNullOrEmpty(state.PdfPath)) return false;
        return File.Exists(state.PdfPath);
    }
}
