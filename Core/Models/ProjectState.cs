using System.Collections.Generic;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace EpubConverter.Core.Models;

public class ProjectState
{
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public string Volume { get; set; } = "";
    public string Language { get; set; } = "es";
    public string Description { get; set; } = "";
    public string Isbn { get; set; } = "";
    public string CoverPath { get; set; } = "";
    public string? PdfPath { get; set; }
    public bool IsTxt { get; set; }

    public List<ChapterItem> TreeItems { get; set; } = new();
    public Dictionary<int, string> OcrTexts { get; set; } = new();
    public Dictionary<int, string> EditedTexts { get; set; } = new();
    public Dictionary<int, List<Annotation>> Annotations { get; set; } = new();
    public List<ImageMeta> ImagesMeta { get; set; } = new();
    public ChapterStrategies ChapterStrategies { get; set; } = new();

    public int LastPageViewed { get; set; }
    public int AnnotationCounter { get; set; }
    public int? CoverImgIndex { get; set; }

    [JsonIgnore]
    public byte[]? PdfData { get; set; }
    [JsonIgnore]
    public string? EmbeddedPdfName { get; set; }
}

public partial class ChapterItem : ObservableObject
{
    public string Type { get; set; } = "chapter";

    [ObservableProperty] private string _title = "";
    public int Page { get; set; }
    public double Confidence { get; set; } = 1.0;
    public string? Strategy { get; set; }
    public bool Manual { get; set; }

    [JsonIgnore] [ObservableProperty] private bool _isChecked;

    [JsonIgnore]
    public string DisplayTitle => Title;

    [JsonIgnore]
    public string PageDisplay => (Page + 1).ToString();

    [JsonIgnore]
    public string ConfidenceColor => Confidence >= 0.8 ? "#3fb950"
                                   : Confidence >= 0.5 ? "#d29922"
                                   : "#f85149";
}

public partial class ImageMeta : ObservableObject
{
    public string? Id { get; set; }
    public int Page { get; set; } = -1;
    public int Index { get; set; }
    public string Ext { get; set; } = "png";
    public int Width { get; set; }
    public int Height { get; set; }
    public int SizeKb { get; set; }
    public int? Xref { get; set; }
    public bool IsCover { get; set; }
    public string? Filename { get; set; }
    public string? FilePath { get; set; }

    [JsonIgnore] [ObservableProperty] private bool _isChecked;

    [JsonIgnore]
    public byte[]? Data { get; set; }

    [JsonIgnore]
    public string DisplayInfo
    {
        get
        {
            if (!string.IsNullOrEmpty(FilePath))
                return System.IO.Path.GetFileName(FilePath);
            var coverMark = IsCover ? " ★" : "";
            return $"Pág.{Page + 1} · {Width}×{Height} · {Ext.ToUpper()}{coverMark}";
        }
    }
}

public class Annotation
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public string Note { get; set; } = "";
}

public class ChapterStrategies
{
    public bool AllCaps { get; set; } = true;
    public bool Keywords { get; set; } = true;
    public bool Numbered { get; set; } = true;
    public bool FontSize { get; set; } = true;
    public bool Decorated { get; set; } = true;
    public bool ShortIsolated { get; set; } = true;
    public bool NoPunct { get; set; } = true;
}
