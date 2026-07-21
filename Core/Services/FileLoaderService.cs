using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using EpubConverter.Core.Models;

namespace EpubConverter.Core.Services;

public class FileLoaderService : IDisposable
{
    private PdfExtractorService? _extractor;
    private readonly ProjectState _state;
    private readonly Dictionary<int, Bitmap> _imgCache = new();
    private readonly Dictionary<int, (string Text, bool IsScanned)> _textCache = new();
    private readonly SemaphoreSlim _lock = new(1, 1);

    public int TotalPages => _extractor?.PageCount ?? 0;
    public bool IsLoaded => _extractor != null;

    public FileLoaderService(ProjectState state)
    {
        _state = state;
    }

    public async Task LoadAsync(string filePath, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        progress?.Report("Abriendo PDF...");
        await Task.Run(() =>
        {
            _extractor?.Dispose();
            _extractor = new PdfExtractorService(filePath);
            _state.PdfPath = filePath;
        }, ct);

        if (_state.TreeItems.Count > 0 && _state.OcrTexts.Count > 0)
        {
            progress?.Report("Restaurando proyecto...");
            return;
        }

        progress?.Report("Analizando páginas...");
        var images = await Task.Run(() => _extractor!.ListImagesMetadata(), ct);
        _state.ImagesMeta = images;

        progress?.Report("Detectando capítulos...");
        await DetectChaptersAsync(ct);
    }

    public async Task DetectChaptersAsync(CancellationToken ct = default)
    {
        if (_extractor == null) return;
        var lines = await Task.Run(
            () => _extractor.ExtractAllLinesWithPages(_state.OcrTexts.Count > 0 ? _state.OcrTexts : null),
            ct);

        var detector = new ChapterDetectorService(_state.ChapterStrategies);
        var suggestions = await Task.Run(() => detector.DetectFromLines(lines), ct);

        var items = new List<ChapterItem>();
        bool hasPrelim = _state.ImagesMeta.Exists(img => img.Page < 3);
        if (hasPrelim)
            items.Add(new ChapterItem { Type = "preliminary", Title = "Preliminares", Page = 0, Confidence = 1.0 });

        foreach (var ch in suggestions)
            items.Add(new ChapterItem
            {
                Type = "chapter",
                Title = ch.Title,
                Page = ch.PageNumber,
                Confidence = ch.Confidence,
                Strategy = ch.Strategy
            });

        _state.TreeItems = items;
    }

    public async Task<Bitmap?> GetPageImageAsync(int page, float scale = 1.0f, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (_imgCache.TryGetValue(page, out var cached) && Math.Abs(scale - 1.0f) < 0.01f)
                return cached; // only use cache for default zoom

            if (_extractor == null) return null;
            var bmp = await Task.Run(() => _extractor.RenderPageToBitmap(page, scale), ct);
            if (bmp != null && Math.Abs(scale - 1.0f) < 0.01f)
                _imgCache[page] = bmp;
            return bmp;
        }
        finally { _lock.Release(); }
    }

    public (string Text, bool IsScanned) GetPageText(int page)
    {
        if (_state.EditedTexts.TryGetValue(page, out var edited)) return (edited, false);
        if (_state.OcrTexts.TryGetValue(page, out var ocr)) return (ocr, false);
        if (_textCache.TryGetValue(page, out var cached)) return cached;

        if (_extractor == null) return ("", true);

        var text = _extractor.ExtractText(page);
        bool scanned = _extractor.IsPageScanned(page);
        var result = (text, scanned);
        _textCache[page] = result;
        return result;
    }

    public void Dispose()
    {
        _extractor?.Dispose();
        foreach (var bmp in _imgCache.Values) bmp.Dispose();
        _imgCache.Clear();
        _lock.Dispose();
    }
}
