using System;
using CommunityToolkit.Mvvm.ComponentModel;
using EpubConverter.Core.Models;
using EpubConverter.Core.Services;

namespace EpubConverter.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    [ObservableProperty] private ViewModelBase _currentView = null!;

    public MainWindowViewModel()
    {
        CurrentView = new WelcomeViewModel(ShowWorkspaceNew, ShowWorkspaceOpen);
    }

    private void ShowWorkspaceNew(string title, string volume)
    {
        var state = new ProjectState { Title = title, Volume = volume };
        LoadWorkspace(state, null);
    }

    private void ShowWorkspaceOpen(string path)
    {
        var state = ProjectManagerService.Load(path);
        LoadWorkspace(state, path);
    }

    private void LoadWorkspace(ProjectState state, string? projectPath)
    {
        var vm = new WorkspaceViewModel(state, projectPath, GoBack);
        CurrentView = vm;
        _ = SafeInitAsync(vm);
    }

    private static async System.Threading.Tasks.Task SafeInitAsync(WorkspaceViewModel vm)
    {
        try { await vm.InitializeAsync(); }
        catch (Exception ex) { vm.StatusText = $"Error al cargar: {ex.Message}"; }
    }

    private void GoBack()
    {
        CurrentView = new WelcomeViewModel(ShowWorkspaceNew, ShowWorkspaceOpen);
    }
}
