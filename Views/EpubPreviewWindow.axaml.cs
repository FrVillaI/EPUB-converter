using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using EpubConverter.Core.Models;

namespace EpubConverter.Views;

public partial class EpubPreviewWindow : Window
{
    public EpubPreviewWindow(
        ProjectState state,
        Dictionary<int, string> resolvedTexts,
        Bitmap? coverBitmap)
    {
        InitializeComponent();

        // Meta header
        LblTitle.Text  = string.IsNullOrWhiteSpace(state.Title) ? "(Sin título)" : state.Title;
        LblAuthor.Text = string.IsNullOrWhiteSpace(state.Author) ? "(Sin autor)" : state.Author;

        int chCount  = state.TreeItems.Count;
        int imgCount = state.ImagesMeta.Count;
        int pgCount  = resolvedTexts.Count;
        LblStats.Text = $"{pgCount} páginas · {chCount} capítulo(s) · {imgCount} imagen(es)";

        // Cover thumbnail
        if (coverBitmap != null)
            CoverThumb.Source = coverBitmap;
        else
            CoverThumb.IsVisible = false;

        // Chapter rows
        var chapters = state.TreeItems.Count > 0
            ? state.TreeItems
            : new System.Collections.Generic.List<ChapterItem>
              { new() { Title = state.Title, Page = 0 } };

        for (int i = 0; i < chapters.Count; i++)
        {
            var ch      = chapters[i];
            var nextPg  = i + 1 < chapters.Count ? chapters[i + 1].Page : int.MaxValue;

            // Build snippet from first non-empty line of chapter text
            var snippet = "";
            for (int p = ch.Page; p < nextPg && p < ch.Page + 5; p++)
            {
                if (!resolvedTexts.TryGetValue(p, out var txt)) continue;
                foreach (var line in txt.Split('\n'))
                {
                    var t = line.Trim();
                    if (t.Length > 4) { snippet = t.Length > 120 ? t[..120] + "…" : t; break; }
                }
                if (snippet.Length > 0) break;
            }

            // Count images in this chapter
            int chImgs = 0;
            foreach (var img in state.ImagesMeta)
                if (img.Page >= ch.Page && img.Page < nextPg) chImgs++;

            var row = BuildChapterRow(i + 1, ch.Title, ch.Page + 1, snippet, chImgs);
            ChaptersPanel.Children.Add(row);
        }
    }

    private static Border BuildChapterRow(int num, string title, int page, string snippet, int imageCount)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };

        var numBlock = new TextBlock
        {
            Text = $"{num}.",
            FontSize = 13,
            Foreground = new SolidColorBrush(Color.Parse("#fdb360")),
            Width = 32,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Avalonia.Thickness(0, 2, 0, 0)
        };

        var inner = new StackPanel { Spacing = 2 };
        inner.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeight.Bold,
            Foreground = new SolidColorBrush(Color.Parse("#e8eaf0")),
            TextWrapping = TextWrapping.Wrap
        });
        if (!string.IsNullOrEmpty(snippet))
            inner.Children.Add(new TextBlock
            {
                Text = snippet,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.Parse("#7a8090")),
                TextWrapping = TextWrapping.Wrap
            });

        var right = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(new TextBlock
        {
            Text = $"pág. {page}",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.Parse("#888ea0")),
            HorizontalAlignment = HorizontalAlignment.Right
        });
        if (imageCount > 0)
            right.Children.Add(new TextBlock
            {
                Text = $"{imageCount} img.",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.Parse("#7ab4d4")),
                HorizontalAlignment = HorizontalAlignment.Right
            });

        grid.Children.Add(numBlock);
        Grid.SetColumn(numBlock, 0);
        grid.Children.Add(inner);
        Grid.SetColumn(inner, 1);
        grid.Children.Add(right);
        Grid.SetColumn(right, 2);

        return new Border
        {
            Child = grid,
            Background = num % 2 == 0
                ? new SolidColorBrush(Color.Parse("#12121a"))
                : new SolidColorBrush(Color.Parse("#0e0e14")),
            Padding = new Avalonia.Thickness(10, 8),
            CornerRadius = new Avalonia.CornerRadius(4),
            Margin = new Avalonia.Thickness(0, 1)
        };
    }

    private void OnConfirm(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
