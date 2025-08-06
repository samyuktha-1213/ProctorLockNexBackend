using System;
using System.Windows;
using System.Windows.Controls;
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
        private int secondsRemaining = 10; // 10 seconds total (will be updated based on section)
        private const int QUALIFICATION_PHASE_DURATION = 5; // 5 seconds for qualification
        private const int RESULT_PHASE_DURATION = 5; // 5 seconds for results

        private string nextSection;
        private const int NAVIGATION_DELAY = 3; // Show navigation message at 3 seconds remaining
        private bool isNavigationStarted = false;
                 private bool? qualificationResult = null; // null = checking, true = passed, false = failed
         public bool UserQualified { get; private set; } = false; // Property to expose qualification result
         private bool _isExiting = false; // Flag to allow closing when user fails

        // Accept qualification result for aptitude section
        public BreakTimePage(string currentSection, bool? qualificationResultFromExamPage = null)
        {
            InitializeComponent();
            SetupNextSection(currentSection);
            
            // Set time limit based on section
            if (currentSection.ToLower() == "coding")
            {
                secondsRemaining = 10; // 10 seconds for coding section
            }
            else
            {
                secondsRemaining = 10; // 10 seconds for other sections
            }
            
            InitializeTimer();
            InitializeLoadingAnimation();
            UpdateUI();
            
            // If aptitude, technical, or coding section, use the result passed from ExamPage
            if ((currentSection.ToLower() == "aptitude" || currentSection.ToLower() == "technical" || currentSection.ToLower() == "coding") && qualificationResultFromExamPage != null)
            {
                qualificationResult = qualificationResultFromExamPage.Value;
                Console.WriteLine($"BreakTimePage: Using qualification result from ExamPage: {qualificationResult}");
                Console.WriteLine($"BreakTimePage: currentSection: {currentSection}, qualificationResultFromExamPage: {qualificationResultFromExamPage}");
            }
            else
            {
                Console.WriteLine($"BreakTimePage: No qualification result passed. currentSection: {currentSection}, qualificationResultFromExamPage: {qualificationResultFromExamPage}");
                
                // For testing: Start qualification check immediately only if no result was passed
                _ = Task.Run(async () =>
                {
                    if (qualificationResult == null)
                    {
                        Console.WriteLine("Auto-starting qualification check for testing");
                        qualificationResult = await CheckUserQualification();
                    }
                });
            }
            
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

        private async Task<bool> CheckUserQualification()
        {
            try
            {
                Console.WriteLine($"CheckUserQualification: Checking qualification for next section: {nextSection}");
                
                // For now, simulate qualification check with a delay
                // In a real implementation, this would call the appropriate service
                await Task.Delay(2000); // Simulate API call delay
                
                // For testing purposes, return false to simulate a fail scenario
                // In production, this would check against the backend services
                Console.WriteLine("CheckUserQualification: Qualification check completed - FAILED (for testing)");
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CheckUserQualification: Error during qualification check: {ex.Message}");
                // In case of error, default to failing to avoid false positives
                return false;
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
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("25 Multiple Choice Questions"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("30 minutes time limit"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("1 mark per question"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Cannot return to previous section"));
                    
                    quickTips.Inlines.Clear();
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Use sidebar to navigate quickly"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Mark questions for review"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Keep face visible to camera"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Answer all questions before time expires"));
                    break;
                    
                case "technical":
                    nextSection = "coding";
                    messageDisplay.Text = "Well done completing the Technical section!\n\nWe'll now check your qualification for the Coding section.";
                    
                    // Set up Coding section instructions
                    nextSectionTitle.Text = "Next Section: Coding Problems";
                    sectionDetails.Inlines.Clear();
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("2 Programming Problems"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("1 hour time limit"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Variable scoring (test cases)"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Cannot return to previous section"));
                    
                    quickTips.Inlines.Clear();
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Choose your preferred language"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Test your code thoroughly"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Keep face visible to camera"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Submit before time expires"));
                    break;
                    
                case "coding":
                    nextSection = "end";
                    messageDisplay.Text = "Well done completing the Coding section!\n\nWe'll now check your qualification for the next round.";
                    
                    // Set up completion instructions
                    nextSectionTitle.Text = "Round 1 Complete";
                    sectionDetails.Inlines.Clear();
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("All sections completed"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Results being evaluated"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Test cases verified"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Final status determined"));
                    
                    quickTips.Inlines.Clear();
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("All test cases must pass"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Both questions evaluated"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Overall performance considered"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Next round eligibility"));
                    break;
                    
                default:
                    nextSection = "end";
                    messageDisplay.Text = "Well done completing the section!\n\nWe'll now check your qualification for the next section.";
                    
                    // Generic instructions for unknown sections
                    nextSectionTitle.Text = "Next Section";
                    sectionDetails.Inlines.Clear();
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Section details will be shown"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Time limit applies"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Follow all instructions"));
                    sectionDetails.Inlines.Add(new LineBreak());
                    sectionDetails.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    sectionDetails.Inlines.Add(new Run("Cannot return to previous section"));
                    
                    quickTips.Inlines.Clear();
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Use sidebar to navigate"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Mark questions for review"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
                    quickTips.Inlines.Add(new Run("Keep face visible to camera"));
                    quickTips.Inlines.Add(new LineBreak());
                    quickTips.Inlines.Add(new Run("â€¢ ") { FontWeight = FontWeights.Bold });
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
            
            // Set progress bar maximum to match the time limit
            progressBar.Maximum = secondsRemaining;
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

        private async void Timer_Tick(object sender, EventArgs e)
        {
            secondsRemaining--;
            Console.WriteLine($"Timer tick: {secondsRemaining} seconds remaining, qualificationResult: {qualificationResult}");
            UpdateUI();

            // For aptitude, technical, and coding sections, qualificationResult is set from ExamPage
            if (nextSection == "technical" || nextSection == "coding" || nextSection == "end") // aptitude, technical, or coding break
            {
                // Phase 1: Wait (simulate check time)
                if (secondsRemaining == QUALIFICATION_PHASE_DURATION)
                {
                    // Show result at halfway point
                    if (qualificationResult.HasValue)
                    {
                        ShowQualificationResult(qualificationResult.Value);
                    }
                    else
                    {
                        Console.WriteLine("Warning: qualificationResult is null for coding section");
                        // Don't default to pass - show actual result or error
                        ShowQualificationResult(false); // Default to fail if no result available
                    }
                }
            }
            else // fallback: keep old logic
            {
                // Phase 1: Qualification Check (First 1.5 minutes)
                if (secondsRemaining > QUALIFICATION_PHASE_DURATION)
                {
                    if (qualificationResult == null && secondsRemaining == QUALIFICATION_PHASE_DURATION + 1)
                    {
                        // Start qualification check
                        qualificationResult = await Task.Run(async () => { await Task.Delay(2000); return true; }); // Simulate pass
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
                else
                {
                    Console.WriteLine($"Warning: qualificationResult is still null at {secondsRemaining} seconds remaining");
                }
            }
            
            // Don't default to pass - if no result available, show fail
            if (secondsRemaining <= 1 && qualificationResult == null)
            {
                Console.WriteLine("Warning: No qualification result available, defaulting to fail");
                qualificationResult = false;
                ShowQualificationResult(false);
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
                    navigationMessage.Text = "Preparing to exit exam...";
                }
            }

            // End timer when time is up
            if (secondsRemaining <= 0)
            {
                timer.Stop();
                loadingTimer.Stop();
                
                Console.WriteLine($"Timer ended. qualificationResult: {qualificationResult}, nextSection: {nextSection}");
                
                // Set the dialog result based on qualification
                this.DialogResult = qualificationResult;
                Console.WriteLine($"Set DialogResult to: {this.DialogResult}");
                
                                 // If user failed, force immediate application shutdown
                 if (qualificationResult == false)
                 {
                     Console.WriteLine("User failed - forcing immediate application shutdown");
                     
                     // Set exit flag to allow main window to close
                     _isExiting = true;
                     
                     // Force shutdown the entire application
                     Application.Current.Shutdown();
                     return;
                 }
                
                // Close the window
                Console.WriteLine("Closing break page window");
                this.Close();
            }
        }

        private void ShowQualificationResult(bool passed)
        {
            Console.WriteLine($"ShowQualificationResult called with passed: {passed}");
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
                
                // Update UI elements based on section
                if (nextSection == "end")
                {
                    timerLabel.Text = "Round 1 Complete";
                    footerMessage.Text = "Congratulations! You have qualified for the next round...";
                    
                    // Update pass message for coding section completion
                    var passTitle = passSection.FindName("passTitle") as TextBlock;
                    var passMessage = passSection.FindName("passMessage") as TextBlock;
                    
                    if (passTitle != null)
                        passTitle.Text = "Congratulations! You've qualified for the next round!";
                    
                    if (passMessage != null)
                        passMessage.Text = "You have successfully passed all test cases and qualified for the next round. Please wait for further instructions.";
                }
                else
                {
                    timerLabel.Text = "Instructions Review Time";
                    footerMessage.Text = "Please review the instructions for the next section...";
                }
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
                else if (nextSection == "end")
                {
                    failMessage.Text = "Unfortunately, you did not meet the qualification criteria for the next round. You have completed all sections but did not pass all test cases. We appreciate your participation in this exam.";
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
            progressBar.Maximum = 10; // Update maximum to match new timer duration
            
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

                 // Prevent window closing by user, but allow when timer ends or user fails
         protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
         {
             // Allow closing if user failed or timer ended
             if (_isExiting || this.DialogResult != null)
             {
                 Console.WriteLine($"OnClosing: Allowing window to close - _isExiting: {_isExiting}, DialogResult: {this.DialogResult}");
                 return;
             }
             
             // Only prevent closing if timer is still running AND we haven't set DialogResult
             if (timer != null && timer.IsEnabled && this.DialogResult == null)
             {
                 Console.WriteLine("OnClosing: Preventing user from closing window - timer still running");
                 e.Cancel = true;
             }
             else
             {
                 Console.WriteLine($"OnClosing: Allowing window to close - timer enabled: {timer?.IsEnabled}, DialogResult: {this.DialogResult}");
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