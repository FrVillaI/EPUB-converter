using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EpubConverter.Core.Models;
using EpubConverter.Core.Services;

namespace EpubConverter.ViewModels;

public partial class WorkspaceViewModel : ViewModelBase
{
    public ProjectState State { get; }
    public readonly FileLoaderService _loader;
    private readonly Action _onBack;
    private CancellationTokenSource _cts = new();

    // ── Status ──
    [ObservableProperty] private string _statusText = "Listo";
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string _loadDetail = "";
    [ObservableProperty] private string _titleLabel = "";

    // ── PDF Viewer + Zoom ──
    [ObservableProperty] private Bitmap? _currentPageImage;
    [ObservableProperty] private int _currentPage;
    [ObservableProperty] private int _totalPages;
    [ObservableProperty] private string _pageLabel = "Página 0/0";
    [ObservableProperty] private bool _isScanned;
    [ObservableProperty] private string _chapterLabel = "";
    [ObservableProperty] private double _zoomLevel = 1.0;
    [ObservableProperty] private string _zoomLabel = "100%";

    // ── Editor ──
    public string _pageText = "";
    public string PageText
    {
        get => _pageText;
        set
        {
            if (SetProperty(ref _pageText, value))
                OnTextEdited(value);
        }
    }
    [ObservableProperty] private string _editResult = "";

    // ── Match indicator ──
    [ObservableProperty] private string _matchIcon = "·";
    [ObservableProperty] private double _matchScore;
    [ObservableProperty] private string _matchPercent = "";
    [ObservableProperty] private string _matchDetail = "";
    [ObservableProperty] private IBrush _matchColor = new SolidColorBrush(Colors.Gray);

    // ── Full text tab ──
    [ObservableProperty] private bool _isTvLoading;
    [ObservableProperty] private string _tvStatusText = "";
    [ObservableProperty] private string _fullText = "";

    // ── Project path ──
    [ObservableProperty] private string? _projectPath;

    // ── Chapters ──
    [ObservableProperty] private ChapterItem? _selectedChapter;
    [ObservableProperty] private string _chaptersCountLabel = "";
    public ObservableCollection<ChapterItem> Chapters { get; } = new();

    // ── Images ──
    [ObservableProperty] private string _imagesCountLabel = "";
    [ObservableProperty] private string _imagesStatusText = "";
    public ObservableCollection<ImageMeta> Images { get; } = new();

    // ── Meta ──
    [ObservableProperty] private string _metaTitle = "";
    [ObservableProperty] private string _metaAuthor = "";
    [ObservableProperty] private string _metaVolume = "";
    [ObservableProperty] private string _metaLanguage = "es";
    [ObservableProperty] private string _metaIsbn = "";
    [ObservableProperty] private string _metaDescription = "";
    [ObservableProperty] private string _metaCoverPath = "";

    // ── Detect strategies ──
    [ObservableProperty] private bool _stratAllCaps = true;
    [ObservableProperty] private bool _stratKeywords = true;
    [ObservableProperty] private bool _stratNumbered = true;
    [ObservableProperty] private bool _stratFontSize = true;
    [ObservableProperty] private bool _stratDecorated = true;
    [ObservableProperty] private bool _stratShortIsolated = true;
    [ObservableProperty] private bool _stratNoPunct = true;

    // ── Convert ──
    [ObservableProperty] private bool _isConverting;
    [ObservableProperty] private double _convertProgress;

    private readonly Dictionary<int, string> _originalText = new();

    public WorkspaceViewModel(ProjectState state, string? projectPath, Action onBack)
    {
        State = state;
        _projectPath = projectPath;
        _onBack = onBack;
        _loader = new FileLoaderService(state);

        MetaTitle       = state.Title;
        MetaAuthor      = state.Author;
        MetaVolume      = state.Volume;
        MetaLanguage    = state.Language;
        MetaIsbn        = state.Isbn;
        MetaDescription = state.Description;
        TitleLabel      = $"{state.Title} {state.Volume}".Trim();
    }

    public async Task InitializeAsync()
    {
        if (string.IsNullOrEmpty(State.PdfPath)) return;

        IsLoading = true;
        LoadDetail = "";
        _originalText.Clear();
        try
        {
            var progress = new Progress<string>(msg => LoadDetail = msg);
            await _loader.LoadAsync(State.PdfPath, progress, _cts.Token);
            TotalPages = _loader.TotalPages;

            RefreshChapters();
            RefreshImages();
            await LoadPageAsync(0);
            UpdateStatus();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { StatusText = $"Error: {ex.Message}"; }
        finally { IsLoading = false; }
    }

    // ── Navigation ─────────────────────────────────────────────────────────

    [RelayCommand(CanExecute = nameof(CanPrev))]
    private async Task PrevPage()
    {
        if (CurrentPage > 0)
            try { await LoadPageAsync(CurrentPage - 1); }
            catch (Exception ex) { StatusText = $"Error al cargar página: {ex.Message}"; }
    }
    private bool CanPrev() => CurrentPage > 0 && !IsLoading;

    [RelayCommand(CanExecute = nameof(CanNext))]
    private async Task NextPage()
    {
        if (CurrentPage < TotalPages - 1)
            try { await LoadPageAsync(CurrentPage + 1); }
            catch (Exception ex) { StatusText = $"Error al cargar página: {ex.Message}"; }
    }
    private bool CanNext() => CurrentPage < TotalPages - 1 && !IsLoading;

    partial void OnIsLoadingChanged(bool value)
    {
        PrevPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
    }

    // ── Zoom ───────────────────────────────────────────────────────────────

    [RelayCommand]
    private async Task ZoomIn()
    {
        ZoomLevel = Math.Min(ZoomLevel + 0.25, 3.0);
        ZoomLabel = $"{(int)(ZoomLevel * 100)}%";
        await ReloadCurrentPageImageAsync();
    }

    [RelayCommand]
    private async Task ZoomOut()
    {
        ZoomLevel = Math.Max(ZoomLevel - 0.25, 0.25);
        ZoomLabel = $"{(int)(ZoomLevel * 100)}%";
        await ReloadCurrentPageImageAsync();
    }

    [RelayCommand]
    private async Task ZoomReset()
    {
        ZoomLevel = 1.0;
        ZoomLabel = "100%";
        await ReloadCurrentPageImageAsync();
    }

    private async Task ReloadCurrentPageImageAsync()
    {
        CurrentPageImage = await _loader.GetPageImageAsync(CurrentPage, (float)ZoomLevel, _cts.Token);
    }

    // ── Load page ──────────────────────────────────────────────────────────

    private async Task LoadPageAsync(int page)
    {
        // Save edits for current page regardless of scanned status
        if (!string.IsNullOrEmpty(_pageText))
            State.EditedTexts[CurrentPage] = _pageText;

        CurrentPage = page;
        PageLabel   = $"Página {page + 1} / {TotalPages}";

        // Use edited text if available, otherwise extracted
        string text;
        bool scanned;
        if (State.EditedTexts.TryGetValue(page, out var saved))
        {
            text = saved;
            scanned = false;
        }
        else
        {
            (text, scanned) = _loader.GetPageText(page);
        }
        IsScanned = scanned;
        _originalText.TryAdd(page, text);

        // Force UI update even if value is same string (avoids stuck TextBox on scanned pages)
        _pageText = text + " ";   // force inequality
        _pageText = text;
        OnPropertyChanged(nameof(PageText));
        UpdateChapterLabel(page);
        UpdateMatchScore(text);

        CurrentPageImage = await _loader.GetPageImageAsync(page, (float)ZoomLevel, _cts.Token);

        PrevPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
    }

    // ── Editor ─────────────────────────────────────────────────────────────

    private void OnTextEdited(string value)
    {
        State.EditedTexts[CurrentPage] = value;
        UpdateMatchScore(value);
        EditResult = "";
    }

    private void UpdateMatchScore(string editedText)
    {
        if (!_originalText.TryGetValue(CurrentPage, out var orig) || string.IsNullOrEmpty(orig))
        {
            MatchScore = 0; MatchPercent = ""; MatchDetail = ""; MatchIcon = "·";
            MatchColor = new SolidColorBrush(Colors.Gray);
            return;
        }
        double ratio = editedText.Length > 0 ? (double)editedText.Length / orig.Length : 1.0;
        double score = Math.Min(100, Math.Max(0, 100 - Math.Abs(ratio - 1.0) * 200));
        MatchScore   = score;
        MatchPercent = $"{score:0}%";
        if      (score >= 90) { MatchIcon = "✓"; MatchColor = new SolidColorBrush(Color.Parse("#3fb950")); MatchDetail = "buena calidad"; }
        else if (score >= 60) { MatchIcon = "~"; MatchColor = new SolidColorBrush(Color.Parse("#d29922")); MatchDetail = "aceptable"; }
        else                  { MatchIcon = "✗"; MatchColor = new SolidColorBrush(Color.Parse("#f85149")); MatchDetail = "revisar"; }
    }

    public void RestoreOriginalText()
    {
        if (_originalText.TryGetValue(CurrentPage, out var orig))
        {
            PageText = orig;
            State.EditedTexts.Remove(CurrentPage);
            EditResult = "✓ Texto original restaurado";
        }
    }

    public void MarkCurrentPageAsChapter()
    {
        var title = PageText.Split('\n').FirstOrDefault(l => l.Trim().Length > 2)?.Trim()
                    ?? $"Capítulo {CurrentPage + 1}";
        AddChapterAt(title, CurrentPage);
        EditResult = "✓ Página marcada como capítulo";
    }

    public void AddChapterFromText(string title)
    {
        AddChapterAt(title, CurrentPage);
        StatusText = $"✓ Capítulo añadido: {title}";
    }

    private void AddChapterAt(string title, int page)
    {
        var item = new ChapterItem { Type = "chapter", Title = title, Page = page, Confidence = 1.0, Strategy = "manual" };
        var idx  = Chapters.Count(c => c.Page <= page);
        Chapters.Insert(idx, item);
        State.TreeItems.Insert(idx, item);
        ChaptersCountLabel = $"({Chapters.Count} capítulos)";
    }

    // ── Full text ──────────────────────────────────────────────────────────

    public async Task LoadFullTextAsync()
    {
        if (TotalPages == 0) return;
        IsTvLoading = true;
        TvStatusText = "Cargando texto completo...";
        try
        {
            // Flush current page first
            if (!IsScanned && !string.IsNullOrEmpty(_pageText))
                State.EditedTexts[CurrentPage] = _pageText;

            var result = await Task.Run(() =>
            {
                var sb = new StringBuilder();
                for (int p = 0; p < TotalPages; p++)
                {
                    sb.AppendLine($"━━━ Pág. {p + 1} ━━━");
                    if (State.EditedTexts.TryGetValue(p, out var edited))
                        sb.AppendLine(edited);
                    else
                    {
                        var (text, _) = _loader.GetPageText(p);
                        sb.AppendLine(text);
                    }
                    sb.AppendLine();
                }
                return sb.ToString();
            }, _cts.Token);

            FullText     = result;
            TvStatusText = $"✓ {TotalPages} páginas cargadas";
        }
        catch (OperationCanceledException) { }
        finally { IsTvLoading = false; }
    }

    // ── Chapters ───────────────────────────────────────────────────────────

    private void RefreshChapters()
    {
        Chapters.Clear();
        foreach (var ch in State.TreeItems) Chapters.Add(ch);
        ChaptersCountLabel = $"({Chapters.Count} capítulos)";
    }

    [RelayCommand]
    private async Task ReDetectChapters()
    {
        State.ChapterStrategies.AllCaps       = StratAllCaps;
        State.ChapterStrategies.Keywords      = StratKeywords;
        State.ChapterStrategies.Numbered      = StratNumbered;
        State.ChapterStrategies.FontSize      = StratFontSize;
        State.ChapterStrategies.Decorated     = StratDecorated;
        State.ChapterStrategies.ShortIsolated = StratShortIsolated;
        State.ChapterStrategies.NoPunct       = StratNoPunct;

        IsLoading  = true;
        LoadDetail = "Re-detectando capítulos...";
        try
        {
            await _loader.DetectChaptersAsync(_cts.Token);
            RefreshChapters();
            StatusText = "✓ Capítulos re-detectados";
        }
        finally { IsLoading = false; LoadDetail = ""; }
    }

    [RelayCommand]
    private void DeleteChapter(ChapterItem item)
    {
        Chapters.Remove(item);
        State.TreeItems.Remove(item);
        ChaptersCountLabel = $"({Chapters.Count} capítulos)";
    }

    [RelayCommand]
    private async Task GoToChapterPage(ChapterItem item) => await LoadPageAsync(item.Page);

    public void MoveChapterUp()
    {
        if (SelectedChapter == null) return;
        var idx = Chapters.IndexOf(SelectedChapter);
        if (idx <= 0) return;
        Chapters.Move(idx, idx - 1);
        var it = State.TreeItems[idx]; State.TreeItems.RemoveAt(idx); State.TreeItems.Insert(idx - 1, it);
    }

    public void MoveChapterDown()
    {
        if (SelectedChapter == null) return;
        var idx = Chapters.IndexOf(SelectedChapter);
        if (idx < 0 || idx >= Chapters.Count - 1) return;
        Chapters.Move(idx, idx + 1);
        var it = State.TreeItems[idx]; State.TreeItems.RemoveAt(idx); State.TreeItems.Insert(idx + 1, it);
    }

    public void DeleteCheckedChapters()
    {
        foreach (var ch in Chapters.Where(c => c.IsChecked).ToList())
        { Chapters.Remove(ch); State.TreeItems.Remove(ch); }
        ChaptersCountLabel = $"({Chapters.Count} capítulos)";
    }

    public void DeleteAllChapters()
    {
        Chapters.Clear();
        State.TreeItems.Clear();
        ChaptersCountLabel = "(0 capítulos)";
    }

    // ── Images ─────────────────────────────────────────────────────────────

    private void RefreshImages()
    {
        Images.Clear();
        foreach (var img in State.ImagesMeta)
        {
            // Backfill: proyectos guardados antes de la función de inserción en línea no tienen Id
            if (string.IsNullOrEmpty(img.Id))
                img.Id = Guid.NewGuid().ToString("N")[..8];
            Images.Add(img);
        }
        ImagesCountLabel = $"Imágenes ({Images.Count})";
    }

    [RelayCommand]
    private void DeleteImage(ImageMeta img)
    {
        Images.Remove(img); State.ImagesMeta.Remove(img);
        ImagesCountLabel = $"Imágenes ({Images.Count})";
    }

    [RelayCommand]
    private void PreviewImage(ImageMeta img)
    {
        // Handled in code-behind — this command is a signal
        ImagesStatusText = $"Abriendo: {img.DisplayInfo}";
    }

    public void DeleteCheckedImages()
    {
        foreach (var img in Images.Where(i => i.IsChecked).ToList())
        { Images.Remove(img); State.ImagesMeta.Remove(img); }
        ImagesCountLabel = $"Imágenes ({Images.Count})";
    }

    public async Task SetSelectedImageAsCoverAsync()
    {
        var img = Images.FirstOrDefault(i => i.IsChecked) ?? Images.FirstOrDefault();
        if (img == null) { ImagesStatusText = "⚠ No hay imagen seleccionada"; return; }

        ImagesStatusText = "Generando portada...";
        try
        {
            // If the image has an external file path, use it directly
            if (!string.IsNullOrEmpty(img.FilePath) && System.IO.File.Exists(img.FilePath))
            {
                img.IsCover      = true;
                State.CoverPath  = img.FilePath;
                MetaCoverPath    = img.FilePath;
                ImagesStatusText = $"✓ Portada: {System.IO.Path.GetFileName(img.FilePath)}";
                return;
            }

            // Otherwise render the PDF page as PNG and save to temp file
            var bmp = await _loader.GetPageImageAsync(img.Page, 1.5f, _cts.Token);
            if (bmp == null) { ImagesStatusText = "⚠ No se pudo renderizar la página"; return; }

            var tempDir  = System.IO.Path.GetTempPath();
            var coverPath = System.IO.Path.Combine(tempDir, $"epub_cover_p{img.Page}.png");
            bmp.Save(coverPath);

            img.IsCover      = true;
            State.CoverPath  = coverPath;
            MetaCoverPath    = coverPath;
            ImagesStatusText = $"✓ Portada: página {img.Page + 1}";
        }
        catch (Exception ex)
        {
            ImagesStatusText = $"⚠ {ex.Message}";
        }
    }

    public void AddExternalImage(string path)
    {
        var meta = new ImageMeta { Id = Guid.NewGuid().ToString("N")[..8], Page = -1, Index = -1, FilePath = path };
        State.ImagesMeta.Add(meta); Images.Add(meta);
        ImagesCountLabel = $"Imágenes ({Images.Count})";
        ImagesStatusText = $"✓ {System.IO.Path.GetFileName(path)}";
    }

    // ── Meta ───────────────────────────────────────────────────────────────

    [RelayCommand]
    private void SaveMeta()
    {
        State.Title = MetaTitle; State.Author = MetaAuthor;
        State.Volume = MetaVolume; State.Language = MetaLanguage;
        State.Isbn = MetaIsbn; State.Description = MetaDescription;
        State.CoverPath = MetaCoverPath;
        StatusText = "✓ Metadatos guardados";
    }

    // ── Convert ────────────────────────────────────────────────────────────

    public async Task ConvertToEpubAsync()
    {
        if (string.IsNullOrEmpty(ProjectPath))
        { StatusText = "⚠ Guarda el proyecto primero"; return; }

        // Flush current page before converting
        if (!IsScanned && !string.IsNullOrEmpty(_pageText))
            State.EditedTexts[CurrentPage] = _pageText;

        IsConverting    = true;
        ConvertProgress = 0;
        StatusText      = "Convirtiendo a EPUB...";
        try
        {
            var outPath = System.IO.Path.ChangeExtension(ProjectPath, ".epub");

            // Build resolved text dictionary (edited > OCR > extracted)
            var texts = await Task.Run(() =>
            {
                var dict = new Dictionary<int, string>();
                for (int p = 0; p < TotalPages; p++)
                {
                    if (State.EditedTexts.TryGetValue(p, out var e))
                        dict[p] = e;
                    else if (State.OcrTexts.TryGetValue(p, out var o))
                        dict[p] = o;
                    else
                    {
                        var (t, _) = _loader.GetPageText(p);
                        dict[p] = t;
                    }
                }
                return dict;
            }, _cts.Token);

            // Render PNG bytes for pages that have images (in extraction order)
            var pagesNeeded = State.ImagesMeta
                .Where(img => string.IsNullOrEmpty(img.FilePath) || !System.IO.File.Exists(img.FilePath))
                .Select(img => img.Page)
                .Distinct()
                .ToList();

            var pageImages = new Dictionary<int, byte[]>();
            StatusText = $"Preparando {pagesNeeded.Count} página(s) con imágenes...";
            foreach (var pg in pagesNeeded)
            {
                _cts.Token.ThrowIfCancellationRequested();
                var bmp = await _loader.GetPageImageAsync(pg, 1.0f, _cts.Token);
                if (bmp != null)
                {
                    using var ms = new System.IO.MemoryStream();
                    bmp.Save(ms);
                    pageImages[pg] = ms.ToArray();
                }
            }

            var builder  = new EpubBuilderService();
            var progress = new Progress<double>(p => ConvertProgress = p * 100);
            await builder.BuildAsync(State, texts, pageImages, outPath, progress, _cts.Token);
            StatusText = $"✓ EPUB guardado: {System.IO.Path.GetFileName(outPath)}";
        }
        catch (Exception ex) { StatusText = $"Error al convertir: {ex.Message}"; }
        finally { IsConverting = false; ConvertProgress = 0; }
    }

    // ── Project IO ─────────────────────────────────────────────────────────

    public void SaveProject()
    {
        if (string.IsNullOrEmpty(ProjectPath)) return;
        ProjectManagerService.Save(ProjectPath, State);
        StatusText = $"Proyecto guardado: {System.IO.Path.GetFileName(ProjectPath)}";
    }

    public void SaveProjectAs(string path)
    {
        ProjectPath = path;
        ProjectManagerService.Save(path, State);
        StatusText = $"Proyecto guardado: {System.IO.Path.GetFileName(path)}";
    }

    // ── Back ───────────────────────────────────────────────────────────────

    [RelayCommand]
    private void Back() => _onBack();

    // ── Helpers ────────────────────────────────────────────────────────────

    private void UpdateStatus()
    {
        int caps = State.TreeItems.Count(c => c.Type == "chapter");
        StatusText = $"Páginas: {TotalPages} · Capítulos: {caps} · Imágenes: {State.ImagesMeta.Count}";
    }

    private void UpdateChapterLabel(int page)
    {
        ChapterItem? current = null;
        foreach (var ch in State.TreeItems.Where(c => c.Type == "chapter").OrderBy(c => c.Page))
        {
            if (ch.Page <= page) current = ch;
            else break;
        }
        ChapterLabel = current != null
            ? $"{current.Title} (pág. {current.Page + 1})"
            : "Sin capítulo asignado";
    }

    public void Cleanup()
    {
        _cts.Cancel();
        _loader.Dispose();
    }
}
