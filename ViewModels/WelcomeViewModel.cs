using System;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace EpubConverter.ViewModels;

public partial class WelcomeViewModel : ViewModelBase
{
    private readonly Action<string, string> _onNew;
    private readonly Action<string> _onOpen;

    [ObservableProperty] private string _newTitle = "";
    [ObservableProperty] private string _newVolume = "";

    public WelcomeViewModel(Action<string, string> onNew, Action<string> onOpen)
    {
        _onNew = onNew;
        _onOpen = onOpen;
    }

    [RelayCommand]
    private void CreateProject()
    {
        if (string.IsNullOrWhiteSpace(NewTitle)) return;
        _onNew(NewTitle.Trim(), NewVolume.Trim());
    }

    // Called from code-behind after file picker
    public void OpenProject(string path) => _onOpen(path);
}
