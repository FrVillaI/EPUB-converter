using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace EpubConverter.Views;

public partial class ImagePreviewWindow : Window
{
    private double _zoom = 1.0;

    public ImagePreviewWindow(Bitmap bmp, string info)
    {
        InitializeComponent();
        PreviewImg.Source = bmp;
        LblInfo.Text      = info;
    }

    private void ApplyZoom()
    {
        // ScaleTransform was set in AXAML; retrieve it at runtime
        if (PreviewImg.RenderTransform is Avalonia.Media.ScaleTransform st)
        {
            st.ScaleX = _zoom;
            st.ScaleY = _zoom;
        }
        LblZoom.Text = $"{(int)(_zoom * 100)}%";
    }

    private void OnZoomIn(object? sender, RoutedEventArgs e)
    {
        _zoom = System.Math.Min(_zoom + 0.25, 4.0);
        ApplyZoom();
    }

    private void OnZoomOut(object? sender, RoutedEventArgs e)
    {
        _zoom = System.Math.Max(_zoom - 0.25, 0.25);
        ApplyZoom();
    }

    private void OnZoomReset(object? sender, RoutedEventArgs e)
    {
        _zoom = 1.0;
        ApplyZoom();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
