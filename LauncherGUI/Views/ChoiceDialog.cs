using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace LauncherGUI.Views
{
    /// <summary>A small question with a few answers; the first answer is the default and Escape picks the last.</summary>
    public sealed class ChoiceDialog : Window
    {
        private ChoiceDialog(string title, string message, string[] answers)
        {
            Title = "Launcher";
            SizeToContent = SizeToContent.WidthAndHeight;
            CanResize = false;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            MinWidth = 360;
            MaxWidth = 520;

            StackPanel buttons = new()
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 18, 0, 0)
            };
            for (int index = 0; index < answers.Length; index++)
            {
                string answer = answers[index];
                Button button = new()
                {
                    Content = answer,
                    MinWidth = 88,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    IsDefault = index == 0,
                    IsCancel = index == answers.Length - 1
                };
                if (index == 0)
                    button.Classes.Add("accent");
                button.Click += (_, _) => Close(answer);
                buttons.Children.Add(button);
            }

            StackPanel body = new()
            {
                Margin = new Thickness(22, 18, 22, 16),
                Spacing = 6
            };
            body.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 16,
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });
            body.Children.Add(new TextBlock
            {
                Text = message,
                Opacity = 0.75,
                TextWrapping = TextWrapping.Wrap
            });
            body.Children.Add(buttons);
            Content = body;
            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                    Close(answers[^1]);
            };
        }

        public static Task<string?> ShowAsync(Window owner, string title, string message, params string[] answers)
            => new ChoiceDialog(title, message, answers).ShowDialog<string?>(owner);
    }
}
