using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using LauncherGUI.ViewModels;

namespace LauncherGUI.Views
{
    /// <summary>The GUI's own settings. Each change applies and is saved as it is made, so the window has only Done.</summary>
    public partial class SettingsWindow : Window
    {
        /// <summary>For the XAML previewer only.</summary>
        public SettingsWindow()
        {
            InitializeComponent();
        }
        public SettingsWindow(SettingsViewModel model)
        {
            InitializeComponent();
            DataContext = model;
            KeyDown += Window_KeyDown;
        }

        private void Window_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }
        private void Done_Click(object? sender, RoutedEventArgs e)
            => Close();
        private void Reset_Click(object? sender, RoutedEventArgs e)
            => (DataContext as SettingsViewModel)?.Reset();
    }
}
