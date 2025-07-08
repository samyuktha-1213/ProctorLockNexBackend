using System;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Data;
using System.Globalization;
using System.Windows.Documents;
using System.Threading.Tasks;

namespace SafeExamBrowser
{
    public partial class BreakTimePage : Window
    {
        private DispatcherTimer timer;
        private DispatcherTimer loadingTimer;
        private int secondsRemaining = 30; // 3 minutes total
        private const int QUALIFICATION_PHASE_DURATION = 15; // 1.5 minutes for qualification
        private const int RESULT_PHASE_DURATION = 15; // 1.5 minutes for results

        private string nextSection;
        private const int NAVIGATION_DELAY = 5; // Show navigation message at 5 seconds remaining
        private bool isNavigationStarted = false;
        private bool? qualificationResult = null; // null = checking, true = passed, false = failed
        public bool UserQualified { get; private set; } = false; // Property to expose qualification result

        public BreakTimePage(string currentSection)
        {
            InitializeComponent();
            SetupNextSection(currentSection);
            InitializeTimer();
            InitializeLoadingAnimation();
            UpdateUI();
            
            // Set window properties for smooth transition
            this.Topmost = true;
            this.ShowInTaskbar = false;
            this.WindowStyle = WindowStyle.None;
            this.ResizeMode = ResizeMode.NoResize;
            this.WindowState = WindowState.Maximized;
            this.AllowsTransparency = true; // Allow transparency for fade effect
            this.Background = System.Windows.Media.Brushes.Transparent; // Start transparent
            
            // Add keyboard event handler
            this.PreviewKeyDown += BreakTimePage_PreviewKeyDown;
            
            // Add fade-in effect when window is loaded
            this.Loaded += (s, e) =>
            {
                // Create fade-in animation
                var fadeIn = new DoubleAnimation
                {
                    From = 0.0,
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(300)
                };
                
                this.BeginAnimation(OpacityProperty, fadeIn);
            };
        }

        private void BreakTimePage_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Prevent all keyboard input during break
            e.Handled = true;
        }

        private void InitializeLoadingAnimation()
        {
            loadingTimer = new DispatcherTimer();
            loadingTimer.Interval = TimeSpan.FromMilliseconds(50);
            loadingTimer.Tick += (s, e) =>
            {
                if (loadingRotation != null)
                {
                    loadingRotation.Angle += 10;
                }
            };
            loadingTimer.Start();
        }

        // Mock qualification check - replace with actual backend API call
        private async Task<bool> CheckUserQualification()
        {
            try
            {
                // TODO: Replace with actual API endpoint
                // var response = await _apiService.CheckQualification(userId, sectionId);
                // return response.IsQualified;
                
                // Mock implementation for now
                await Task.Delay(2000); // Simulate API call delay
                
                // For testing: Change this value to test different scenarios
               return true; // true = pass, false = fail
            }
            catch
            {
                return false; // Fail safe - treat as failed
            }
        }

        private void SetupNextSection(string currentSection)
        {
            switch (currentSection.ToLower())
            {
                case "aptitude":
                    nextSection = "technical";
                    messageDisplay.Text = "Well done on completing the Aptitude section!\n\nWe'll now check your qualification for the Technical section.";
                    
                    // Set up Technical section instructions
                    nextSectionTitle.Text = "Next Section: Technical MCQs";
                    sectionDetails.Inlines.Clear();
                    sectionDetails.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("25 Multiple Choice Questions"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("30 minutes time limit"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("1 mark per question"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Cannot return to previous section"));
                    
                    quickTips.Inlines.Clear();
                    quickTips.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Use sidebar to navigate quickly"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Mark questions for review"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Keep face visible to camera"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Answer all questions before time expires"));
                    break;
                    
                case "technical":
                    nextSection = "coding";
                    messageDisplay.Text = "Well done completing the Technical section!\n\nWe'll now check your qualification for the Coding section.";
                    
                    // Set up Coding section instructions
                    nextSectionTitle.Text = "Next Section: Coding Problems";
                    sectionDetails.Inlines.Clear();
                    sectionDetails.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("2 Programming Problems"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("1 hour time limit"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Variable scoring (test cases)"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Cannot return to previous section"));
                    
                    quickTips.Inlines.Clear();
                    quickTips.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Choose your preferred language"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Test your code thoroughly"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Keep face visible to camera"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Submit before time expires"));
                    break;
                    
                default:
                    nextSection = "end";
                    messageDisplay.Text = "Well done completing the section!\n\nWe'll now check your qualification for the next section.";
                    
                    // Generic instructions for unknown sections
                    nextSectionTitle.Text = "Next Section";
                    sectionDetails.Inlines.Clear();
                    sectionDetails.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Section details will be shown"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Time limit applies"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Follow all instructions"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Cannot return to previous section"));
                    
                    quickTips.Inlines.Clear();
                    quickTips.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Use sidebar to navigate"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Mark questions for review"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Keep face visible to camera"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("• ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Answer all questions before time expires"));
                    break;
            }
        }

        private void InitializeTimer()
        {
            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromSeconds(1);
            timer.Tick += Timer_Tick;
            timer.Start();
        }

        private async void Timer_Tick(object sender, EventArgs e)
        {
            secondsRemaining--;
            UpdateUI();

            // Phase 1: Qualification Check (First 1.5 minutes)
            if (secondsRemaining > QUALIFICATION_PHASE_DURATION)
            {
                // Still in qualification phase
                if (qualificationResult == null && secondsRemaining == QUALIFICATION_PHASE_DURATION + 1)
                {
                    // Start qualification check
                    qualificationResult = await CheckUserQualification();
                }
            }
            // Phase 2: Show Results (Last 1.5 minutes)
            else if (secondsRemaining <= QUALIFICATION_PHASE_DURATION && secondsRemaining > 0)
            {
                if (qualificationResult.HasValue)
                {
                    ShowQualificationResult(qualificationResult.Value);
                }
            }

            // Show navigation message when 5 seconds remaining
            if (secondsRemaining <= NAVIGATION_DELAY && !isNavigationStarted)
            {
                isNavigationStarted = true;
                
                // Show navigation warning
                navigationWarning.Visibility = Visibility.Visible;
                
                // Update navigation message based on result
                if (qualificationResult == true)
                {
                    navigationMessage.Text = "Preparing to navigate to next section...";
                }
                else
                {
                    navigationMessage.Text = "Preparing to end exam session...";
                }
            }

            // Close when timer reaches 0
            if (secondsRemaining <= 0)
            {
                timer.Stop();
                if (loadingTimer != null) loadingTimer.Stop();
                
                // If user failed, exit immediately
                if (qualificationResult == false)
                {
                    // Force exit immediately without any delays
                    Environment.Exit(0);
                }
                else
                {
                    // User qualified - proceed to next section
                    this.DialogResult = true;
                    
                    // Create fade-out animation
                    var fadeOut = new DoubleAnimation
                    {
                        From = 1.0,
                        To = 0.0,
                        Duration = TimeSpan.FromMilliseconds(200)
                    };
                    
                    fadeOut.Completed += (s, e) =>
                    {
                        this.Close();
                    };
                    
                    this.BeginAnimation(OpacityProperty, fadeOut);
                }
            }
        }

        private void ShowQualificationResult(bool passed)
        {
            // Store the qualification result
            UserQualified = passed;
            
            // Hide qualification section
            qualificationSection.Visibility = Visibility.Collapsed;
            
            if (passed)
            {
                // Show pass section and instructions
                passSection.Visibility = Visibility.Visible;
                instructionsSection.Visibility = Visibility.Visible;
                failSection.Visibility = Visibility.Collapsed;
                
                // Update UI elements
                timerLabel.Text = "Instructions Review Time";
                footerMessage.Text = "Please review the instructions for the next section...";
            }
            else
            {
                // Show fail section
                passSection.Visibility = Visibility.Collapsed;
                instructionsSection.Visibility = Visibility.Collapsed;
                failSection.Visibility = Visibility.Visible;
                
                // Update fail message based on section
                if (nextSection == "technical")
                {
                    failMessage.Text = "Unfortunately, you did not meet the qualification criteria for the Technical section. We appreciate your participation in this exam.";
                }
                else if (nextSection == "coding")
                {
                    failMessage.Text = "Unfortunately, you did not meet the qualification criteria for the Coding section. We appreciate your participation in this exam.";
                }
                else
                {
                    failMessage.Text = "Unfortunately, you did not meet the qualification criteria for the next section. We appreciate your participation in this exam.";
                }
                
                // Update UI elements
                timerLabel.Text = "Session End Time";
                footerMessage.Text = "Your exam session will end shortly...";
            }
        }

        private void UpdateUI()
        {
            if (secondsRemaining < 0) secondsRemaining = 0;
            
            TimeSpan time = TimeSpan.FromSeconds(secondsRemaining);
            timerDisplay.Text = time.ToString(@"mm\:ss");
            progressBar.Value = secondsRemaining;
            
            // Update progress bar color based on time remaining
            if (secondsRemaining <= 5)
            {
                progressBar.Foreground = new SolidColorBrush(Color.FromRgb(255, 87, 34)); // Orange-Red
            }
            else if (secondsRemaining <= 15)
            {
                progressBar.Foreground = new SolidColorBrush(Color.FromRgb(255, 152, 0)); // Orange
            }
            else
            {
                progressBar.Foreground = new SolidColorBrush(Color.FromRgb(33, 150, 243)); // Blue
            }
        }

        // Prevent window closing by user
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (timer != null && timer.IsEnabled)
            {
                e.Cancel = true;
            }
        }
    }

    // Progress Bar Width Converter
    public class ProgressBarWidthConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length == 3 && values[0] is double width && values[1] is double value && values[2] is double maximum)
            {
                if (maximum > 0)
                {
                    return Math.Max(0, (value / maximum) * width);
                }
            }
            return 0.0;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
} 