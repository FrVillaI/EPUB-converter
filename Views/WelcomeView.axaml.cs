using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using EpubConverter.ViewModels;

namespace EpubConverter.Views;

public partial class WelcomeView : UserControl
{
    public WelcomeView()
    {
        InitializeComponent();
    }

    private async void OnOpenProjectClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Abrir proyecto EPUB",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Proyecto EPUB") { Patterns = new[] { "*.epubproj" } },
                FilePickerFileTypes.All
            }
        });

        var file = files.FirstOrDefault();
        if (file == null) return;

        var path = file.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path) && DataContext is WelcomeViewModel vm)
            vm.OpenProject(path);
    }
}
