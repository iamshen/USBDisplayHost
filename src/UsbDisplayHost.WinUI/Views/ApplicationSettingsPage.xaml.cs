using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using UsbDisplayHost.Core.Configuration;
using UsbDisplayHost.WinUI.ViewModels;

namespace UsbDisplayHost.WinUI.Views;

public sealed partial class ApplicationSettingsPage : Page
{
    private const double TwoColumnMinimumWidth = 760;
    private ApplicationSettingsPageViewModel? ViewModel { get; set; }
    private bool uiOnly;

    public ApplicationSettingsPage()
    {
        InitializeComponent();
    }

    internal void InitializeView(ApplicationSettingsPageViewModel viewModel, bool uiOnly)
    {
        this.uiOnly = uiOnly;
        ViewModel = viewModel;
        DataContext = viewModel;
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ApplicationSettingsPageViewModel.Appearance)) { RefreshAppearance(); }
        };
        RefreshAppearance();
        Bindings.Update();
    }

    private void OnAppearanceChanged(object sender, SelectionChangedEventArgs args)
    {
        if (ViewModel is { CanEdit: true } model && AppearanceBox.SelectedIndex >= 0)
        {
            model.Appearance = AppearanceBox.SelectedIndex == 1 ? ApplicationAppearance.WarmBrown : ApplicationAppearance.DeepBlue;
        }
    }

    private void RefreshAppearance() =>
        AppearanceBox.SelectedIndex = ViewModel?.Appearance == ApplicationAppearance.WarmBrown ? 1 : 0;

    private Visibility FeedbackVisibility(string status, string error, bool busy, bool unconfirmed) =>
        busy || unconfirmed || !string.IsNullOrEmpty(status) || !string.IsNullOrEmpty(error)
            ? Visibility.Visible : Visibility.Collapsed;

    private bool CanEditStartup(bool canEdit) => canEdit && !uiOnly;
    private bool UpdateOptInEnabled(bool canEdit, bool hasUpdateAction) => canEdit && hasUpdateAction;

    private Visibility ModeRequirementVisibility(bool canEdit, bool canEditStartupMode, bool canEditExitMode) =>
        canEdit && (!canEditStartupMode || !canEditExitMode) ? Visibility.Visible : Visibility.Collapsed;

    private Visibility ReloadVisibility(string error, bool hasUnconfirmedSave) =>
        !string.IsNullOrEmpty(error) && !hasUnconfirmedSave ? Visibility.Visible : Visibility.Collapsed;

    private void OnSettingsLayoutSizeChanged(object sender, SizeChangedEventArgs args)
    {
        bool stacked = args.NewSize.Width < TwoColumnMinimumWidth;
        SettingsLayout.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        SettingsLayout.ColumnSpacing = stacked ? 0 : 26;
        SettingsLayout.RowSpacing = stacked ? 24 : 0;
        Grid.SetColumn(UpdateSettings, stacked ? 0 : 1);
        Grid.SetRow(UpdateSettings, stacked ? 1 : 0);
        UpdateSettings.Padding = stacked ? new Thickness(0, 18, 0, 0) : new Thickness(39, 0, 0, 0);
        UpdateSettings.MinHeight = stacked ? 0 : 464;
    }
}
