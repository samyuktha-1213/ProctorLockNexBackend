using System.Windows.Controls;
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Highlighting;
using System.Collections.Generic;
using System.Runtime.Versioning;
using System.Runtime.InteropServices;
using System.Linq;
using System;
using System.Windows.Documents;
using System.Windows.Controls.Primitives;

namespace SafeExamBrowser
{
    public partial class CodingQuestionUserControl : UserControl
    {
        private TextEditor codeEditor;
        private CodingQuestion currentQuestion;
        private bool isDarkTheme = false;
        private readonly SolidColorBrush darkBackground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E1E1E"));
        private readonly SolidColorBrush darkForeground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D4D4D4"));
        private readonly SolidColorBrush darkBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3E3E42"));
        private readonly SolidColorBrush darkLineNumbers = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#858585"));
        private readonly SolidColorBrush lightBackground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFFFFF"));
        private readonly SolidColorBrush lightForeground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E1E1E"));
        private readonly SolidColorBrush lightBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E0E0E0"));
        private readonly SolidColorBrush lightLineNumbers = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#237893"));
        private readonly SolidColorBrush headerBackground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F8F9FA"));
        private readonly SolidColorBrush headerBorder = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E0E0E0"));
        private Dictionary<string, string> languageToDefinition = new Dictionary<string, string>
        {
            { "C#", "C#" },
            { "Java", "Java" },
            { "Python", "Python" }
        };

        public CodingQuestionUserControl()
        {
            InitializeComponent();
            if (OperatingSystem.IsWindowsVersionAtLeast(7))
            {
                InitializeCodeEditor();
                languageSelector.SelectedIndex = 0; // Default to C#
            }
            else
            {
                throw new PlatformNotSupportedException("Code editor is only supported on Windows 7.0 and later.");
            }
        }

        public void Dispose()
        {
            try
            {
                if (codeEditor != null)
                {
                    // Clear the text to release memory
                    codeEditor.Text = string.Empty;
                    
                    // Remove from parent to release resources
                    if (codeEditorBorder != null && codeEditorBorder.Child == codeEditor)
                    {
                        codeEditorBorder.Child = null;
                    }
                    
                    // Clear the reference
                    codeEditor = null;
                }
                
                // Clear other references
                currentQuestion = null;
                examplesStackPanel?.Children.Clear();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error disposing CodingQuestionUserControl: {ex.Message}");
            }
        }

        [SupportedOSPlatform("windows7.0")]
        private void InitializeCodeEditor()
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(7))
            {
                throw new PlatformNotSupportedException("Code editor is only supported on Windows 7.0 and later.");
            }

            // Create and configure the code editor
            codeEditor = new TextEditor
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 14,
                ShowLineNumbers = true,
                SyntaxHighlighting = HighlightingManager.Instance.GetDefinition("C#"),
                WordWrap = true,
                Background = lightBackground,
                Foreground = lightForeground,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(10),
                Options = {
                    EnableEmailHyperlinks = false,
                    EnableHyperlinks = false,
                    EnableVirtualSpace = false,
                    ShowSpaces = false,
                    ShowTabs = false,
                    ShowEndOfLine = false,
                    EnableTextDragDrop = false
                }
            };

            // Add the editor to the named border
            codeEditorBorder.Child = codeEditor;
        }

        [SupportedOSPlatform("windows7.0")]
        public void LoadQuestion(CodingQuestion question)
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(7))
            {
                throw new PlatformNotSupportedException("Code editor is only supported on Windows 7.0 and later.");
            }

            if (question != null)
            {
                currentQuestion = question;
                
                // Format the problem description with bold question number
                problemDescriptionTextBlock.Inlines.Clear();
                string description = question.ProblemDescription;
                int colonIndex = description.IndexOf(':');
                if (colonIndex > 0)
                {
                    string questionNumber = description.Substring(0, colonIndex + 1);
                    string restOfDescription = description.Substring(colonIndex + 1);
                    
                    var boldRun = new Run(questionNumber) { FontWeight = FontWeights.Bold };
                    var normalRun = new Run(restOfDescription);
                    
                    problemDescriptionTextBlock.Inlines.Add(boldRun);
                    problemDescriptionTextBlock.Inlines.Add(normalRun);
                }
                else
                {
                    problemDescriptionTextBlock.Text = description;
                }

                inputSpecificationTextBlock.Text = question.InputSpecification;
                outputSpecificationTextBlock.Text = question.OutputSpecification;

                // Display examples
                examplesStackPanel.Children.Clear();
                foreach (var example in question.Examples)
                {
                    var examplePanel = new StackPanel();
                    examplePanel.Style = (Style)FindResource("ExamplePanelStyle");
                    
                    var inputBlock = new TextBlock 
                    { 
                        Text = $"Input: {example.Input}",
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1976D2"))
                    };
                    
                    var outputBlock = new TextBlock 
                    { 
                        Text = $"Output: {example.Output}",
                        Margin = new Thickness(0, 5, 0, 0),
                        Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#388E3C"))
                    };

                    examplePanel.Children.Add(inputBlock);
                    examplePanel.Children.Add(outputBlock);
                    examplesStackPanel.Children.Add(examplePanel);
                }

                // Initialize code editor with the initial code
                if (codeEditor != null)
                {
                    codeEditor.Text = question.InitialCode;
                    codeEditor.Focus();
                }
            }
        }

        [SupportedOSPlatform("windows7.0")]
        public string GetCurrentCode()
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(7))
            {
                throw new PlatformNotSupportedException("Code editor is only supported on Windows 7.0 and later.");
            }
            return codeEditor?.Text ?? string.Empty;
        }

        [SupportedOSPlatform("windows7.0")]
        private void LanguageSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (languageSelector.SelectedItem is ComboBoxItem selectedItem && codeEditor != null)
            {
                string language = selectedItem.Content.ToString();
                if (languageToDefinition.TryGetValue(language, out string definition))
                {
                    codeEditor.SyntaxHighlighting = HighlightingManager.Instance.GetDefinition(definition);
                }
            }
        }

        [SupportedOSPlatform("windows7.0")]
        private void WordWrapCheckBox_Click(object sender, RoutedEventArgs e)
        {
            if (codeEditor != null)
            {
                codeEditor.WordWrap = wordWrapCheckBox.IsChecked ?? false;
            }
        }

        [SupportedOSPlatform("windows7.0")]
        private void LineNumbersCheckBox_Click(object sender, RoutedEventArgs e)
        {
            if (codeEditor != null)
            {
                codeEditor.ShowLineNumbers = lineNumbersCheckBox.IsChecked ?? false;
            }
        }

        private void ApplyTheme()
        {
            if (OperatingSystem.IsWindowsVersionAtLeast(7))
            {
                if (isDarkTheme)
                {
                    // Editor styling
                    codeEditor.Background = darkBackground;
                    codeEditor.Foreground = darkForeground;
                    codeEditorBorder.Background = darkBackground;
                    codeEditorBorder.BorderBrush = darkBorder;
                    
                    // Keep header light
                    editorHeader.Background = headerBackground;
                    editorHeader.BorderBrush = headerBorder;
                    
                    // Update line number margins color for dark theme
                    if (codeEditor.TextArea?.TextView != null)
                    {
                        codeEditor.TextArea.TextView.LinkTextForegroundBrush = new SolidColorBrush(Colors.LightBlue);
                    }
                    codeEditor.LineNumbersForeground = darkLineNumbers;

                    // Update the selection colors
                    codeEditor.TextArea.SelectionBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#264F78"));
                    codeEditor.TextArea.SelectionForeground = darkForeground;

                    // Keep checkbox colors dark for contrast
                    wordWrapCheckBox.Foreground = lightForeground;
                    lineNumbersCheckBox.Foreground = lightForeground;
                }
                else
                {
                    // Editor styling
                    codeEditor.Background = lightBackground;
                    codeEditor.Foreground = lightForeground;
                    codeEditorBorder.Background = lightBackground;
                    codeEditorBorder.BorderBrush = lightBorder;
                    
                    // Header styling (same as dark theme)
                    editorHeader.Background = headerBackground;
                    editorHeader.BorderBrush = headerBorder;
                    
                    // Reset line number margins color for light theme
                    if (codeEditor.TextArea?.TextView != null)
                    {
                        codeEditor.TextArea.TextView.LinkTextForegroundBrush = new SolidColorBrush(Colors.Blue);
                    }
                    codeEditor.LineNumbersForeground = lightLineNumbers;

                    // Update the selection colors
                    codeEditor.TextArea.SelectionBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ADD6FF"));
                    codeEditor.TextArea.SelectionForeground = lightForeground;

                    // Update checkbox colors
                    wordWrapCheckBox.Foreground = lightForeground;
                    lineNumbersCheckBox.Foreground = lightForeground;
                }
            }
        }

        private void DarkThemeToggle_Click(object sender, RoutedEventArgs e)
        {
            if (codeEditor != null)
            {
                isDarkTheme = darkThemeToggle.IsChecked ?? false;
                ApplyTheme();
            }
        }

        private void CompileAndTestButton_Click(object sender, RoutedEventArgs e)
        {
            if (currentQuestion == null)
            {
                MessageBox.Show("No question loaded!", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

#if NET6_0_OR_GREATER
            if (!OperatingSystem.IsWindowsVersionAtLeast(7))
            {
                MessageBox.Show("This feature is only supported on Windows 7.0 and later.", "Platform Not Supported", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
#endif

            string userCode = GetCurrentCode();
            if (string.IsNullOrWhiteSpace(userCode))
            {
                MessageBox.Show("Please write some code before testing!", "Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Get test cases based on the current question
            var testCases = GetTestCases();
            
            // Create and show the test cases window
            var testCasesWindow = new Window
            {
                Title = "Test Cases",
                Width = 500,  // Reduced from 600
                Height = 600, // Reduced from 700
                MinWidth = 400,
                MinHeight = 400,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.CanResize,
                Owner = Window.GetWindow(this),
                ShowInTaskbar = false,
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F5F5F5"))
            };

            // Create the main scroll viewer
            var scrollViewer = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(0)
            };

            // Create the main stack panel
            var mainPanel = new StackPanel
            {
                Margin = new Thickness(0)
            };

            // Add header section
            var headerBorder = new Border
            {
                Background = new SolidColorBrush(Colors.White),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E0E0E0")),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(20, 15, 20, 15)
            };

            var headerBlock = new TextBlock
            {
                Text = "Test Cases Overview",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1976D2"))
            };
            headerBorder.Child = headerBlock;
            mainPanel.Children.Add(headerBorder);

            // Content container
            var contentPanel = new StackPanel
            {
                Margin = new Thickness(20)
            };

            // Add test cases
            for (int i = 0; i < testCases.Count; i++)
            {
                var testCasePanel = CreateTestCasePanel(testCases[i], i + 1);
                contentPanel.Children.Add(testCasePanel);
            }

            // Add note section
            var notePanel = CreateNotePanel();
            contentPanel.Children.Add(notePanel);

            mainPanel.Children.Add(contentPanel);
            scrollViewer.Content = mainPanel;

            // Create a grid to hold the scroll viewer and buttons
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid.SetRow(scrollViewer, 0);
            grid.Children.Add(scrollViewer);

            // Add button panel
            var buttonPanel = new Border
            {
                Background = new SolidColorBrush(Colors.White),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E0E0E0")),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(20, 12, 20, 12)
            };

            var closeButton = new Button
            {
                Content = "Close",
                Width = 90,
                Height = 32,
                HorizontalAlignment = HorizontalAlignment.Right,
                Style = (Style)FindResource("ActionButtonStyle"),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2196F3"))
            };
            closeButton.Click += (s, args) => testCasesWindow.Close();

            buttonPanel.Child = closeButton;
            Grid.SetRow(buttonPanel, 1);
            grid.Children.Add(buttonPanel);

            testCasesWindow.Content = grid;
            testCasesWindow.ShowDialog();
        }

        // Helper method to create a test case panel
        private Border CreateTestCasePanel(CodingExample testCase, int testCaseNumber)
        {
            var testCasePanel = new Border
            {
                Background = new SolidColorBrush(Colors.White),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E0E0E0")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(15),
                Margin = new Thickness(0, 0, 0, 10)
            };

            var testCaseContent = new StackPanel();

            // Test case number
            var testCaseHeader = new TextBlock
            {
                Text = $"Test Case #{testCaseNumber}",
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#424242")),
                Margin = new Thickness(0, 0, 0, 10)
            };
            testCaseContent.Children.Add(testCaseHeader);

            // Input
            var inputBlock = new TextBlock
            {
                Text = "Input:",
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1976D2")),
                Margin = new Thickness(0, 0, 0, 5)
            };
            testCaseContent.Children.Add(inputBlock);

            var inputValueBlock = new TextBlock
            {
                Text = testCase.Input,
                Margin = new Thickness(15, 0, 0, 10),
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Consolas")
            };
            testCaseContent.Children.Add(inputValueBlock);

            // Output
            var outputBlock = new TextBlock
            {
                Text = "Expected Output:",
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#388E3C")),
                Margin = new Thickness(0, 0, 0, 5)
            };
            testCaseContent.Children.Add(outputBlock);

            var outputValueBlock = new TextBlock
            {
                Text = testCase.Output,
                Margin = new Thickness(15, 0, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                FontFamily = new FontFamily("Consolas")
            };
            testCaseContent.Children.Add(outputValueBlock);

            testCasePanel.Child = testCaseContent;
            return testCasePanel;
        }

        // Helper method to create the note panel
        private Border CreateNotePanel()
        {
            var notePanel = new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E3F2FD")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#90CAF9")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(15),
                Margin = new Thickness(0, 10, 0, 0)
            };

            var noteContent = new StackPanel();
            
            var noteHeader = new TextBlock
            {
                Text = "Important Notes",
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1565C0")),
                Margin = new Thickness(0, 0, 0, 10)
            };
            noteContent.Children.Add(noteHeader);

            var notes = new[]
            {
                "• Your code must pass all test cases to be considered correct",
                "• The actual testing will be performed during submission",
                "• Make sure to handle edge cases appropriately",
                "• Time and space complexity will be evaluated"
            };

            foreach (var note in notes)
            {
                var noteBlock = new TextBlock
                {
                    Text = note,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 5),
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1976D2"))
                };
                noteContent.Children.Add(noteBlock);
            }

            notePanel.Child = noteContent;
            return notePanel;
        }

        private List<CodingExample> GetTestCases()
        {
            // Get problem-specific test cases
            if (currentQuestion.ProblemDescription.Contains("Reverse a String"))
            {
                return new List<CodingExample>
                {
                    // Original examples
                    new CodingExample { Input = "s = \"hello123\"", Output = "\"321olleh\"" },
                    new CodingExample { Input = "s = \"OpenAI!\"", Output = "\"!IAnepO\"" },
                    // Additional test cases
                    new CodingExample { Input = "s = \"\"", Output = "\"\"" },  // Empty string
                    new CodingExample { Input = "s = \"a\"", Output = "\"a\"" }, // Single character
                    new CodingExample { Input = "s = \"12345\"", Output = "\"54321\"" }, // Only numbers
                    new CodingExample { Input = "s = \"A man, a plan, a canal: Panama\"", Output = "\"amanaP :lanac a ,nalp a ,nam A\"" }, // With spaces and punctuation
                    new CodingExample { Input = "s = \"🌟Hello World!✨\"", Output = "\"✨!dlroW olleH🌟\"" } // With special characters
                };
            }
            else if (currentQuestion.ProblemDescription.Contains("Pyramid Sum"))
            {
                return new List<CodingExample>
                {
                    // Original examples
                    new CodingExample { Input = "n = 3", Output = "17" },
                    new CodingExample { Input = "n = 4", Output = "36" },
                    // Additional test cases
                    new CodingExample { Input = "n = 1", Output = "1" }, // Minimum case
                    new CodingExample { Input = "n = 2", Output = "6" }, // Small case
                    new CodingExample { Input = "n = 5", Output = "65" }, // Medium case
                    new CodingExample { Input = "n = 6", Output = "106" }, // Larger case
                    new CodingExample { Input = "n = 10", Output = "385" } // Even larger case
                };
            }
            else
            {
                return new List<CodingExample>
                {
                    new CodingExample { Input = "No test cases available", Output = "No test cases available" }
                };
            }
        }

        private void SubmitCodeButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Show confirmation dialog
                var result = MessageBox.Show(
                    "Are you sure you want to submit your exam? You cannot go back once submitted.",
                    "Confirm Submission",
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Question);

                if (result == MessageBoxResult.OK)
                {
                    // Show completion message
                    MessageBox.Show(
                        "Congratulations! You have completed the exam.",
                        "Exam Completed",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    
                    // Force immediate shutdown
                    Environment.Exit(0);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "An error occurred while submitting the exam. Please try again.",
                    "Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }
} 