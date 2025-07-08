using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SafeExamBrowser
{
    public partial class CustomDialog : Window
    {
        public CustomDialogResult Result { get; private set; }

        public CustomDialog(string message, string title, CustomDialogButtons buttons, CustomDialogIcon icon)
        {
            InitializeComponent();

            TitleTextBlock.Text = title;
            MessageTextBlock.Text = message;
            SetIcon(icon);
            AddButtons(buttons);
        }

        private void SetIcon(CustomDialogIcon icon)
        {
            // You would typically use different icons based on the type of message.
            // For simplicity, I'll just set the text for now.
            switch (icon)
            {
                case CustomDialogIcon.Information:
                    IconTextBlock.Text = "ℹ️"; // Information icon
                    break;
                case CustomDialogIcon.Warning:
                    IconTextBlock.Text = "⚠️"; // Warning icon
                    break;
                case CustomDialogIcon.Error:
                    IconTextBlock.Text = "❌"; // Error icon
                    break;
                case CustomDialogIcon.Question:
                    IconTextBlock.Text = "❓"; // Question icon
                    break;
                default:
                    IconTextBlock.Text = ""; // No icon
                    break;
            }
        }

        private void AddButtons(CustomDialogButtons buttons)
        {
            ButtonsPanel.Children.Clear();

            if (buttons == CustomDialogButtons.OK || buttons == CustomDialogButtons.OKCancel)
            {
                AddButton("OK", CustomDialogResult.OK);
            }
            if (buttons == CustomDialogButtons.YesNo || buttons == CustomDialogButtons.YesNoCancel)
            {
                AddButton("Yes", CustomDialogResult.Yes);
                AddButton("No", CustomDialogResult.No);
            }
            if (buttons == CustomDialogButtons.OKCancel || buttons == CustomDialogButtons.YesNoCancel)
            {
                AddButton("Cancel", CustomDialogResult.Cancel);
            }
        }

        private void AddButton(string content, CustomDialogResult result)
        {
            var button = new Button
            {
                Content = content,
                Tag = result,
                Padding = new Thickness(15, 5, 15, 5),
                Margin = new Thickness(5, 0, 0, 0)
            };
            button.Click += Button_Click;
            ButtonsPanel.Children.Add(button);
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is CustomDialogResult)
            {
                Result = (CustomDialogResult)button.Tag;
                DialogResult = true; // This will close the window
            }
        }
    }

    public enum CustomDialogResult
    {
        None,
        OK,
        Cancel,
        Yes,
        No
    }

    public enum CustomDialogButtons
    {
        OK,
        OKCancel,
        YesNo,
        YesNoCancel
    }

    public enum CustomDialogIcon
    {
        None,
        Information,
        Warning,
        Error,
        Question
    }
} 