using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Interactivity;
using EpubConverter.Core.Models;

namespace EpubConverter.Views;

public partial class ImagePickerDialog : Window
{
    public ImagePickerDialog(IEnumerable<ImageMeta> images)
    {
        InitializeComponent();
        ImgList.ItemsSource = images;
        if (ImgList.ItemCount > 0) ImgList.SelectedIndex = 0;
    }

    private void OnAccept(object? sender, RoutedEventArgs e) =>
        Close(ImgList.SelectedItem as ImageMeta);

    private void OnCancel(object? sender, RoutedEventArgs e) =>
        Close(null);
}
