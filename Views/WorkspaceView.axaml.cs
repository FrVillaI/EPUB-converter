using System;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using EpubConverter.Core.Models;
using EpubConverter.ViewModels;

namespace EpubConverter.Views;

public partial class WorkspaceView : UserControl
{
    // Bug 4: save selection before button click steals focus
    private int _selStart, _selEnd;

    public WorkspaceView()
    {
        InitializeComponent();
        // Capture selection so toolbar buttons (Bold/Italic/Note/Image) act on it
        this.AttachedToVisualTree += (_, _) =>
        {
            var tb = this.FindControl<TextBox>("MainTextBox");
            if (tb != null)
            {
                tb.PointerReleased += (s, _) => SaveSelection(s as TextBox);
                tb.KeyUp           += (s, _) => SaveSelection(s as TextBox);
            }
        };
    }

    private WorkspaceViewModel? Vm => DataContext as WorkspaceViewModel;

    // ─── Tab changed → load full text ──────────────────────────────────────

    private async void OnTabChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not TabControl tc) return;
        // Tab index 3 = "Texto"
        if (tc.SelectedIndex == 3 && Vm != null)
            await Vm.LoadFullTextAsync();
    }

    // ─── Save/Open ──────────────────────────────────────────────────────────

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        try
        {
            if (string.IsNullOrEmpty(Vm.ProjectPath)) await PickAndSaveAs(Vm);
            else Vm.SaveProject();
        }
        catch (Exception ex) { Vm.StatusText = $"Error al guardar: {ex.Message}"; }
    }

    private async void OnSaveAsClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await PickAndSaveAs(Vm);
    }

    private async System.Threading.Tasks.Task PickAndSaveAs(WorkspaceViewModel vm)
    {
        var tl = TopLevel.GetTopLevel(this);
        if (tl == null) return;
        var file = await tl.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Guardar proyecto",
            DefaultExtension = "epubproj",
            FileTypeChoices = new[] { new FilePickerFileType("Proyecto EPUB") { Patterns = new[] { "*.epubproj" } } },
            SuggestedFileName = vm.State.Title
        });
        var path = file?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) vm.SaveProjectAs(path);
    }

    private async void OnOpenPdfClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var tl = TopLevel.GetTopLevel(this);
        if (tl == null) return;
        var files = await tl.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Abrir PDF o TXT",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Archivos soportados") { Patterns = new[] { "*.pdf", "*.txt" } },
                FilePickerFileTypes.All
            }
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path))
        {
            Vm.State.PdfPath = path;
            await Vm.InitializeAsync();
        }
    }

    // ─── Editor: save selection (Bug 4) ────────────────────────────────────

    private void SaveSelection(TextBox? tb)
    {
        if (tb == null) return;
        _selStart = tb.SelectionStart;
        _selEnd   = tb.SelectionEnd;
    }

    // ─── Editor toolbar ─────────────────────────────────────────────────────

    private void OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (Vm == null || sender is not TextBox tb) return;
        Vm.PageText = tb.Text ?? "";
    }

    private void OnCleanSpacesClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        Vm.PageText = Regex.Replace(Vm.PageText, @" {2,}", " ").Trim();
    }

    private void OnCleanBlankLinesClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        Vm.PageText = Regex.Replace(Vm.PageText, @"\n{3,}", "\n\n").Trim();
    }

    private void OnNormalizeNewlinesClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        // Re-join words broken across lines with a hyphen
        Vm.PageText = Regex.Replace(Vm.PageText, @"-\n(\w)", "$1").Trim();
    }

    // Bug 4: use saved selection indices
    private void OnBoldClick(object? sender, RoutedEventArgs e)
    {
        var tb = this.FindControl<TextBox>("MainTextBox");
        if (tb == null || Vm == null) return;
        WrapSavedSelection(tb, "<b>", "</b>");
    }

    private void OnItalicClick(object? sender, RoutedEventArgs e)
    {
        var tb = this.FindControl<TextBox>("MainTextBox");
        if (tb == null || Vm == null) return;
        WrapSavedSelection(tb, "<i>", "</i>");
    }

    private void OnAddNoteClick(object? sender, RoutedEventArgs e)
    {
        var tb = this.FindControl<TextBox>("MainTextBox");
        if (tb == null || Vm == null) return;
        var pos  = Math.Max(_selStart, _selEnd);
        var text = tb.Text ?? "";
        if (pos > text.Length) pos = text.Length;
        tb.Text      = text[..pos] + "<note></note>" + text[pos..];
        Vm._pageText = tb.Text;
        Vm.PageText  = tb.Text;
    }

    private async void OnInsertImageClick(object? sender, RoutedEventArgs e)
    {
        var tb = this.FindControl<TextBox>("MainTextBox");
        if (tb == null || Vm == null) return;
        if (Vm.Images.Count == 0)
        {
            Vm.EditResult = "⚠ No hay imágenes. Agrega una en la pestaña Imágenes.";
            return;
        }

        var tl = TopLevel.GetTopLevel(this) as Window;
        if (tl == null) return;

        var dlg = new ImagePickerDialog(Vm.Images);
        var chosen = await dlg.ShowDialog<ImageMeta?>(tl);
        if (chosen == null || string.IsNullOrEmpty(chosen.Id)) return;

        var pos  = Math.Max(_selStart, _selEnd);
        var text = tb.Text ?? "";
        if (pos > text.Length) pos = text.Length;
        var token = $"\n<img:{chosen.Id}>\n";
        tb.Text      = text[..pos] + token + text[pos..];
        Vm._pageText = tb.Text;
        Vm.PageText  = tb.Text;
        Vm.EditResult = $"✓ Imagen insertada: {chosen.DisplayInfo}";
    }

    private void WrapSavedSelection(TextBox tb, string open, string close)
    {
        var text = tb.Text ?? "";
        int s  = Math.Min(_selStart, _selEnd);
        int e2 = Math.Max(_selStart, _selEnd);
        if (s >= e2 || e2 > text.Length) return;
        tb.Text      = text[..s] + open + text[s..e2] + close + text[e2..];
        Vm!._pageText = tb.Text;
        Vm.PageText   = tb.Text;
    }

    private void OnRestoreOriginalClick(object? sender, RoutedEventArgs e) =>
        Vm?.RestoreOriginalText();

    private void OnMarkChapterClick(object? sender, RoutedEventArgs e) =>
        Vm?.MarkCurrentPageAsChapter();

    // ─── Chapters tab ───────────────────────────────────────────────────────

    private void OnMoveUpClick(object? sender, RoutedEventArgs e)   => Vm?.MoveChapterUp();
    private void OnMoveDownClick(object? sender, RoutedEventArgs e) => Vm?.MoveChapterDown();

    private async void OnRenameChapterClick(object? sender, RoutedEventArgs e)
    {
        if (Vm?.SelectedChapter == null) return;
        var dlg = new TextInputDialog("Renombrar capítulo", Vm.SelectedChapter.Title);
        var tl  = TopLevel.GetTopLevel(this) as Window;
        if (tl == null) return;
        var result = await dlg.ShowDialog<string?>(tl);
        if (!string.IsNullOrWhiteSpace(result)) Vm.SelectedChapter.Title = result;
    }

    private void OnCheckAllChaptersClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        foreach (var ch in Vm.Chapters) ch.IsChecked = true;
    }

    private void OnUncheckAllChaptersClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        foreach (var ch in Vm.Chapters) ch.IsChecked = false;
    }

    private void OnDeleteSelectedChaptersClick(object? sender, RoutedEventArgs e) =>
        Vm?.DeleteCheckedChapters();

    private void OnDeleteAllChaptersClick(object? sender, RoutedEventArgs e) =>
        Vm?.DeleteAllChapters();

    // ─── Images tab ─────────────────────────────────────────────────────────

    private void OnSelectAllImagesClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        foreach (var img in Vm.Images) img.IsChecked = true;
    }

    private void OnDeleteSelectedImagesClick(object? sender, RoutedEventArgs e) =>
        Vm?.DeleteCheckedImages();

    private async void OnSetCoverClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.SetSelectedImageAsCoverAsync();
    }

    private async void OnAddExternalImageClick(object? sender, RoutedEventArgs e)
    {
        var tl = TopLevel.GetTopLevel(this);
        if (tl == null || Vm == null) return;
        var files = await tl.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Seleccionar imagen",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Imágenes") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.gif" } }
            }
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) Vm.AddExternalImage(path);
    }

    // Bug 6: open image preview window with page render
    private async void OnPreviewImageClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || sender is not Button btn) return;
        if (btn.DataContext is not ImageMeta img) return;

        var tl = TopLevel.GetTopLevel(this) as Window;
        if (tl == null) return;

        var bmp = img.Page >= 0
            ? await Vm._loader.GetPageImageAsync(img.Page, 1.5f)
            : null;

        if (bmp == null) { Vm.ImagesStatusText = "⚠ No se pudo cargar la imagen"; return; }

        var win = new ImagePreviewWindow(bmp, img.DisplayInfo);
        await win.ShowDialog(tl);
    }

    // ─── Full text tab ──────────────────────────────────────────────────────

    private void OnTvSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return) SearchInFullText();
    }

    private void OnTvSearchClick(object? sender, RoutedEventArgs e) => SearchInFullText();

    private void SearchInFullText()
    {
        var search = this.FindControl<TextBox>("TvSearch")?.Text ?? "";
        var tv     = this.FindControl<TextBox>("TvText");
        if (tv == null || string.IsNullOrWhiteSpace(search)) return;
        var text = tv.Text ?? "";
        var idx  = text.IndexOf(search, StringComparison.OrdinalIgnoreCase);
        if (idx >= 0) { tv.SelectionStart = idx; tv.SelectionEnd = idx + search.Length; }
    }

    private void OnTvMarkChapterClick(object? sender, RoutedEventArgs e)
    {
        var tv = this.FindControl<TextBox>("TvText");
        if (tv == null || Vm == null) return;
        var s        = tv.SelectionStart;
        var end      = tv.SelectionEnd;
        if (s == end) return;
        var selected = (tv.Text ?? "")[s..end].Trim();
        if (!string.IsNullOrEmpty(selected)) Vm.AddChapterFromText(selected);
    }

    // ─── Meta tab ───────────────────────────────────────────────────────────

    private async void OnSelectCoverClick(object? sender, RoutedEventArgs e)
    {
        var tl = TopLevel.GetTopLevel(this);
        if (tl == null || Vm == null) return;
        var files = await tl.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Seleccionar portada",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Imágenes") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg" } }
            }
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) Vm.MetaCoverPath = path;
    }

    // ─── Convert ────────────────────────────────────────────────────────────

    private async void OnConvertClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var tl = TopLevel.GetTopLevel(this) as Window;

        try
        {
            // Show preview window before converting
            if (tl != null)
            {
                // Load cover bitmap (quick, UI-thread safe)
                Avalonia.Media.Imaging.Bitmap? coverBmp = null;
                if (!string.IsNullOrEmpty(Vm.State.CoverPath) &&
                    System.IO.File.Exists(Vm.State.CoverPath))
                {
                    try { coverBmp = new Avalonia.Media.Imaging.Bitmap(Vm.State.CoverPath); } catch { }
                }
                else if (Vm.Images.Count > 0 && Vm.Images[0].Page >= 0)
                {
                    try { coverBmp = await Vm._loader.GetPageImageAsync(Vm.Images[0].Page, 0.5f); } catch { }
                }

                // Pass only already-loaded EditedTexts for snippets (no background thread needed)
                var preview = new EpubPreviewWindow(Vm.State, Vm.State.EditedTexts, coverBmp);
                var result  = await preview.ShowDialog<bool?>(tl);
                if (result != true) return;
            }

            await Vm.ConvertToEpubAsync();
        }
        catch (Exception ex)
        {
            if (Vm != null) Vm.StatusText = $"Error al convertir: {ex.Message}";
        }
    }
}
